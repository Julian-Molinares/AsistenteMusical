using AsistenteMusical.McpServer.Models;

namespace AsistenteMusical.McpServer.Library;

public interface ISongLibraryRepository
{
    Task<IReadOnlyList<SavedSong>> GetAllAsync(CancellationToken ct = default);
    /// <summary>Devuelve false si la canción ya estaba guardada (mismo nombre+artista normalizados o mismo id externo).</summary>
    Task<bool> AddAsync(SavedSong song, CancellationToken ct = default);
    Task<IReadOnlyList<SavedSong>> GetByArtistAsync(string artista, CancellationToken ct = default);
    Task<IReadOnlyList<SavedSong>> GetByGenreAsync(string genero, CancellationToken ct = default);
    /// <summary><paramref name="agruparPor"/>: "artista" o "genero".</summary>
    Task<IReadOnlyList<SongGroup>> GetGroupedAsync(string agruparPor, CancellationToken ct = default);
}
