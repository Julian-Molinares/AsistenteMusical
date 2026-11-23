using System.Net;
using System.Text;
using System.Text.Json;
using AsistenteMusical.ChatCore;
using AsistenteMusical.ChatCore.Configuration;
using AsistenteMusical.ChatCore.Mcp;
using AsistenteMusical.ChatCore.Ollama;
using ModelContextProtocol.Protocol;

namespace AsistenteMusical.Tests;

public class ChatOrchestratorTests
{
    private const string ToolCallsBuscarYListar = """
        {"message":{"role":"assistant","content":"","tool_calls":[
          {"function":{"name":"buscar_canciones","arguments":{"consulta":"hello"}}},
          {"function":{"name":"listar_canciones_guardadas","arguments":"{}"}}]}}
        """;
    private const string Final = """{"message":{"role":"assistant","content":"Encontré 4 opciones."}}""";

    [Fact]
    public async Task Ejecuta_varias_tool_calls_y_termina_con_respuesta_final()
    {
        var (orchestrator, ollama, mcp, observer) = Create(maxIterations: 6, ToolCallsBuscarYListar, Final);
        await orchestrator.RefreshToolsAsync();

        var answer = await orchestrator.SendAsync("busca hello");

        Assert.Equal("Encontré 4 opciones.", answer);
        Assert.Equal(["buscar_canciones", "listar_canciones_guardadas"], mcp.Calls);
        Assert.Equal(2, ollama.Bodies.Count);
        // system, user, assistant(tool_calls), tool, tool, assistant(final)
        Assert.Equal(["system", "user", "assistant", "tool", "tool", "assistant"], orchestrator.History.Select(m => m.Role));
        Assert.Equal("buscar_canciones", orchestrator.History[3].ToolName);

        // La segunda llamada a /api/chat lleva los resultados de las herramientas y las herramientas disponibles.
        using var second = JsonDocument.Parse(ollama.Bodies[1]);
        Assert.Equal(5, second.RootElement.GetProperty("messages").GetArrayLength());
        Assert.Equal(2, second.RootElement.GetProperty("tools").GetArrayLength());
        Assert.False(second.RootElement.GetProperty("stream").GetBoolean());
        Assert.Empty(observer.Warnings);
    }

    [Fact]
    public async Task Respeta_el_tope_de_iteraciones()
    {
        var loop = """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"buscar_canciones","arguments":{"consulta":"x"}}}]}}""";
        var (orchestrator, ollama, mcp, observer) = Create(maxIterations: 3, loop, loop, loop, loop);
        await orchestrator.RefreshToolsAsync();

        Assert.Null(await orchestrator.SendAsync("busca"));
        Assert.Equal(3, ollama.Bodies.Count);
        Assert.Equal(3, mcp.Calls.Count);
        Assert.Single(observer.Warnings);
    }

    [Fact]
    public async Task Herramienta_desconocida_no_llama_al_servidor()
    {
        var unknown = """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"borrar_todo","arguments":{}}}]}}""";
        var (orchestrator, _, mcp, observer) = Create(maxIterations: 6, unknown, Final);
        await orchestrator.RefreshToolsAsync();

        await orchestrator.SendAsync("borra");

        Assert.Empty(mcp.Calls);
        Assert.Contains("HERRAMIENTA_DESCONOCIDA", observer.Results.Single());
    }

    [Fact]
    public async Task Sin_tool_calls_responde_directo_y_reset_conserva_el_system_prompt()
    {
        var (orchestrator, _, mcp, _) = Create(maxIterations: 6, Final);
        await orchestrator.SendAsync("hola");
        Assert.Empty(mcp.Calls);

        orchestrator.Reset();
        Assert.Equal("system", Assert.Single(orchestrator.History).Role);
    }

    [Fact]
    public async Task Error_de_ollama_descarta_el_turno_incompleto()
    {
        var (orchestrator, _, _, _) = Create(maxIterations: 6, ToolCallsBuscarYListar);   // la 2.ª llamada responde 500
        await orchestrator.RefreshToolsAsync();

        await Assert.ThrowsAsync<LlmException>(() => orchestrator.SendAsync("busca"));
        Assert.Single(orchestrator.History);
    }

    private static (ChatOrchestrator, FakeOllama, FakeMcp, RecordingObserver) Create(int maxIterations, params string[] responses)
    {
        var ollama = new FakeOllama(responses);
        var mcp = new FakeMcp();
        var observer = new RecordingObserver();
        var llm = new OllamaChatClient(new HttpClient(ollama), new LlmOptions());
        return (new ChatOrchestrator(llm, mcp, maxIterations, observer), ollama, mcp, observer);
    }

    private sealed class FakeOllama(string[] responses) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            return Bodies.Count <= responses.Length
                ? new(HttpStatusCode.OK) { Content = new StringContent(responses[Bodies.Count - 1], Encoding.UTF8, "application/json") }
                : new(HttpStatusCode.InternalServerError) { Content = new StringContent("""{"error":"falla"}""") };
        }
    }

    private sealed class FakeMcp : IMcpToolClient
    {
        public List<string> Calls { get; } = [];
        private static readonly JsonElement Schema = JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement;

        public Task<IReadOnlyList<Tool>> ListToolsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Tool>>([
                new Tool { Name = "buscar_canciones", InputSchema = Schema },
                new Tool { Name = "listar_canciones_guardadas", InputSchema = Schema }]);

        public Task<CallToolResult> CallToolAsync(string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken ct = default)
        {
            Calls.Add(name);
            return Task.FromResult(new CallToolResult { Content = [new TextContentBlock { Text = """{"ok":true}""" }] });
        }
    }

    private sealed class RecordingObserver : IChatObserver
    {
        public List<string> Warnings { get; } = [];
        public List<string> Results { get; } = [];
        public void OnLlmRequest(int iteration, OllamaChatRequest request) { }
        public void OnToolRequested(string name, JsonElement arguments) { }
        public void OnToolResult(string name, string result, bool isError) => Results.Add(result);
        public void OnFinalAnswer(string content) { }
        public void OnWarning(string message) => Warnings.Add(message);
    }
}
