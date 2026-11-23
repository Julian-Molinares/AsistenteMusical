using System.Text;
using System.Text.Json;
using AsistenteMusical.Chat.Console;
using AsistenteMusical.ChatCore;
using AsistenteMusical.ChatCore.Configuration;
using AsistenteMusical.ChatCore.Mcp;
using AsistenteMusical.ChatCore.Ollama;
using Microsoft.Extensions.Configuration;

Console.OutputEncoding = Encoding.UTF8;
if (Console.IsInputRedirected) Console.InputEncoding = Encoding.UTF8;

// Precedencia: appsettings.json → appsettings.Local.json → variables ASISTENTE_* → argumentos (--Llm:Model=...).
var config = new ConfigurationBuilder()
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true)
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json"), optional: true)
    .AddEnvironmentVariables("ASISTENTE_")
    .AddCommandLine(args)
    .Build()
    .Get<AppConfig>() ?? new AppConfig();

var observer = new ConsoleChatObserver(config.Llm.ChatUrl) { ShowRequestJson = config.Chat.ShowRequestJson };
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(config.Llm.TimeoutSeconds) };
await using var mcp = new McpConnection(config.Mcp.Url);
var orchestrator = new ChatOrchestrator(new OllamaChatClient(http, config.Llm), mcp, config.Chat.MaxToolIterations, observer);

PrintConfig();
await CheckOllamaAsync();

Console.Write("Conectando al servidor MCP... ");
try
{
    await mcp.ConnectAsync();
    Console.WriteLine("conectado.");
    await PrintToolsAsync();
}
catch (Exception ex)
{
    Console.WriteLine();
    Error($"No se pudo conectar al servidor MCP en {config.Mcp.Url}: {ex.Message}\n" +
          "¿Está iniciado? Ejecuta: dotnet run --project src/AsistenteMusical.McpServer");
    return 1;
}

Console.WriteLine("Escribe tu mensaje. Comandos: /ayuda /herramientas /config /nueva /debug /mcp /salir");

// Ctrl+C cancela la llamada en curso sin cerrar la app; sin llamada en curso, cierra.
CancellationTokenSource? current = null;
Console.CancelKeyPress += (_, e) =>
{
    if (current is null) return;
    e.Cancel = true;
    current.Cancel();
};

while (true)
{
    Console.WriteLine();
    Console.Write("Tú: ");
    var line = Console.ReadLine();
    if (line is null) break;
    line = line.Trim();
    if (line.Length == 0) continue;
    if (Console.IsInputRedirected) Console.WriteLine(line);   // eco para transcripciones

    if (line.StartsWith('/'))
    {
        var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        switch (parts[0].ToLowerInvariant())
        {
            case "/salir": return 0;
            case "/ayuda": PrintHelp(); break;
            case "/config": PrintConfig(); break;
            case "/nueva":
                orchestrator.Reset();
                Console.WriteLine("Conversación reiniciada.");
                break;
            case "/debug":
                observer.ShowRequestJson = !observer.ShowRequestJson;
                Console.WriteLine($"Impresión del JSON enviado a /api/chat: {(observer.ShowRequestJson ? "activada" : "desactivada")}.");
                break;
            case "/herramientas": await Run(_ => PrintToolsAsync()); break;
            case "/mcp": await Run(ct => CallToolDirectAsync(parts, ct)); break;
            default: Error($"Comando desconocido: {parts[0]}. Escribe /ayuda."); break;
        }
        continue;
    }

    await Run(ct => orchestrator.SendAsync(line, ct));
}
return 0;

async Task Run(Func<CancellationToken, Task> action)
{
    current = new CancellationTokenSource();
    try { await action(current.Token); }
    catch (OperationCanceledException) when (current.IsCancellationRequested) { Error("Cancelado."); }
    catch (TaskCanceledException) { Error($"Tiempo agotado ({config.Llm.TimeoutSeconds} s) esperando a Ollama. Prueba un modelo más ligero o sube Llm:TimeoutSeconds."); }
    catch (LlmException ex) { Error(ex.Message); }
    catch (HttpRequestException ex) { Error($"Error de conexión: {ex.Message}\n¿Están iniciados Ollama (ollama serve, {config.Llm.BaseUrl}) y el servidor MCP ({config.Mcp.Url})?"); }
    catch (Exception ex) { Error($"Error inesperado: {ex.Message}"); }
    finally { current.Dispose(); current = null; }
}

async Task CallToolDirectAsync(string[] parts, CancellationToken ct)
{
    if (parts.Length < 2) { Error("Uso: /mcp <herramienta> <json>   Ej: /mcp buscar_canciones {\"consulta\":\"hello\",\"limite\":25}"); return; }
    JsonElement args;
    try { args = JsonDocument.Parse(parts.Length > 2 ? parts[2] : "{}").RootElement; }
    catch (JsonException ex) { Error($"JSON inválido: {ex.Message}"); return; }

    ConsoleChatObserver.Write(ConsoleColor.Yellow, $"[MCP] Llamada directa (sin LLM): {parts[1]} {args.GetRawText()}");
    var result = await mcp.CallToolAsync(parts[1], McpToolAdapter.ToArguments(args), ct);
    ToolResultRenderer.Render(McpToolAdapter.ResultToText(result));
}

async Task PrintToolsAsync()
{
    var tools = await orchestrator.RefreshToolsAsync();
    Console.WriteLine($"Herramientas MCP descubiertas ({tools.Count}):");
    foreach (var t in tools) Console.WriteLine($"  - {t.Name}: {t.Description}");
}

async Task CheckOllamaAsync()
{
    try
    {
        using var tags = JsonDocument.Parse(await http.GetStringAsync(config.Llm.BaseUrl.TrimEnd('/') + "/api/tags"));
        var models = tags.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetProperty("name").GetString()).ToList();
        var model = config.Llm.Model.Contains(':') ? config.Llm.Model : config.Llm.Model + ":latest";
        if (!models.Contains(model))
            Error($"El modelo '{config.Llm.Model}' no está descargado en Ollama. Ejecuta: ollama pull {config.Llm.Model}");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        Error($"Ollama no responde en {config.Llm.BaseUrl}. ¿Está iniciado? Ejecuta: ollama serve");
    }
}

void PrintConfig()
{
    Console.WriteLine("Configuración efectiva");
    Console.WriteLine($"  Modelo local:  {config.Llm.Model}   (think={config.Llm.Think?.ToString().ToLowerInvariant() ?? "no se envía"}, num_ctx={config.Llm.NumCtx}, temperature={config.Llm.Temperature})");
    Console.WriteLine($"  API del LLM:   {config.Llm.ChatUrl}");
    Console.WriteLine($"  Servidor MCP:  {config.Mcp.Url}");
    Console.WriteLine($"  Máx. llamadas: {config.Chat.MaxToolIterations}   timeout: {config.Llm.TimeoutSeconds} s");
    Console.WriteLine();
}

void PrintHelp() => Console.WriteLine("""
    /ayuda                     Lista los comandos.
    /herramientas              Vuelve a consultar las herramientas del servidor MCP.
    /config                    Muestra la configuración efectiva.
    /nueva                     Reinicia la conversación (conserva el system prompt).
    /debug                     Activa o desactiva la impresión del JSON enviado a /api/chat.
    /mcp <herramienta> <json>  Llama una herramienta directamente, sin LLM.
    /salir                     Termina.
    Ctrl+C                     Cancela la llamada en curso.
    """);

void Error(string message) => ConsoleChatObserver.Write(ConsoleColor.Red, message);
