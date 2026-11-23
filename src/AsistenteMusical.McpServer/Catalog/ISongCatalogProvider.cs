using AsistenteMusical.McpServer.Models;

namespace AsistenteMusical.McpServer.Catalog;

/// <summary>Único punto de acceso al catálogo. Las herramientas no saben de dónde vienen los datos.</summary>
public interface ISongCatalogProvider
{
    string Nombre { get; }   // "Mock", "Spotify", "YouTube"
    Task<IReadOnlyList<CatalogSong>> SearchAsync(string consulta, int limite, CancellationToken ct = default);
    Task<CatalogSong?> GetByIdAsync(string id, CancellationToken ct = default);
}
