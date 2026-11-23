using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AsistenteMusical.ChatCore.Mcp;

/// <summary>Lo que el orquestador necesita del servidor MCP (permite usar un doble en las pruebas).</summary>
public interface IMcpToolClient
{
    Task<IReadOnlyList<Tool>> ListToolsAsync(CancellationToken ct = default);
    Task<CallToolResult> CallToolAsync(string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken ct = default);
}

/// <summary>Conexión Streamable HTTP al servidor MCP. Si la conexión se cae, reconecta una vez y reintenta.</summary>
public sealed class McpConnection(string url) : IMcpToolClient, IAsyncDisposable
{
    private McpClient? _client;

    public string Url => url;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        await DisposeAsync();
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(url),
            TransportMode = HttpTransportMode.StreamableHttp,
            Name = "AsistenteMusical.Chat"
        });
        _client = await McpClient.CreateAsync(transport, cancellationToken: ct);
    }

    public Task<IReadOnlyList<Tool>> ListToolsAsync(CancellationToken ct = default) =>
        WithReconnect(async c => (IReadOnlyList<Tool>)(await c.ListToolsAsync(cancellationToken: ct)).Select(t => t.ProtocolTool).ToList(), ct);

    public Task<CallToolResult> CallToolAsync(string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken ct = default) =>
        WithReconnect(async c => await c.CallToolAsync(name, arguments, cancellationToken: ct), ct);

    private async Task<T> WithReconnect<T>(Func<McpClient, Task<T>> operation, CancellationToken ct)
    {
        if (_client is null) await ConnectAsync(ct);
        try { return await operation(_client!); }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            await ConnectAsync(ct);   // un solo reintento; si vuelve a fallar, la excepción llega al llamador
            return await operation(_client!);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null) await _client.DisposeAsync();
        _client = null;
    }
}
