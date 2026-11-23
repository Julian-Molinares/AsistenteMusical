using System.Reflection;
using AsistenteMusical.McpServer.Catalog;
using AsistenteMusical.McpServer.Configuration;
using AsistenteMusical.McpServer.Library;
using AsistenteMusical.McpServer.Tools;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);

var server = builder.Configuration.GetSection("Server").Get<ServerOptions>() ?? new();
builder.WebHost.UseUrls($"http://{server.Host}:{server.Port}");

builder.Services.Configure<CatalogOptions>(builder.Configuration.GetSection("Catalog"));
builder.Services.Configure<LibraryOptions>(builder.Configuration.GetSection("Library"));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<SearchResultCache>();

string FromContentRoot(string path) => Path.Combine(builder.Environment.ContentRootPath, path);

builder.Services.AddSingleton<ISongLibraryRepository>(sp =>
{
    var o = sp.GetRequiredService<IOptions<LibraryOptions>>().Value;
    return new JsonSongLibraryRepository(
        FromContentRoot(o.File),
        o.SeedFile is null ? null : FromContentRoot(o.SeedFile),
        sp.GetRequiredService<ILogger<JsonSongLibraryRepository>>());
});

// Selección del proveedor de catálogo por configuración.
builder.Services.AddSingleton<ISongCatalogProvider>(sp =>
{
    var o = sp.GetRequiredService<IOptions<CatalogOptions>>().Value;
    return o.Provider switch
    {
        "Mock" => new MockSongCatalogProvider(FromContentRoot(o.MockFile)),
        // "Spotify" / "YouTube": NO implementar hasta que se indique (plan, sección 13).
        _ => throw new InvalidOperationException($"Proveedor de catálogo '{o.Provider}' no implementado. Usa 'Mock'.")
    };
});

builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithTools<MusicTools>();

var app = builder.Build();

// Falla al arrancar (no en la primera llamada) si el catálogo o la biblioteca no se pueden cargar.
var catalogo = app.Services.GetRequiredService<ISongCatalogProvider>();
app.Services.GetRequiredService<ISongLibraryRepository>();

var mcpUrl = $"http://{server.Host}:{server.Port}{server.Path}";
var herramientas = typeof(MusicTools).GetMethods()
    .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name)
    .OfType<string>()
    .ToList();

app.MapGet("/", () => Results.Ok(new
{
    servicio = "AsistenteMusical MCP",
    mcp = mcpUrl,
    proveedorCatalogo = catalogo.Nombre,
    herramientas,
    estado = "activo"
}));
app.MapMcp(server.Path);

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine("════════════════════════════════════════");
    Console.WriteLine(" Servidor MCP - Asistente Musical");
    Console.WriteLine($" URL MCP:       {mcpUrl}");
    Console.WriteLine($" Proveedor:     {catalogo.Nombre}");
    Console.WriteLine($" Herramientas ({herramientas.Count}):");
    foreach (var h in herramientas) Console.WriteLine($"   - {h}");
    Console.WriteLine("════════════════════════════════════════");
});

app.Run();
