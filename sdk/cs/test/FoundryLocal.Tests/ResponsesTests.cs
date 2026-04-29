// --------------------------------------------------------------------------------------------------------------------
// <copyright company="Microsoft">
//   Copyright (c) Microsoft. All rights reserved.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace Microsoft.AI.Foundry.Local.Tests;

using System.Text;
using System.Threading.Tasks;

using global::OpenAI.Responses;

[SkipUnlessIntegration]
internal sealed class ResponsesTests
{
    private static IModel? model;

    [Before(Class)]
    public static async Task Setup()
    {
        var manager = FoundryLocalManager.Instance; // initialized by Utils
        var catalog = await manager.GetCatalogAsync();

        // Load the specific cached model variant directly
        var model = await catalog.GetModelVariantAsync("qwen2.5-0.5b-instruct-generic-cpu:4").ConfigureAwait(false);
        await Assert.That(model).IsNotNull();

        await model!.LoadAsync().ConfigureAwait(false);
        await Assert.That(await model.IsLoadedAsync()).IsTrue();

        ResponsesTests.model = model;
    }

    [Test]
    public async Task DirectResponse_NoStreaming_Succeeds()
    {
        var client = await model!.GetResponsesClientAsync();
        await Assert.That(client).IsNotNull();

        client.Settings.MaxTokens = 500;
        client.Settings.Temperature = 0.0f; // for deterministic results

        List<ResponseItem> messages =
        [
            ResponseItem.CreateUserMessageItem("You are a calculator. Be precise. What is the answer to 7 multiplied by 6?")
        ];

        var response = await client.CreateResponseAsync(messages).ConfigureAwait(false);

        await Assert.That(response).IsNotNull();
        await Assert.That(response.OutputItems).IsNotNull().And.IsNotEmpty();
        var outputText = response.GetOutputText();
        await Assert.That(outputText).IsNotNull();
        await Assert.That(outputText).Contains("42");
        Console.WriteLine($"Response: {outputText}");

        messages.Add(ResponseItem.CreateAssistantMessageItem(outputText));

        messages.Add(ResponseItem.CreateUserMessageItem("Is the answer a real number?"));

        response = await client.CreateResponseAsync(messages).ConfigureAwait(false);
        outputText = response.GetOutputText();
        await Assert.That(outputText).IsNotNull();
        await Assert.That(outputText).Contains("Yes");
    }

    [Test]
    public async Task DirectResponse_Streaming_Succeeds()
    {
        var client = await model!.GetResponsesClientAsync();
        await Assert.That(client).IsNotNull();

        client.Settings.MaxTokens = 500;
        client.Settings.Temperature = 0.0f; // for deterministic results

        List<ResponseItem> messages =
        [
            ResponseItem.CreateUserMessageItem("You are a calculator. Be precise. What is the answer to 7 multiplied by 6?")
        ];

        var updates = client.CreateResponseStreamingAsync(messages, CancellationToken.None).ConfigureAwait(false);

        StringBuilder responseMessage = new();
        await foreach (var update in updates)
        {
            await Assert.That(update).IsNotNull();
            if (update is StreamingResponseOutputTextDeltaUpdate textDelta)
            {
                await Assert.That(textDelta.Delta).IsNotNull();
                responseMessage.Append(textDelta.Delta);
            }
        }

        var fullResponse = responseMessage.ToString();
        Console.WriteLine(fullResponse);
        await Assert.That(fullResponse).Contains("42");

        messages.Add(ResponseItem.CreateAssistantMessageItem(fullResponse));
        messages.Add(ResponseItem.CreateUserMessageItem("Add 25 to the previous answer. Think hard to be sure of the answer."));

        updates = client.CreateResponseStreamingAsync(messages, CancellationToken.None).ConfigureAwait(false);
        responseMessage.Clear();
        await foreach (var update in updates)
        {
            await Assert.That(update).IsNotNull();
            if (update is StreamingResponseOutputTextDeltaUpdate textDelta)
            {
                await Assert.That(textDelta.Delta).IsNotNull();
                responseMessage.Append(textDelta.Delta);
            }
        }

        fullResponse = responseMessage.ToString();
        Console.WriteLine(fullResponse);
        await Assert.That(fullResponse).Contains("67");
    }

    [Test]
    public async Task DirectTool_NoStreaming_Succeeds()
    {
        var client = await model!.GetResponsesClientAsync();
        await Assert.That(client).IsNotNull();

        client.Settings.MaxTokens = 500;
        client.Settings.Temperature = 0.0f; // for deterministic results
        client.Settings.ToolChoice = ResponseToolChoice.CreateRequiredChoice(); // Force the model to make a tool call

        // Prepare messages and tools
        List<ResponseItem> messages =
        [
            ResponseItem.CreateSystemMessageItem("You are a helpful AI assistant. If necessary, you can use any provided tools to answer the question."),
            ResponseItem.CreateUserMessageItem("What is the answer to 7 multiplied by 6?")
        ];
        List<FunctionTool> tools =
        [
            new FunctionTool(
                "multiply_numbers",
                BinaryData.FromString(/*lang=json*/ """
                {
                    "type": "object",
                    "properties": {
                        "first": { "type": "integer", "description": "The first number in the operation" },
                        "second": { "type": "integer", "description": "The second number in the operation" }
                    },
                    "required": ["first", "second"]
                }
                """),
                strictModeEnabled: null)
            { FunctionDescription = "A tool for multiplying two numbers." }
        ];

        // Start the conversation
        var response = await client.CreateResponseAsync(messages, tools).ConfigureAwait(false);
        var outputText = response.GetOutputText();
        Console.WriteLine(outputText);

        // Check that a tool call was generated
        await Assert.That(response).IsNotNull();
        await Assert.That(response.OutputItems).IsNotNull().And.IsNotEmpty();

        // Check for function call items in the output
        var functionCalls = response.OutputItems.OfType<FunctionCallResponseItem>().ToList();
        await Assert.That(functionCalls.Count).IsEqualTo(1);

        // Check the tool call generated by the model
        await Assert.That(functionCalls[0].FunctionName).IsEqualTo("multiply_numbers");

        var expectedArguments = /*lang=json*/ "{\r\n  \"first\": 7,\r\n  \"second\": 6\r\n}";
        expectedArguments = OperatingSystemConverter.ToJson(expectedArguments);
        await Assert.That(functionCalls[0].FunctionArguments?.ToString()).IsEqualTo(expectedArguments);

        // Also verify text content contains the tool_call tag
        var toolCall = /*lang=json*/ "[{\"name\": \"multiply_numbers\", \"parameters\": {\"first\": 7, \"second\": 6}}]";
        var expectedResponse = "<tool_call>" + toolCall + "</tool_call>";
        await Assert.That(outputText).IsEqualTo(expectedResponse);

        // Add the response from invoking the tool call to the conversation and check if the model can continue correctly
        var toolCallId = functionCalls[0].CallId;
        await Assert.That(toolCallId).IsNotNull();
        var toolCallResponse = "7 x 6 = 42.";

        // Add function call item and output to round-trip the conversation
        messages.Add(ResponseItem.CreateFunctionCallItem(toolCallId, functionCalls[0].FunctionName, functionCalls[0].FunctionArguments!));
        messages.Add(ResponseItem.CreateFunctionCallOutputItem(toolCallId, toolCallResponse));

        // Prompt the model to continue the conversation after the tool call
        messages.Add(ResponseItem.CreateSystemMessageItem("Respond only with the answer generated by the tool."));

        // Set tool calling back to auto so that the model can decide whether to call
        // the tool again or continue the conversation based on the new user prompt
        client.Settings.ToolChoice = ResponseToolChoice.CreateAutoChoice();

        // Run the next turn of the conversation
        response = await client.CreateResponseAsync(messages, tools).ConfigureAwait(false);

        // Check that the conversation continued
        outputText = response.GetOutputText();
        await Assert.That(outputText).IsNotNull();
        await Assert.That(outputText).Contains("42");
    }

    [Test]
    public async Task DirectTool_Streaming_Succeeds()
    {
        var client = await model!.GetResponsesClientAsync();
        await Assert.That(client).IsNotNull();

        client.Settings.MaxTokens = 500;
        client.Settings.Temperature = 0.0f; // for deterministic results
        client.Settings.ToolChoice = ResponseToolChoice.CreateRequiredChoice(); // Force the model to make a tool call

        // Prepare messages and tools
        List<ResponseItem> messages =
        [
            ResponseItem.CreateSystemMessageItem("You are a helpful AI assistant. If necessary, you can use any provided tools to answer the question."),
            ResponseItem.CreateUserMessageItem("What is the answer to 7 multiplied by 6?")
        ];
        List<FunctionTool> tools =
        [
            new FunctionTool(
                "multiply_numbers",
                BinaryData.FromString(/*lang=json*/ """
                {
                    "type": "object",
                    "properties": {
                        "first": { "type": "integer", "description": "The first number in the operation" },
                        "second": { "type": "integer", "description": "The second number in the operation" }
                    },
                    "required": ["first", "second"]
                }
                """),
                strictModeEnabled: null)
            { FunctionDescription = "A tool for multiplying two numbers." }
        ];

        // Start the conversation
        var streamUpdates = client.CreateResponseStreamingAsync(messages, tools, CancellationToken.None).ConfigureAwait(false);

        // Check that each response chunk contains the expected information
        StringBuilder responseMessage = new();
        var numTokens = 0;
        await foreach (var update in streamUpdates)
        {
            await Assert.That(update).IsNotNull();

            if (update is StreamingResponseOutputTextDeltaUpdate textDelta)
            {
                var content = textDelta.Delta;
                await Assert.That(content).IsNotNull();
                Console.WriteLine($"Content in streaming: {content}");
                if (!string.IsNullOrEmpty(content))
                {
                    responseMessage.Append(content);
                    numTokens += 1;
                }
            }
            else if (update is StreamingResponseFunctionCallArgumentsDeltaUpdate funcDelta)
            {
                // Capture function call info from the stream
                Console.WriteLine($"Function call delta: {funcDelta.Delta}");
            }
        }

        // Check that the full response contains the expected tool call
        var fullResponse = responseMessage.ToString();
        Console.WriteLine(fullResponse);
        var toolCall = /*lang=json*/ "[{\"name\": \"multiply_numbers\", \"parameters\": {\"first\": 7, \"second\": 6}}]";
        var expectedResponse = "<tool_call>" + toolCall + "</tool_call>";
        await Assert.That(numTokens).IsLessThanOrEqualTo(client.Settings.MaxTokens.Value);

        await Assert.That(fullResponse).IsNotNull();
        await Assert.That(fullResponse).IsEqualTo(expectedResponse);

        // Use a non-streaming call to get the function call items for round-trip
        client.Settings.ToolChoice = ResponseToolChoice.CreateRequiredChoice();
        var nonStreamResponse = await client.CreateResponseAsync(messages, tools).ConfigureAwait(false);
        var functionCalls = nonStreamResponse.OutputItems.OfType<FunctionCallResponseItem>().ToList();

        string? toolCallId = null;
        if (functionCalls.Count > 0)
        {
            toolCallId = functionCalls[0].CallId;
            await Assert.That(functionCalls[0].FunctionName).IsEqualTo("multiply_numbers");
        }

        await Assert.That(toolCallId).IsNotNull();
        var toolResponse = "7 x 6 = 42.";

        // Add function call and output for round-trip
        if (functionCalls.Count > 0)
        {
            messages.Add(ResponseItem.CreateFunctionCallItem(toolCallId!, functionCalls[0].FunctionName, functionCalls[0].FunctionArguments!));
        }
        messages.Add(ResponseItem.CreateFunctionCallOutputItem(toolCallId!, toolResponse));

        // Prompt the model to continue the conversation after the tool call
        messages.Add(ResponseItem.CreateSystemMessageItem("Respond only with the answer generated by the tool."));

        // Set tool calling back to auto so that the model can decide whether to call
        // the tool again or continue the conversation based on the new user prompt
        client.Settings.ToolChoice = ResponseToolChoice.CreateAutoChoice();

        // Run the next turn of the conversation
        streamUpdates = client.CreateResponseStreamingAsync(messages, tools, CancellationToken.None).ConfigureAwait(false);
        responseMessage.Clear();
        await foreach (var update in streamUpdates)
        {
            await Assert.That(update).IsNotNull();
            if (update is StreamingResponseOutputTextDeltaUpdate textDelta)
            {
                var content = textDelta.Delta;
                await Assert.That(content).IsNotNull();
                Console.WriteLine($"Content in streaming: {content}");
                if (!string.IsNullOrEmpty(content))
                {
                    responseMessage.Append(content);
                }
            }
        }

        // Check that the conversation continued
        fullResponse = responseMessage.ToString();
        Console.WriteLine(fullResponse);
        await Assert.That(fullResponse).Contains("42");
    }
}
