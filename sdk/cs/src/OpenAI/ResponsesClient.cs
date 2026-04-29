// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local;

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

using Microsoft.AI.Foundry.Local.Detail;
using Microsoft.AI.Foundry.Local.OpenAI;
using Microsoft.Extensions.Logging;

using global::OpenAI.Responses;

/// <summary>
/// Responses Client that uses the OpenAI API.
/// Uses official OpenAI SDK types for the public API.
/// </summary>
public class OpenAIResponsesClient
{
    private readonly string _modelId;

    private readonly ICoreInterop _coreInterop = FoundryLocalManager.Instance.CoreInterop;
    private readonly ILogger _logger = FoundryLocalManager.Instance.Logger;

    internal OpenAIResponsesClient(string modelId)
    {
        _modelId = modelId;
    }

    /// <summary>
    /// Settings that are supported by Foundry Local
    /// </summary>
    public record ResponsesSettings
    {
        public float? FrequencyPenalty { get; set; }
        public int? MaxTokens { get; set; }
        public int? N { get; set; }
        public float? Temperature { get; set; }
        public float? PresencePenalty { get; set; }
        public int? RandomSeed { get; set; }
        internal bool? Stream { get; set; } // this is set internally based on the API used
        public int? TopK { get; set; }
        public float? TopP { get; set; }
        // Settings for tool calling and structured outputs
        public ResponseFormatExtended? ResponseFormat { get; set; }
        public ResponseToolChoice? ToolChoice { get; set; }
    }

    /// <summary>
    /// Settings to use for responses using this client.
    /// </summary>
    public ResponsesSettings Settings { get; } = new();

    /// <summary>
    /// Create a response.
    ///
    /// To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.
    /// </summary>
    /// <param name="messages">Input items (user, system, assistant messages, or function call outputs).</param>
    /// <param name="ct">Optional cancellation token.</param>
    /// <returns>Response result containing output items.</returns>
    public Task<ResponseResult> CreateResponseAsync(IEnumerable<ResponseItem> messages,
                                                    CancellationToken? ct = null)
    {
        return CreateResponseAsync(messages: messages, tools: null, ct: ct);
    }

    /// <summary>
    /// Create a response.
    ///
    /// To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.
    /// </summary>
    /// <param name="messages">Input items (user, system, assistant messages, or function call outputs).</param>
    /// <param name="tools">Optional function tool definitions to include in the request.</param>
    /// <param name="ct">Optional cancellation token.</param>
    /// <returns>Response result containing output items.</returns>
    public async Task<ResponseResult> CreateResponseAsync(IEnumerable<ResponseItem> messages,
                                                          IEnumerable<FunctionTool>? tools,
                                                          CancellationToken? ct = null)
    {
        try
        {
            Settings.Stream = false;

            var chatRequestJson = ResponsesRequestBuilder.BuildRequestJson(_modelId, messages, tools, Settings);

            var request = new CoreInteropRequest { Params = new() { { "OpenAICreateRequest", chatRequestJson } } };
            var response = await _coreInterop.ExecuteCommandAsync("chat_completions", request,
                                                                    ct ?? CancellationToken.None).ConfigureAwait(false);

            return response.ToResponseResult(_logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not FoundryLocalException)
        {
            throw new FoundryLocalException("Error during response creation.", ex, _logger);
        }
    }

    /// <summary>
    /// Create a response with streamed output.
    ///
    /// To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.
    /// </summary>
    /// <param name="messages">Input items (user, system, assistant messages, or function call outputs).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Async enumerable of streaming response updates.</returns>
    public IAsyncEnumerable<StreamingResponseUpdate> CreateResponseStreamingAsync(IEnumerable<ResponseItem> messages,
                                                                                  CancellationToken ct)
    {
        return CreateResponseStreamingAsync(messages: messages, tools: null, ct: ct);
    }

    /// <summary>
    /// Create a response with streamed output.
    ///
    /// To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.
    /// </summary>
    /// <param name="messages">Input items (user, system, assistant messages, or function call outputs).</param>
    /// <param name="tools">Optional function tool definitions to include in the request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Async enumerable of streaming response updates.</returns>
    public async IAsyncEnumerable<StreamingResponseUpdate> CreateResponseStreamingAsync(IEnumerable<ResponseItem> messages,
                                                                                        IEnumerable<FunctionTool>? tools,
                                                                                        [EnumeratorCancellation] CancellationToken ct)
    {
        Settings.Stream = true;

        var chatRequestJson = ResponsesRequestBuilder.BuildRequestJson(_modelId, messages, tools, Settings);
        var request = new CoreInteropRequest { Params = new() { { "OpenAICreateRequest", chatRequestJson } } };

        var channel = Channel.CreateUnbounded<StreamingResponseUpdate>(
                        new UnboundedChannelOptions
                        {
                            SingleWriter = true,
                            SingleReader = true,
                            AllowSynchronousContinuations = true
                        });

        // The callback will push StreamingResponseUpdate objects into the channel.
        // The channel reader will return the values to the user.
        // This setup prevents the user from blocking the thread generating the responses.
        _ = Task.Run(async () =>
        {
            try
            {
                var failed = false;
                var sequenceNumber = 0;

                var response = await _coreInterop.ExecuteCommandWithCallbackAsync(
                    "chat_completions",
                    request,
                    async (callbackData) =>
                    {
                        try
                        {
                            if (!failed)
                            {
                                var update = ResponsesResponseMapper.MapToStreamingUpdate(callbackData, ref sequenceNumber);
                                await channel.Writer.WriteAsync(update);
                            }
                        }
                        catch (Exception ex)
                        {
                            // propagate exception to reader
                            channel.Writer.TryComplete(
                                new FoundryLocalException("Error processing streaming response callback data.",
                                                          ex, _logger));
                            failed = true;
                        }
                    },
                    ct
                ).ConfigureAwait(false);

                // If the native layer returned an error (e.g. missing model, invalid input)
                // without invoking any callbacks, propagate it so the caller sees an exception
                // instead of an empty stream.
                if (!failed && response.Error != null)
                {
                    channel.Writer.TryComplete(
                        new FoundryLocalException($"Error from chat_completions command: {response.Error}", _logger));
                    failed = true;
                    return;
                }

                // use TryComplete as an exception in the callback may have already closed the channel
                _ = channel.Writer.TryComplete();
            }
            // Ignore cancellation exceptions so we don't convert them into errors
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                channel.Writer.TryComplete(
                    new FoundryLocalException("Error executing streaming response.", ex, _logger));
            }
            catch (OperationCanceledException)
            {
                // Complete the channel on cancellation but don't turn it into an error
                channel.Writer.TryComplete();
            }
        }, ct);

        // Start reading from the channel as items arrive.
        // This will continue until ExecuteCommandWithCallbackAsync completes and closes the channel.
        await foreach (var item in channel.Reader.ReadAllAsync(ct))
        {
            yield return item;
        }
    }
}
