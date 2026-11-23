using System.Text.Json;
using AsistenteMusical.ChatCore;
using AsistenteMusical.ChatCore.Ollama;

namespace AsistenteMusical.Chat.Console;

using Console = System.Console;

/// <summary>Imprime en consola cada paso del ciclo: LLM en cian, MCP en amarillo, errores en rojo, asistente en verde.</summary>
public sealed class ConsoleChatObserver(string chatUrl) : IChatObserver
{
    private static readonly JsonSerializerOptions Indented = new(OllamaChatClient.JsonOptions) { WriteIndented = true };

    public bool ShowRequestJson { get; set; }

    public void OnLlmRequest(int iteration, OllamaChatRequest request)
    {
        Write(ConsoleColor.Cyan, $"[LLM] Llamada #{iteration} a POST {chatUrl} ({request.Messages.Count} mensajes, {request.Tools?.Count ?? 0} herramientas)");
        if (ShowRequestJson) Write(ConsoleColor.DarkGray, JsonSerializer.Serialize(request, Indented));
    }

    public void OnToolRequested(string name, JsonElement arguments)
    {
        Write(ConsoleColor.Cyan, $"[LLM] El modelo solicita: {name}");
        Write(ConsoleColor.Cyan, $"      Argumentos: {(arguments.ValueKind == JsonValueKind.Undefined ? "{}" : arguments.GetRawText())}");
        Write(ConsoleColor.Yellow, "[MCP] Llamando al servidor MCP...");
    }

    public void OnToolResult(string name, string result, bool isError)
    {
        ToolResultRenderer.Render(result);
        Write(ConsoleColor.DarkGray, "[HIST] Resultado agregado al historial como mensaje 'tool'");
    }

    public void OnFinalAnswer(string content) => Write(ConsoleColor.Green, $"Asistente: {content.Trim()}");

    public void OnWarning(string message) => Write(ConsoleColor.Red, $"[AVISO] {message}");

    public static void Write(ConsoleColor color, string text)
    {
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ResetColor();
    }
}
