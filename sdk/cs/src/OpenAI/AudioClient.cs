// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local;

using System.Runtime.CompilerServices;
using System.Threading.Channels;

using Microsoft.AI.Foundry.Local.Detail;
using Microsoft.AI.Foundry.Local.OpenAI;
using Microsoft.Extensions.Logging;

using global::OpenAI.Audio;

/// <summary>
/// Audio Client that uses the OpenAI API.
/// Uses official OpenAI SDK types for the public API.
/// </summary>
public class OpenAIAudioClient
{
    private readonly string _modelId;

    private readonly ICoreInterop _coreInterop = FoundryLocalManager.Instance.CoreInterop;
    private readonly ILogger _logger = FoundryLocalManager.Instance.Logger;

    internal OpenAIAudioClient(string modelId)
    {
        _modelId = modelId;
    }

    /// <summary>
    /// Settings that are supported by Foundry Local
    /// </summary>
    public record AudioSettings
    {
        public string? Language { get; set; }
        public float? Temperature { get; set; }
    }

    /// <summary>
    /// Settings to use for audio transcription using this client.
    /// </summary>
    public AudioSettings Settings { get; } = new();

    /// <summary>
    /// Transcribe audio from a file.
    /// </summary>
    /// <param name="audioFilePath">
    /// Path to file containing audio recording.
    /// Supported formats: mp3
    /// </param>
    /// <param name="ct">Optional cancellation token.</param>
    /// <returns>Transcription result.</returns>
    public async Task<AudioTranscription> TranscribeAudioAsync(string audioFilePath,
                                                                CancellationToken? ct = null)
    {
        try
        {
            var openaiRequest = AudioTranscriptionRequestBuilder.FromUserInput(_modelId, audioFilePath, Settings);

            var request = new CoreInteropRequest
            {
                Params = new Dictionary<string, string>
                {
                    { "OpenAICreateRequest",  openaiRequest.ToJson() },
                }
            };

            var response = await _coreInterop.ExecuteCommandAsync("audio_transcribe", request,
                                                                   ct ?? CancellationToken.None).ConfigureAwait(false);

            return response.ToAudioTranscription(_logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not FoundryLocalException)
        {
            throw new FoundryLocalException("Error during audio transcription.", ex, _logger);
        }
    }

    /// <summary>
    /// Transcribe audio from a file with streamed output.
    /// </summary>
    /// <param name="audioFilePath">
    /// Path to file containing audio recording.
    /// Supported formats: mp3
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>An asynchronous enumerable of transcription results.</returns>
    public async IAsyncEnumerable<AudioTranscription> TranscribeAudioStreamingAsync(
        string audioFilePath, [EnumeratorCancellation] CancellationToken ct)
    {
        var openaiRequest = AudioTranscriptionRequestBuilder.FromUserInput(_modelId, audioFilePath, Settings);

        var request = new CoreInteropRequest
        {
            Params = new Dictionary<string, string>
            {
                { "OpenAICreateRequest",  openaiRequest.ToJson() },
            }
        };

        var channel = Channel.CreateUnbounded<AudioTranscription>(
                        new UnboundedChannelOptions
                        {
                            SingleWriter = true,
                            SingleReader = true,
                            AllowSynchronousContinuations = true
                        });

        _ = Task.Run(async () =>
        {
            try
            {
                var failed = false;

                var res = await _coreInterop.ExecuteCommandWithCallbackAsync(
                    "audio_transcribe",
                    request,
                    async (callbackData) =>
                    {
                        try
                        {
                            if (!failed)
                            {
                                var audioTranscription = callbackData.ToAudioTranscription(_logger);
                                await channel.Writer.WriteAsync(audioTranscription);
                            }
                        }
                        catch (Exception ex)
                        {
                            channel.Writer.TryComplete(
                                new FoundryLocalException(
                                    "Error processing streaming audio transcription callback data.", ex, _logger));
                            failed = true;
                        }
                    },
                    ct
                ).ConfigureAwait(false);

                if (res.Error != null)
                {
                    channel.Writer.TryComplete(
                        new FoundryLocalException($"Error from audio_transcribe command: {res.Error}", _logger));
                    return;
                }

                _ = channel.Writer.TryComplete();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                channel.Writer.TryComplete(
                    new FoundryLocalException("Error executing streaming audio transcription.", ex, _logger));
            }
            catch (OperationCanceledException)
            {
                channel.Writer.TryComplete();
            }
        }, ct);

        await foreach (var item in channel.Reader.ReadAllAsync(ct))
        {
            yield return item;
        }
    }

    /// <summary>
    /// Create a real-time streaming transcription session.
    /// Audio data is pushed in as PCM chunks and transcription results are returned as an async stream.
    /// </summary>
    /// <returns>A streaming session that must be disposed when done.</returns>
    public LiveAudioTranscriptionSession CreateLiveTranscriptionSession()
    {
        return new LiveAudioTranscriptionSession(_modelId);
    }
}