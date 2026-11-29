using System.Text.Json;
using AsistenteMusical.ChatCore.Ollama;
using ModelContextProtocol.Protocol;

namespace AsistenteMusical.ChatCore.Mcp;

/// <summary>Conversión entre el formato de MCP y el de Ollama.</summary>
public static class McpToolAdapter
{
    public static OllamaTool ToOllamaTool(Tool tool) => new()
    {
        Function = new OllamaToolFunction
        {
            Name = tool.Name,
            Description = tool.Description,
            Parameters = tool.InputSchema
        }
    };

    /// <summary>Argumentos del LLM -> diccionario para CallToolAsync. Tolera que el modelo mande un string JSON.</summary>
    public static Dictionary<string, object?> ToArguments(JsonElement args)
    {
        if (args.ValueKind == JsonValueKind.String)
        {
            try { args = JsonDocument.Parse(args.GetString() is { Length: > 0 } s ? s : "{}").RootElement; }
            catch (JsonException) { return []; }
        }
        if (args.ValueKind != JsonValueKind.Object) return [];
        return args.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone());
    }

    /// <summary>Texto del resultado MCP (TextContentBlock.Text, no ToString()).</summary>
    public static string ResultToText(CallToolResult result) =>
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text)) is { Length: > 0 } s ? s : "Sin resultado.";
}
