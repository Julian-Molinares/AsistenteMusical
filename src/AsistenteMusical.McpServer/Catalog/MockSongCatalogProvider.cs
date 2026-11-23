using System.Text.Json;
using AsistenteMusical.McpServer.Models;
using AsistenteMusical.McpServer.Text;

namespace AsistenteMusical.McpServer.Catalog;

/// <summary>Catálogo simulado sobre un JSON con la forma de GET /v1/search?type=track de Spotify.</summary>
public sealed class MockSongCatalogProvider : ISongCatalogProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private readonly List<(CatalogSong Song, string Nombre, string NombreYArtistas)> _songs;

    public string Nombre => "Mock";

    public MockSongCatalogProvider(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        var file = JsonSerializer.Deserialize<MockFile>(stream, JsonOptions)
                   ?? throw new InvalidDataException($"Catálogo vacío o inválido: {filePath}");
        _songs = file.Tracks.Items.Select(ToSong)
            .Select(s => (s, TextNormalizer.Normalize(s.Nombre), TextNormalizer.Normalize($"{s.Nombre} {string.Join(' ', s.Artistas)}")))
            .ToList();
    }

    public Task<IReadOnlyList<CatalogSong>> SearchAsync(string consulta, int limite, CancellationToken ct = default)
    {
        var q = TextNormalizer.Normalize(consulta);
        IReadOnlyList<CatalogSong> result = _songs
            .Select(e => (e.Song, Score: SimilarityScorer.Score(q, e.Nombre, e.NombreYArtistas)))
            .Where(x => x.Score >= SimilarityScorer.MinScore)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Song.Anio ?? 0)
            .ThenBy(x => x.Song.Id, StringComparer.Ordinal)
            .Take(limite)
            .Select(x => x.Song)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<CatalogSong?> GetByIdAsync(string id, CancellationToken ct = default) =>
        Task.FromResult(_songs.Select(e => e.Song).FirstOrDefault(s => s.Id == id.Trim()));

    private CatalogSong ToSong(MockTrack t) => new(
        t.Id,
        t.Name,
        t.Artists.Select(a => a.Name).ToList(),
        t.Artists.SelectMany(a => a.Genres ?? []).FirstOrDefault(),   // en Spotify real saldría de GET /v1/artists/{id}
        t.Album?.Name,
        t.Album?.ReleaseDate is { Length: >= 4 } d && int.TryParse(d[..4], out var y) ? y : null,
        Nombre);

    private sealed record MockFile(MockTracks Tracks);
    private sealed record MockTracks(List<MockTrack> Items);
    private sealed record MockTrack(string Id, string Name, List<MockArtist> Artists, MockAlbum? Album);
    private sealed record MockArtist(string Id, string Name, List<string>? Genres);
    private sealed record MockAlbum(string Name, string? ReleaseDate);
}
