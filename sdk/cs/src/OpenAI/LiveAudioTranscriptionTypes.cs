namespace Microsoft.AI.Foundry.Local.OpenAI;

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AI.Foundry.Local;
using Microsoft.AI.Foundry.Local.Detail;

/// <summary>
/// Transcription result for real-time audio streaming sessions.
/// Contains text via <c>result.Content[0].Text</c> or
/// <c>result.Content[0].Transcript</c>.
/// </summary>
public class LiveAudioTranscriptionResponse
{
    /// <summary>
    /// Whether this is a final or partial (interim) result.
    /// - Nemotron models always return <c>true</c> (every result is final).
    /// - Other models (e.g., Azure Embedded) may return <c>false</c> for interim
    ///   hypotheses that will be replaced by a subsequent final result.
    /// </summary>
    [JsonPropertyName("is_final")]
    public bool IsFinal { get; init; }

    /// <summary>Start time offset of this segment in the audio stream (seconds).</summary>
    [JsonPropertyName("start_time")]
    public double? StartTime { get; init; }

    /// <summary>End time offset of this segment in the audio stream (seconds).</summary>
    [JsonPropertyName("end_time")]
    public double? EndTime { get; init; }

    /// <summary>Content parts containing the transcription text.</summary>
    public List<ContentPart>? Content { get; init; }

    /// <summary>
    /// A content part containing transcription text.
    /// </summary>
    public class ContentPart
    {
        /// <summary>The transcribed text.</summary>
        public string? Text { get; set; }

        /// <summary>The transcript (same as Text for consistency).</summary>
        public string? Transcript { get; set; }
    }

    internal static LiveAudioTranscriptionResponse FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var isFinal = root.TryGetProperty("is_final", out var f) && f.GetBoolean();
        var text = root.TryGetProperty("text", out var t) ? t.GetString() : null;
        var startTime = root.TryGetProperty("start_time", out var st) && st.ValueKind != JsonValueKind.Null ? st.GetDouble() : (double?)null;
        var endTime = root.TryGetProperty("end_time", out var et) && et.ValueKind != JsonValueKind.Null ? et.GetDouble() : (double?)null;

        return new LiveAudioTranscriptionResponse
        {
            IsFinal = isFinal,
            StartTime = startTime,
            EndTime = endTime,
            Content =
            [
                new ContentPart
                {
                    Text = text,
                    Transcript = text
                }
            ]
        };
    }
}

internal record CoreErrorResponse
{
    [JsonPropertyName("code")]
    public string Code { get; init; } = "";

    [JsonPropertyName("message")]
    public string Message { get; init; } = "";

    [JsonPropertyName("isTransient")]
    public bool IsTransient { get; init; }

    /// <summary>
    /// Attempt to parse a native error string as structured JSON.
    /// Returns null if the error is not valid JSON or doesn't match the schema,
    /// which should be treated as a permanent/unknown error.
    /// </summary>
    internal static CoreErrorResponse? TryParse(string errorString)
    {
        try
        {
            return JsonSerializer.Deserialize(errorString,
                JsonSerializationContext.Default.CoreErrorResponse);
        }
        catch
        {
            return null; // unstructured error — treat as permanent
        }
    }
}