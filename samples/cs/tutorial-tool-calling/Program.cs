// <complete_code>
// <imports>
using System.Text.Json;
using Microsoft.AI.Foundry.Local;
using OpenAI.Responses;
using Microsoft.Extensions.Logging;
// </imports>

CancellationToken ct = CancellationToken.None;

// <tool_definitions>
// --- Tool definitions ---
List<FunctionTool> tools =
[
    new FunctionTool(
        "get_weather",
        BinaryData.FromString("""
        {
            "type": "object",
            "properties": {
                "location": { "type": "string", "description": "The city or location" },
                "unit": { "type": "string", "description": "Temperature unit (celsius or fahrenheit)" }
            },
            "required": ["location"]
        }
        """),
        strictModeEnabled: null)
    { FunctionDescription = "Get the current weather for a location" },
    new FunctionTool(
        "calculate",
        BinaryData.FromString("""
        {
            "type": "object",
            "properties": {
                "expression": { "type": "string", "description": "The math expression to evaluate" }
            },
            "required": ["expression"]
        }
        """),
        strictModeEnabled: null)
    { FunctionDescription = "Perform a math calculation" }
];

// --- Tool implementations ---
string ExecuteTool(string functionName, JsonElement arguments)
{
    switch (functionName)
    {
        case "get_weather":
            var location = arguments.GetProperty("location")
                .GetString() ?? "unknown";
            var unit = arguments.TryGetProperty("unit", out var u)
                ? u.GetString() ?? "celsius"
                : "celsius";
            var temp = unit == "celsius" ? 22 : 72;
            return JsonSerializer.Serialize(new
            {
                location,
                temperature = temp,
                unit,
                condition = "Sunny"
            });

        case "calculate":
            var expression = arguments.GetProperty("expression")
                .GetString() ?? "";
            try
            {
                var result = new System.Data.DataTable()
                    .Compute(expression, null);
                return JsonSerializer.Serialize(new
                {
                    expression,
                    result = result?.ToString()
                });
            }
            catch (Exception ex)
            {
                return JsonSerializer.Serialize(new
                {
                    error = ex.Message
                });
            }

        default:
            return JsonSerializer.Serialize(new
            {
                error = $"Unknown function: {functionName}"
            });
    }
}
// </tool_definitions>

// <init>
// --- Main application ---
var config = new Configuration
{
    AppName = "foundry_local_samples",
    LogLevel = Microsoft.AI.Foundry.Local.LogLevel.Information
};

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder.SetMinimumLevel(
        Microsoft.Extensions.Logging.LogLevel.Information
    );
});
var logger = loggerFactory.CreateLogger<Program>();

await FoundryLocalManager.CreateAsync(config, logger);
var mgr = FoundryLocalManager.Instance;

// Download and register all execution providers.
var currentEp = "";
await mgr.DownloadAndRegisterEpsAsync((epName, percent) =>
{
    if (epName != currentEp)
    {
        if (currentEp != "") Console.WriteLine();
        currentEp = epName;
    }
    Console.Write($"\r  {epName.PadRight(30)}  {percent,6:F1}%");
});
if (currentEp != "") Console.WriteLine();

var catalog = await mgr.GetCatalogAsync();
var model = await catalog.GetModelAsync("qwen2.5-0.5b")
    ?? throw new Exception("Model not found");

await model.DownloadAsync(progress =>
{
    Console.Write($"\rDownloading model: {progress:F2}%");
    if (progress >= 100f) Console.WriteLine();
});

await model.LoadAsync();
Console.WriteLine("Model loaded and ready.");

var responsesClient = await model.GetResponsesClientAsync();
responsesClient.Settings.ToolChoice = ResponseToolChoice.CreateAutoChoice();

var messages = new List<ResponseItem>
{
    ResponseItem.CreateSystemMessageItem(
        "You are a helpful assistant with access to tools. " +
        "Use them when needed to answer questions accurately.")
};
// </init>

// <tool_loop>
Console.WriteLine("\nTool-calling assistant ready! Type 'quit' to exit.\n");

while (true)
{
    Console.Write("You: ");
    var userInput = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(userInput) ||
        userInput.Equals("quit", StringComparison.OrdinalIgnoreCase) ||
        userInput.Equals("exit", StringComparison.OrdinalIgnoreCase))
    {
        break;
    }

    messages.Add(ResponseItem.CreateUserMessageItem(userInput));

    var response = await responsesClient.CreateResponseAsync(
        messages, tools, ct
    );

    var functionCalls = response.OutputItems
        .OfType<FunctionCallResponseItem>().ToList();

    if (functionCalls.Count > 0)
    {
        foreach (var functionCall in functionCalls)
        {
            var toolArgs = JsonDocument.Parse(
                functionCall.FunctionArguments!.ToString()
            ).RootElement;
            Console.WriteLine(
                $"  Tool call: {functionCall.FunctionName}({toolArgs})"
            );

            var result = ExecuteTool(
                functionCall.FunctionName, toolArgs
            );

            // Add function call and output for round-trip
            messages.Add(ResponseItem.CreateFunctionCallItem(
                functionCall.CallId,
                functionCall.FunctionName,
                functionCall.FunctionArguments!));
            messages.Add(ResponseItem.CreateFunctionCallOutputItem(
                functionCall.CallId, result));
        }

        var finalResponse = await responsesClient.CreateResponseAsync(
            messages, tools, ct
        );
        var answer = finalResponse.GetOutputText() ?? "";
        messages.Add(ResponseItem.CreateAssistantMessageItem(answer));
        Console.WriteLine($"Assistant: {answer}\n");
    }
    else
    {
        var answer = response.GetOutputText() ?? "";
        messages.Add(ResponseItem.CreateAssistantMessageItem(answer));
        Console.WriteLine($"Assistant: {answer}\n");
    }
}

await model.UnloadAsync();
Console.WriteLine("Model unloaded. Goodbye!");
// </tool_loop>
// </complete_code>
