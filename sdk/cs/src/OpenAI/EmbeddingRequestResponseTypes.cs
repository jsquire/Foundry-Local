// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local.OpenAI;

using System.ClientModel.Primitives;
using System.Text.Json;

using Microsoft.AI.Foundry.Local.Detail;
using Microsoft.Extensions.Logging;

using global::OpenAI;
using global::OpenAI.Embeddings;

// ============================================================
// Request builder: OpenAI SDK types → Embeddings REST JSON
// Uses EmbeddingGenerationOptions + JsonPatch to produce the
// JSON expected by the Core interop layer.
// ============================================================

internal static class EmbeddingRequestBuilder
{
    private static readonly ModelReaderWriterOptions s_jsonOptions = new("J");

    internal static string BuildRequestJson(string modelId, string input)
    {
        var options = new EmbeddingGenerationOptions();
        options.Patch.Set("$.model"u8, modelId);
        options.Patch.Set("$.input"u8, input);
        return ModelReaderWriter.Write(options, s_jsonOptions).ToString();
    }

    internal static string BuildRequestJson(string modelId, IEnumerable<string> inputs)
    {
        var options = new EmbeddingGenerationOptions();
        options.Patch.Set("$.model"u8, modelId);
        options.Patch.Set("$.input"u8, BinaryData.FromString(JsonSerializer.Serialize(inputs)));
        return ModelReaderWriter.Write(options, s_jsonOptions).ToString();
    }
}

// ============================================================
// Response mapping: Core interop JSON → OpenAI SDK types
// ============================================================

internal static class EmbeddingResponseMapper
{
    internal static OpenAIEmbeddingCollection ToEmbeddingCollection(this ICoreInterop.Response response, ILogger logger)
    {
        if (response.Error != null)
        {
            logger.LogError("Error from embeddings: {Error}", response.Error);
            throw new FoundryLocalException($"Error from embeddings command: {response.Error}");
        }

        if (string.IsNullOrWhiteSpace(response.Data))
        {
            logger.LogError("Embeddings command returned no data");
            throw new FoundryLocalException("Embeddings command returned null or empty response data");
        }

        return response.Data!.ToEmbeddingCollection(logger);
    }

    internal static OpenAIEmbeddingCollection ToEmbeddingCollection(this string responseData, ILogger logger)
    {
        using var doc = JsonDocument.Parse(responseData);
        var root = doc.RootElement;

        var embeddings = new List<OpenAIEmbedding>();

        if (root.TryGetProperty("data", out var data))
        {
#pragma warning disable IDISP004 // JsonElement.ArrayEnumerator is IDisposable but Dispose is a no-op; foreach handles it
            foreach (var item in data.EnumerateArray())
            {
                var index = item.TryGetProperty("index", out var idx) ? idx.GetInt32() : 0;
                var vector = new List<float>();

                if (item.TryGetProperty("embedding", out var embArray))
                {
                    foreach (var val in embArray.EnumerateArray())
                    {
                        vector.Add(val.GetSingle());
                    }
                }

                embeddings.Add(OpenAIEmbeddingsModelFactory.OpenAIEmbedding(
                    index: index,
                    vector: vector));
            }
#pragma warning restore IDISP004
        }

        EmbeddingTokenUsage? usage = null;
        if (root.TryGetProperty("usage", out var usageEl))
        {
            var inputTokens = usageEl.TryGetProperty("prompt_tokens", out var pt) ? pt.GetInt32() : 0;
            var totalTokens = usageEl.TryGetProperty("total_tokens", out var tt) ? tt.GetInt32() : 0;

            usage = OpenAIEmbeddingsModelFactory.EmbeddingTokenUsage(
                inputTokenCount: inputTokens,
                totalTokenCount: totalTokens);
        }

        var model = root.TryGetProperty("model", out var m) ? m.GetString() : null;

        return OpenAIEmbeddingsModelFactory.OpenAIEmbeddingCollection(
            items: embeddings,
            model: model,
            usage: usage);
    }
}
