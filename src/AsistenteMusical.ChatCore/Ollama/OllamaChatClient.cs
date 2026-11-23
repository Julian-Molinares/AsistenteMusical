using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AsistenteMusical.ChatCore.Configuration;

namespace AsistenteMusical.ChatCore.Ollama;

/// <summary>Error HTTP de Ollama, con un mensaje en español y una sugerencia para corregirlo.</summary>
public sealed class LlmException(string message) : Exception(message);

/// <summary>Cliente de POST /api/chat de Ollama (stream=false).</summary>
public sealed class OllamaChatClient(HttpClient http, LlmOptions options)
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public OllamaChatRequest BuildRequest(List<OllamaMessage> messages, List<OllamaTool> tools) => new()
    {
        Model = options.Model,
        Messages = messages,
        Tools = tools.Count > 0 ? tools : null,
        Think = options.Think,
        Options = new() { ["temperature"] = options.Temperature, ["num_ctx"] = options.NumCtx }
    };

    public async Task<OllamaMessage> ChatAsync(OllamaChatRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsync(options.ChatUrl, JsonContent.Create(request, options: JsonOptions), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new LlmException($"Ollama respondió {(int)response.StatusCode} en {options.ChatUrl}: {body}{Hint(body)}");

        return JsonSerializer.Deserialize<OllamaChatResponse>(body, JsonOptions)?.Message
               ?? throw new LlmException($"Respuesta de Ollama sin 'message': {body}");
    }

    private string Hint(string body) =>
        body.Contains("not found", StringComparison.OrdinalIgnoreCase) ? $"\nSugerencia: ejecuta 'ollama pull {options.Model}'."
        : body.Contains("does not support tools", StringComparison.OrdinalIgnoreCase) ? "\nSugerencia: ese modelo no admite herramientas; usa qwen3.5:9b, qwen3:8b o qwen2.5:7b."
        : body.Contains("think", StringComparison.OrdinalIgnoreCase) ? "\nSugerencia: el modelo no admite 'think'; pon Llm:Think en null."
        : "";
}
