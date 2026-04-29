// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local.OpenAI;

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AI.Foundry.Local;
using Microsoft.AI.Foundry.Local.Detail;
using Microsoft.Extensions.Logging;

using global::OpenAI.Audio;

// ============================================================
// Internal DTOs that match the audio transcription REST JSON format
// expected by the Core interop layer (outbound requests only).
// ============================================================

internal class AudioTranscriptionRequestDto
{
    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("file")]
    public string? FileName { get; set; }

    [JsonPropertyName("language")]
    public string? Language { get; set; }

    [JsonPropertyName("temperature")]
    public float? Temperature { get; set; }

    [JsonPropertyName("metadata")]
    public Dictionary<string, string>? Metadata { get; set; }
}

// ============================================================
// Request builder and response mapping
// ============================================================

internal static class AudioTranscriptionRequestBuilder
{
    internal static AudioTranscriptionRequestDto FromUserInput(string modelId,
                                                               string audioFilePath,
                                                               OpenAIAudioClient.AudioSettings settings)
    {
        var request = new AudioTranscriptionRequestDto
        {
            Model = modelId,
            FileName = audioFilePath,
            Language = settings.Language,
            Temperature = settings.Temperature
        };

        var metadata = new Dictionary<string, string>();

        if (settings.Language != null)
        {
            metadata["language"] = settings.Language;
        }

        if (settings.Temperature.HasValue)
        {
            metadata["temperature"] = settings.Temperature.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (metadata.Count > 0)
        {
            request.Metadata = metadata;
        }

        return request;
    }
}

internal static class AudioTranscriptionResponseMapper
{
    internal static string ToJson(this AudioTranscriptionRequestDto request)
    {
        return JsonSerializer.Serialize(request, JsonSerializationContext.Default.AudioTranscriptionRequestDto);
    }

    internal static AudioTranscription ToAudioTranscription(this ICoreInterop.Response response, ILogger logger)
    {
        if (response.Error != null)
        {
            logger.LogError("Error from audio_transcribe: {Error}", response.Error);
            throw new FoundryLocalException($"Error from audio_transcribe command: {response.Error}");
        }

        return response.Data!.ToAudioTranscription(logger);
    }

    internal static AudioTranscription ToAudioTranscription(this string responseData, ILogger logger)
    {
        using var doc = JsonDocument.Parse(responseData);
        var root = doc.RootElement;

        var text = root.TryGetProperty("text", out var t) ? t.GetString() : null;
        var language = root.TryGetProperty("language", out var l) ? l.GetString() : null;
        TimeSpan? duration = root.TryGetProperty("duration", out var d)
            ? TimeSpan.FromSeconds(d.GetDouble())
            : null;

        return OpenAIAudioModelFactory.AudioTranscription(
            text: text,
            language: language,
            duration: duration);
    }
}
