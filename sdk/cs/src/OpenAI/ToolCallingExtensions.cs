// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local.OpenAI;

using System.Text.Json.Serialization;

// Extend response format beyond the OpenAI spec for LARK grammars.
// This is a standalone class used only for serialization to the Core interop layer.
public class ResponseFormatExtended
{
    // Ex:
    // 1. {"type": "text"}
    // 2. {"type": "json_object"}
    // 3. {"type": "json_schema", "json_schema": <JSON schema to use>}
    // 4. {"type": "lark_grammar", "lark_grammar": <LARK grammar to use>}
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("json_schema")]
    public object? JsonSchema { get; set; }

    [JsonPropertyName("lark_grammar")]
    public string? LarkGrammar { get; set; }
}
