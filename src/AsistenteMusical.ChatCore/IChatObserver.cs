using System.Text.Json;
using AsistenteMusical.ChatCore.Ollama;

namespace AsistenteMusical.ChatCore;

/// <summary>Eventos del ciclo de conversación. La consola los imprime; una UI web los mostraría en pantalla.</summary>
public interface IChatObserver
{
    void OnLlmRequest(int iteration, OllamaChatRequest request);
    void OnToolRequested(string name, JsonElement arguments);
    void OnToolResult(string name, string result, bool isError);
    void OnFinalAnswer(string content);
    void OnWarning(string message);
}
