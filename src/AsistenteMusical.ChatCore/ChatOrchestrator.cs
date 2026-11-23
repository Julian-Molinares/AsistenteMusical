using System.Text.Json;
using AsistenteMusical.ChatCore.Mcp;
using AsistenteMusical.ChatCore.Ollama;
using ModelContextProtocol.Protocol;

namespace AsistenteMusical.ChatCore;

/// <summary>
/// Ciclo de conversación: el LLM decide qué herramienta llamar y con qué argumentos; aquí solo se ejecuta
/// lo que pide y se le devuelve el resultado como mensaje role=tool.
/// </summary>
public sealed class ChatOrchestrator(OllamaChatClient llm, IMcpToolClient mcp, int maxToolIterations, IChatObserver observer)
{
    private readonly List<OllamaMessage> _history = [new() { Role = "system", Content = SystemPrompt.Text }];
    private List<OllamaTool> _tools = [];

    public IReadOnlyList<OllamaMessage> History => _history;

    public async Task<IReadOnlyList<Tool>> RefreshToolsAsync(CancellationToken ct = default)
    {
        var tools = await mcp.ListToolsAsync(ct);
        _tools = tools.Select(McpToolAdapter.ToOllamaTool).ToList();
        return tools;
    }

    /// <summary>Reinicia el historial y conserva el system prompt.</summary>
    public void Reset() => _history.RemoveRange(1, _history.Count - 1);

    /// <summary>Devuelve la respuesta final del asistente, o null si se alcanzó el máximo de iteraciones.</summary>
    public async Task<string?> SendAsync(string userMessage, CancellationToken ct = default)
    {
        var start = _history.Count;
        try
        {
            _history.Add(new() { Role = "user", Content = userMessage });
            for (var i = 1; i <= maxToolIterations; i++)
            {
                var request = llm.BuildRequest(_history, _tools);
                observer.OnLlmRequest(i, request);
                var message = await llm.ChatAsync(request, ct);
                _history.Add(message);   // se conserva el assistant CON sus tool_calls

                if (message.ToolCalls is not { Count: > 0 })
                {
                    observer.OnFinalAnswer(message.Content);
                    return message.Content;
                }

                foreach (var call in message.ToolCalls)
                {
                    var name = call.Function.Name;
                    observer.OnToolRequested(name, call.Function.Arguments);
                    var (result, isError) = await ExecuteAsync(name, call.Function.Arguments, ct);
                    observer.OnToolResult(name, result, isError);
                    _history.Add(new() { Role = "tool", Content = result, ToolName = name });
                }
            }
            observer.OnWarning($"Se alcanzó el máximo de {maxToolIterations} llamadas al modelo sin una respuesta final.");
            return null;
        }
        catch
        {
            // Cancelación o error de Ollama: el turno incompleto se descarta para no dejar tool_calls sin respuesta.
            _history.RemoveRange(start, _history.Count - start);
            throw;
        }
    }

    private async Task<(string Result, bool IsError)> ExecuteAsync(string name, JsonElement arguments, CancellationToken ct)
    {
        if (!_tools.Any(t => t.Function.Name == name))
            return (Error("HERRAMIENTA_DESCONOCIDA",
                $"La herramienta '{name}' no existe. Herramientas disponibles: {string.Join(", ", _tools.Select(t => t.Function.Name))}."), true);
        try
        {
            var r = await mcp.CallToolAsync(name, McpToolAdapter.ToArguments(arguments), ct);
            return (McpToolAdapter.ResultToText(r), r.IsError == true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            observer.OnWarning($"No se pudo llamar al servidor MCP: {ex.Message}");
            return (Error("ERROR_MCP", "El servidor MCP no respondió. Dile al usuario que revise que el servidor esté iniciado."), true);
        }
    }

    private static string Error(string codigo, string mensaje) =>
        JsonSerializer.Serialize(new { ok = false, error = new { codigo, mensaje } }, OllamaChatClient.JsonOptions);
}
