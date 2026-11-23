using System.Text.Json;
using System.Text.Json.Serialization;

namespace AsistenteMusical.ChatCore.Ollama;

public sealed class OllamaChatRequest
{
    [JsonPropertyName("model")]    public required string Model { get; init; }
    [JsonPropertyName("messages")] public required List<OllamaMessage> Messages { get; init; }
    [JsonPropertyName("tools")]    public List<OllamaTool>? Tools { get; init; }
    [JsonPropertyName("stream")]   public bool Stream { get; init; }
    [JsonPropertyName("think")]    public bool? Think { get; init; }
    [JsonPropertyName("options")]  public Dictionary<string, object>? Options { get; init; }
}

public sealed class OllamaChatResponse
{
    [JsonPropertyName("message")] public OllamaMessage? Message { get; init; }
}

public sealed class OllamaMessage
{
    [JsonPropertyName("role")]       public required string Role { get; init; }   // system|user|assistant|tool
    [JsonPropertyName("content")]    public string Content { get; init; } = "";
    [JsonPropertyName("thinking")]   public string? Thinking { get; init; }
    [JsonPropertyName("tool_calls")] public List<OllamaToolCall>? ToolCalls { get; init; }
    [JsonPropertyName("tool_name")]  public string? ToolName { get; init; }        // en mensajes role=tool
}

public sealed class OllamaToolCall
{
    [JsonPropertyName("function")] public required OllamaFunctionCall Function { get; init; }
}

public sealed class OllamaFunctionCall
{
    [JsonPropertyName("name")]      public required string Name { get; init; }
    [JsonPropertyName("arguments")] public JsonElement Arguments { get; init; }   // objeto (a veces string)
}

public sealed class OllamaTool
{
    [JsonPropertyName("type")]     public string Type { get; init; } = "function";
    [JsonPropertyName("function")] public required OllamaToolFunction Function { get; init; }
}

public sealed class OllamaToolFunction
{
    [JsonPropertyName("name")]        public required string Name { get; init; }
    [JsonPropertyName("description")] public string? Description { get; init; }
    [JsonPropertyName("parameters")]  public JsonElement Parameters { get; init; }
}
