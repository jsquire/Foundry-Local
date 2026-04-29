# OpenAIResponsesClient

Namespace: Microsoft.AI.Foundry.Local

Responses Client that uses the OpenAI API.
 Implemented using the official OpenAI SDK for .NET types.

```csharp
public class OpenAIResponsesClient
```

Inheritance [Object](https://docs.microsoft.com/en-us/dotnet/api/system.object) → [OpenAIResponsesClient](./microsoft.ai.foundry.local.openairesponsesclient.md)<br>
Attributes [NullableContextAttribute](https://docs.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.nullablecontextattribute), [NullableAttribute](https://docs.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.nullableattribute)

## Properties

### **Settings**

Settings to use for responses using this client.

```csharp
public ResponsesSettings Settings { get; }
```

#### Property Value

[ResponsesSettings](./microsoft.ai.foundry.local.openairesponsesclient.responsessettings.md)<br>

## Methods

### **CreateResponseAsync(IEnumerable&lt;ResponseItem&gt;, Nullable&lt;CancellationToken&gt;)**

Create a response.
 
 To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.

```csharp
public Task<ResponseResult> CreateResponseAsync(IEnumerable<ResponseItem> messages, Nullable<CancellationToken> ct)
```

#### Parameters

`messages` [IEnumerable&lt;ResponseItem&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.ienumerable-1)<br>
Input items (user, system, assistant messages, or function call outputs).

`ct` [Nullable&lt;CancellationToken&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.nullable-1)<br>
Optional cancellation token.

#### Returns

[Task&lt;ResponseResult&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.threading.tasks.task-1)<br>
Response result containing output items.

### **CreateResponseAsync(IEnumerable&lt;ResponseItem&gt;, IEnumerable&lt;FunctionTool&gt;, Nullable&lt;CancellationToken&gt;)**

Create a response.
 
 To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.

```csharp
public Task<ResponseResult> CreateResponseAsync(IEnumerable<ResponseItem> messages, IEnumerable<FunctionTool> tools, Nullable<CancellationToken> ct)
```

#### Parameters

`messages` [IEnumerable&lt;ResponseItem&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.ienumerable-1)<br>
Input items (user, system, assistant messages, or function call outputs).

`tools` [IEnumerable&lt;FunctionTool&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.ienumerable-1)<br>
Optional function tool definitions to include in the request.

`ct` [Nullable&lt;CancellationToken&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.nullable-1)<br>
Optional cancellation token.

#### Returns

[Task&lt;ResponseResult&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.threading.tasks.task-1)<br>
Response result containing output items.

### **CreateResponseStreamingAsync(IEnumerable&lt;ResponseItem&gt;, CancellationToken)**

Create a response with streamed output.
 
 To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.

```csharp
public IAsyncEnumerable<StreamingResponseUpdate> CreateResponseStreamingAsync(IEnumerable<ResponseItem> messages, CancellationToken ct)
```

#### Parameters

`messages` [IEnumerable&lt;ResponseItem&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.ienumerable-1)<br>
Input items (user, system, assistant messages, or function call outputs).

`ct` [CancellationToken](https://docs.microsoft.com/en-us/dotnet/api/system.threading.cancellationtoken)<br>
Cancellation token.

#### Returns

[IAsyncEnumerable&lt;StreamingResponseUpdate&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.iasyncenumerable-1)<br>
Async enumerable of streaming response updates.

### **CreateResponseStreamingAsync(IEnumerable&lt;ResponseItem&gt;, IEnumerable&lt;FunctionTool&gt;, CancellationToken)**

Create a response with streamed output.
 
 To continue a conversation, add the ResponseItem from the previous response and new prompt to the messages.

```csharp
public IAsyncEnumerable<StreamingResponseUpdate> CreateResponseStreamingAsync(IEnumerable<ResponseItem> messages, IEnumerable<FunctionTool> tools, CancellationToken ct)
```

#### Parameters

`messages` [IEnumerable&lt;ResponseItem&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.ienumerable-1)<br>
Input items (user, system, assistant messages, or function call outputs).

`tools` [IEnumerable&lt;FunctionTool&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.ienumerable-1)<br>
Optional function tool definitions to include in the request.

`ct` [CancellationToken](https://docs.microsoft.com/en-us/dotnet/api/system.threading.cancellationtoken)<br>
Cancellation token.

#### Returns

[IAsyncEnumerable&lt;StreamingResponseUpdate&gt;](https://docs.microsoft.com/en-us/dotnet/api/system.collections.generic.iasyncenumerable-1)<br>
Async enumerable of streaming response updates.