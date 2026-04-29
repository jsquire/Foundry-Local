// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local;

using Microsoft.AI.Foundry.Local.Detail;
using Microsoft.AI.Foundry.Local.OpenAI;
using Microsoft.Extensions.Logging;

using global::OpenAI.Embeddings;

/// <summary>
/// Embedding Client that uses the OpenAI API.
/// Uses official OpenAI SDK types for the public API.
/// </summary>
public class OpenAIEmbeddingClient
{
    private readonly string _modelId;

    private readonly ICoreInterop _coreInterop = FoundryLocalManager.Instance.CoreInterop;
    private readonly ILogger _logger = FoundryLocalManager.Instance.Logger;

    internal OpenAIEmbeddingClient(string modelId)
    {
        _modelId = modelId;
    }

    /// <summary>
    /// Generate embeddings for the given input text.
    /// </summary>
    /// <param name="input">The text to generate embeddings for.</param>
    /// <param name="ct">Optional cancellation token.</param>
    /// <returns>Embedding collection containing the embedding vector.</returns>
    public async Task<OpenAIEmbeddingCollection> GenerateEmbeddingAsync(string input,
                                                                        CancellationToken? ct = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                throw new ArgumentException("Input must be a non-empty string.", nameof(input));
            }

            var embeddingRequestJson = EmbeddingRequestBuilder.BuildRequestJson(_modelId, input);

            var request = new CoreInteropRequest { Params = new() { { "OpenAICreateRequest", embeddingRequestJson } } };
            var response = await _coreInterop.ExecuteCommandAsync("embeddings", request,
                                                                    ct ?? CancellationToken.None).ConfigureAwait(false);

            return response.ToEmbeddingCollection(_logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not FoundryLocalException
                                       and not ArgumentException)
        {
            throw new FoundryLocalException("Error during embedding generation.", ex, _logger);
        }
    }

    /// <summary>
    /// Generate embeddings for multiple input texts in a single request.
    /// </summary>
    /// <param name="inputs">The texts to generate embeddings for.</param>
    /// <param name="ct">Optional cancellation token.</param>
    /// <returns>Embedding collection containing one embedding vector per input.</returns>
    public async Task<OpenAIEmbeddingCollection> GenerateEmbeddingsAsync(IEnumerable<string> inputs,
                                                                         CancellationToken? ct = null)
    {
        try
        {
            if (inputs == null || !inputs.Any())
            {
                throw new ArgumentException("Inputs must be a non-empty array of strings.", nameof(inputs));
            }

            foreach (var input in inputs)
            {
                if (string.IsNullOrWhiteSpace(input))
                {
                    throw new ArgumentException("Each input must be a non-empty string.", nameof(inputs));
                }
            }

            var embeddingRequestJson = EmbeddingRequestBuilder.BuildRequestJson(_modelId, inputs);

            var request = new CoreInteropRequest { Params = new() { { "OpenAICreateRequest", embeddingRequestJson } } };
            var response = await _coreInterop.ExecuteCommandAsync("embeddings", request,
                                                                    ct ?? CancellationToken.None).ConfigureAwait(false);

            return response.ToEmbeddingCollection(_logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not FoundryLocalException
                                       and not ArgumentException)
        {
            throw new FoundryLocalException("Error during batch embedding generation.", ex, _logger);
        }
    }
}
