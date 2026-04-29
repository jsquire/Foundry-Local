// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local.OpenAI;

using System.ClientModel.Primitives;
using System.Globalization;
using System.IO;
using System.Text.Json;

using Microsoft.AI.Foundry.Local;
using Microsoft.AI.Foundry.Local.Detail;
using Microsoft.Extensions.Logging;

using global::OpenAI.Responses;

// ============================================================
// Request builder: Responses API types → Chat Completions JSON
// Uses Utf8JsonWriter to produce the JSON expected by the
// Core interop layer directly, with no intermediate types.
// ============================================================

internal static class ResponsesRequestBuilder
{
    internal static string BuildRequestJson(string modelId,
                                            IEnumerable<ResponseItem> messages,
                                            IEnumerable<FunctionTool>? tools,
                                            OpenAIResponsesClient.ResponsesSettings settings)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        writer.WriteStartObject();

        writer.WriteString("model"u8, modelId);

        if (settings.Stream.HasValue)
        {
            writer.WriteBoolean("stream"u8, settings.Stream.Value);
        }

        if (settings.Temperature.HasValue)
        {
            writer.WriteNumber("temperature"u8, settings.Temperature.Value);
        }

        if (settings.TopP.HasValue)
        {
            writer.WriteNumber("top_p"u8, settings.TopP.Value);
        }

        if (settings.FrequencyPenalty.HasValue)
        {
            writer.WriteNumber("frequency_penalty"u8, settings.FrequencyPenalty.Value);
        }

        if (settings.PresencePenalty.HasValue)
        {
            writer.WriteNumber("presence_penalty"u8, settings.PresencePenalty.Value);
        }

        if (settings.N.HasValue)
        {
            writer.WriteNumber("n"u8, settings.N.Value);
        }

        if (settings.MaxTokens.HasValue)
        {
            writer.WriteNumber("max_tokens"u8, settings.MaxTokens.Value);
        }

        // Messages
        writer.WritePropertyName("messages"u8);
        WriteMessages(writer, messages);

        // Tools
        if (tools != null)
        {
            writer.WritePropertyName("tools"u8);
            WriteTools(writer, tools);
        }

        // Tool choice
        if (settings.ToolChoice != null)
        {
            WriteToolChoice(writer, settings.ToolChoice);
        }

        // Response format
        if (settings.ResponseFormat != null)
        {
            writer.WritePropertyName("response_format"u8);
            WriteResponseFormat(writer, settings.ResponseFormat);
        }

        // Metadata for top_k and random_seed (vendor extension)
        if (settings.TopK.HasValue || settings.RandomSeed.HasValue)
        {
            writer.WritePropertyName("metadata"u8);
            writer.WriteStartObject();

            if (settings.TopK.HasValue)
            {
                writer.WriteString("top_k"u8, settings.TopK.Value.ToString(CultureInfo.InvariantCulture));
            }

            if (settings.RandomSeed.HasValue)
            {
                writer.WriteString("random_seed"u8, settings.RandomSeed.Value.ToString(CultureInfo.InvariantCulture));
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.Flush();

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteMessages(Utf8JsonWriter writer, IEnumerable<ResponseItem> items)
    {
        writer.WriteStartArray();

        foreach (var item in items)
        {
            switch (item)
            {
                case FunctionCallOutputResponseItem funcOutput:
                    writer.WriteStartObject();
                    writer.WriteString("role"u8, "tool"u8);
                    writer.WriteString("tool_call_id"u8, funcOutput.CallId);
                    writer.WriteString("content"u8, funcOutput.FunctionOutput);
                    writer.WriteEndObject();
                    break;

                case FunctionCallResponseItem funcCall:
                    writer.WriteStartObject();
                    writer.WriteString("role"u8, "assistant"u8);
                    writer.WritePropertyName("tool_calls"u8);
                    writer.WriteStartArray();
                    writer.WriteStartObject();
                    writer.WriteString("id"u8, funcCall.CallId);
                    writer.WriteString("type"u8, "function"u8);
                    writer.WritePropertyName("function"u8);
                    writer.WriteStartObject();
                    writer.WriteString("name"u8, funcCall.FunctionName);
                    writer.WriteString("arguments"u8, funcCall.FunctionArguments?.ToString() ?? "");
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                    break;

                case MessageResponseItem message:
                    writer.WriteStartObject();
                    writer.WriteString("role"u8, MapRole(message.Role));
                    writer.WriteString("content"u8, ExtractTextContent(message) ?? "");
                    writer.WriteEndObject();
                    break;

                default:
                    throw new NotSupportedException($"Unsupported ResponseItem type: {item.GetType().Name}");
            }
        }

        writer.WriteEndArray();
    }

    private static void WriteTools(Utf8JsonWriter writer, IEnumerable<FunctionTool> tools)
    {
        writer.WriteStartArray();

        foreach (var tool in tools)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "function"u8);
            writer.WritePropertyName("function"u8);
            writer.WriteStartObject();
            writer.WriteString("name"u8, tool.FunctionName);

            if (tool.FunctionDescription != null)
            {
                writer.WriteString("description"u8, tool.FunctionDescription);
            }

            if (tool.FunctionParameters != null)
            {
                writer.WritePropertyName("parameters"u8);
                writer.WriteRawValue(tool.FunctionParameters.ToString());
            }

            if (tool.StrictModeEnabled.HasValue)
            {
                writer.WriteBoolean("strict"u8, tool.StrictModeEnabled.Value);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteToolChoice(Utf8JsonWriter writer, ResponseToolChoice toolChoice)
    {
        switch (toolChoice.Kind)
        {
            case ResponseToolChoiceKind.Auto:
                writer.WriteString("tool_choice"u8, "auto"u8);
                break;
            case ResponseToolChoiceKind.Required:
                writer.WriteString("tool_choice"u8, "required"u8);
                break;
            case ResponseToolChoiceKind.None:
                writer.WriteString("tool_choice"u8, "none"u8);
                break;
            case ResponseToolChoiceKind.Function:
                writer.WritePropertyName("tool_choice"u8);
                writer.WriteStartObject();
                writer.WriteString("type"u8, "function"u8);
                writer.WritePropertyName("function"u8);
                writer.WriteStartObject();
                writer.WriteString("name"u8, toolChoice.FunctionName ?? "");
                writer.WriteEndObject();
                writer.WriteEndObject();
                break;
        }
    }

    private static void WriteResponseFormat(Utf8JsonWriter writer, ResponseFormatExtended responseFormat)
    {
        writer.WriteStartObject();

        if (responseFormat.Type != null)
        {
            writer.WriteString("type"u8, responseFormat.Type);
        }

        if (responseFormat.JsonSchema != null)
        {
            writer.WritePropertyName("json_schema"u8);
            writer.WriteRawValue(JsonSerializer.Serialize(responseFormat.JsonSchema));
        }

        if (responseFormat.LarkGrammar != null)
        {
            writer.WriteString("lark_grammar"u8, responseFormat.LarkGrammar);
        }

        writer.WriteEndObject();
    }

    private static string MapRole(MessageRole role) =>role switch
    {
        MessageRole.System => "system",
        MessageRole.Developer => "developer",
        MessageRole.Assistant => "assistant",
        _ => "user"
    };

    private static string? ExtractTextContent(MessageResponseItem message)
    {
        var parts = message.Content;

        if (parts == null || parts.Count == 0)
        {
            return null;
        }

        if (parts.Count == 1)
        {
            return parts[0].Text;
        }

        var texts = parts.Where(p => p.Text != null).Select(p => p.Text);
        return string.Join("", texts);
    }
}

// ============================================================
// Response mapping: Core interop JSON → OpenAI SDK types
// Uses JsonDocument for zero-copy parsing, avoiding intermediate
// DTO allocations. The parsed fields are used to build Responses
// API JSON for ModelReaderWriter or to construct streaming types.
// ============================================================

internal static class ResponsesResponseMapper
{
    internal static ResponseResult ToResponseResult(this ICoreInterop.Response response, ILogger logger)
    {
        if (response.Error != null)
        {
            logger.LogError("Error from chat_completions: {Error}", response.Error);
            throw new FoundryLocalException($"Error from chat_completions command: {response.Error}");
        }

        return response.Data!.ToResponseResult(logger);
    }

    internal static ResponseResult ToResponseResult(this string responseData, ILogger logger)
    {
        using var doc = JsonDocument.Parse(responseData);
        var root = doc.RootElement;

        return MapToResponseResult(root);
    }

    internal static ResponseResult MapToResponseResult(JsonElement root)
    {
        var finishReason = root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0
            ? choices[0].TryGetProperty("finish_reason", out var fr) ? fr.GetString() : null
            : null;

        var status = MapFinishReason(finishReason);
        var statusStr = status switch
        {
            ResponseStatus.Completed => "completed",
            ResponseStatus.Incomplete => "incomplete",
            ResponseStatus.Failed => "failed",
            ResponseStatus.Cancelled => "cancelled",
            _ => "completed"
        };

        var outputItems = BuildOutputItems(root);
        var outputJson = "[" + string.Join(",", outputItems.Select(i => ModelReaderWriter.Write(i, s_jsonOptions).ToString())) + "]";

        var usageJson = "";
        if (root.TryGetProperty("usage", out var usage))
        {
            var inputTokens = usage.TryGetProperty("prompt_tokens", out var pt) ? pt.GetInt32() : 0;
            var outputTokens = usage.TryGetProperty("completion_tokens", out var ct) ? ct.GetInt32() : 0;
            var totalTokens = usage.TryGetProperty("total_tokens", out var tt) ? tt.GetInt32() : 0;
            usageJson = $$"""
                ,"usage": {
                  "input_tokens": {{inputTokens}},
                  "output_tokens": {{outputTokens}},
                  "total_tokens": {{totalTokens}}
                }
                """;
        }

        var modelJson = "";
        if (root.TryGetProperty("model", out var model))
        {
            modelJson = $$"""
                ,"model": "{{JsonEncodedText.Encode(model.GetString() ?? "")}}"
                """;
        }

        var json = $$"""
            {
              "id": "resp_local",
              "object": "response",
              "created_at": 0,
              "status": "{{statusStr}}"
              {{modelJson}},
              "output": {{outputJson}}
              {{usageJson}}
            }
            """;
        return ModelReaderWriter.Read<ResponseResult>(BinaryData.FromString(json))!;
    }

    private static readonly ModelReaderWriterOptions s_jsonOptions = new("J");

    private static List<ResponseItem> BuildOutputItems(JsonElement root)
    {
        var items = new List<ResponseItem>();

        if (!root.TryGetProperty("choices", out var choices))
        {
            return items;
        }

        var choiceIndex = 0;
#pragma warning disable IDISP004 // JsonElement.ArrayEnumerator is IDisposable but Dispose is a no-op; foreach handles it
        foreach (var choice in choices.EnumerateArray())
        {
            if (!choice.TryGetProperty("message", out var message))
            {
                choiceIndex++;
                continue;
            }

            // Map tool calls
            if (message.TryGetProperty("tool_calls", out var toolCalls))
            {
                foreach (var toolCall in toolCalls.EnumerateArray())
                {
                    if (toolCall.TryGetProperty("function", out var func))
                    {
                        var name = func.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        var args = func.TryGetProperty("arguments", out var a) ? a.GetString() ?? "{}" : "{}";
                        var callId = toolCall.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "";

                        var funcItem = ResponseItem.CreateFunctionCallItem(callId, name, BinaryData.FromString(args));
                        funcItem.Id = $"fc_{choiceIndex}";
                        funcItem.Status = FunctionCallStatus.Completed;
                        items.Add(funcItem);
                    }
                }
            }

            // Map assistant text content
            if (message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
            {
                var text = content.GetString() ?? "";
                var msgItem = ResponseItem.CreateAssistantMessageItem(text);
                msgItem.Id = $"msg_{choiceIndex}";
                msgItem.Status = MessageStatus.Completed;
                items.Add(msgItem);
            }

            choiceIndex++;
        }
#pragma warning restore IDISP004

        return items;
    }

    /// <summary>
    /// Maps a streaming callback (full chat completion JSON per callback) to a
    /// <see cref="StreamingResponseUpdate"/> for the consumer.
    /// </summary>
    internal static StreamingResponseUpdate MapToStreamingUpdate(string responseData, ref int sequenceNumber)
    {
        using var doc = JsonDocument.Parse(responseData);
        var root = doc.RootElement;

        if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
        {
            return ModelReaderWriter.Read<StreamingResponseOutputTextDeltaUpdate>(
                BinaryData.FromString(BuildTextDeltaJson(sequenceNumber++, "")))!;
        }

        var choice = choices[0];
        if (!choice.TryGetProperty("message", out var message))
        {
            return ModelReaderWriter.Read<StreamingResponseOutputTextDeltaUpdate>(
                BinaryData.FromString(BuildTextDeltaJson(sequenceNumber++, "")))!;
        }

        // If this is a tool call response, emit function call arguments delta
        if (message.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.GetArrayLength() > 0)
        {
            var toolCall = toolCalls[0];
            if (toolCall.TryGetProperty("function", out var func))
            {
                var callId = toolCall.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "";
                var name = func.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var args = func.TryGetProperty("arguments", out var a) ? a.GetString() ?? "" : "";

                return ModelReaderWriter.Read<StreamingResponseFunctionCallArgumentsDeltaUpdate>(
                    BinaryData.FromString(BuildFunctionCallArgsDeltaJson(
                        sequenceNumber++, callId, name, args)))!;
            }
        }

        // Text content delta
        var content = message.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String
            ? c.GetString() ?? ""
            : "";

        return ModelReaderWriter.Read<StreamingResponseOutputTextDeltaUpdate>(
            BinaryData.FromString(BuildTextDeltaJson(sequenceNumber++, content)))!;
    }

    /// <summary>
    /// Creates a <see cref="StreamingResponseCompletedUpdate"/> for the final streaming event.
    /// </summary>
    internal static StreamingResponseCompletedUpdate MapToCompletedUpdate(string responseData, int sequenceNumber)
    {
        using var doc = JsonDocument.Parse(responseData);
        var result = MapToResponseResult(doc.RootElement);
        var resultJson = ModelReaderWriter.Write(result, new ModelReaderWriterOptions("J")).ToString();

        var json = $$"""
            {
              "type": "response.completed",
              "sequence_number": {{sequenceNumber}},
              "response": {{resultJson}}
            }
            """;
        return ModelReaderWriter.Read<StreamingResponseCompletedUpdate>(BinaryData.FromString(json))!;
    }

    private static ResponseStatus MapFinishReason(string? finishReason)
    {
        return finishReason switch
        {
            "stop" => ResponseStatus.Completed,
            "tool_calls" => ResponseStatus.Completed,
            "length" => ResponseStatus.Incomplete,
            "content_filter" => ResponseStatus.Failed,
            _ => ResponseStatus.Completed
        };
    }

    private static string BuildTextDeltaJson(int seqNum, string delta)
    {
        var escapedDelta = JsonEncodedText.Encode(delta).ToString();
        return $$"""
            {
              "type": "response.output_text.delta",
              "sequence_number": {{seqNum}},
              "item_id": "item_0",
              "output_index": 0,
              "content_index": 0,
              "delta": "{{escapedDelta}}"
            }
            """;
    }

    private static string BuildFunctionCallArgsDeltaJson(int seqNum, string callId, string name, string arguments)
    {
        var escapedCallId = JsonEncodedText.Encode(callId).ToString();
        var escapedName = JsonEncodedText.Encode(name).ToString();
        var escapedArgs = JsonEncodedText.Encode(arguments).ToString();
        return $$"""
            {
              "type": "response.function_call_arguments.delta",
              "sequence_number": {{seqNum}},
              "item_id": "item_0",
              "output_index": 0,
              "call_id": "{{escapedCallId}}",
              "name": "{{escapedName}}",
              "delta": "{{escapedArgs}}"
            }
            """;
    }
}
