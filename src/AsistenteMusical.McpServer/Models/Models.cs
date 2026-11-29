using System.Text.Json.Serialization;

namespace AsistenteMusical.McpServer.Models;

/// <summary>Canción tal como la entrega un proveedor de catálogo (Mock, Spotify, YouTube).</summary>
public sealed record CatalogSong(
    string Id, string Nombre, IReadOnlyList<string> Artistas, string? Genero,
    string? Album, int? Anio, string Proveedor);

/// <summary>Canción guardada en la biblioteca del usuario.</summary>
public sealed record SavedSong
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public required string Nombre { get; init; }
    public string? Artista { get; init; }
    public required string Genero { get; init; }
    public string? Album { get; init; }
    public int? Anio { get; init; }
    public required string Origen { get; init; } // "catalogo" o "manual", luego quito esto
    public string? Proveedor { get; init; }
    public string? IdExterno { get; init; }
    public DateTimeOffset GuardadaEn { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class LibraryDocument
{
    public int Version { get; set; } = 1;
    public DateTimeOffset Actualizado { get; set; } = DateTimeOffset.UtcNow;
    public List<SavedSong> Canciones { get; set; } = [];
}

public sealed record SongGroup(string Clave, int Total, IReadOnlyList<SavedSong> Canciones);

public sealed record ToolError(
    [property: JsonPropertyName("codigo")] string Codigo,
    [property: JsonPropertyName("campo")] string? Campo,
    [property: JsonPropertyName("mensaje")] string Mensaje);

/// <summary>Sobre común de respuesta de todas las herramientas MCP.</summary>
public sealed record ToolResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("mensaje"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mensaje,
    [property: JsonPropertyName("datos"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Datos,
    [property: JsonPropertyName("error"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ToolError? Error)
{
    public static ToolResponse Exito(string mensaje, object? datos = null) => new(true, mensaje, datos, null);
    public static ToolResponse Fail(ToolError error) => new(false, null, null, error);
    public static ToolResponse Fail(string codigo, string? campo, string mensaje) => Fail(new(codigo, campo, mensaje));
}
