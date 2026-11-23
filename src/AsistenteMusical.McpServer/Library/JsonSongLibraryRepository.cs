using System.Text.Encodings.Web;
using System.Text.Json;
using AsistenteMusical.McpServer.Models;
using AsistenteMusical.McpServer.Text;

namespace AsistenteMusical.McpServer.Library;

/// <summary>Biblioteca en un archivo JSON. Se mantiene en memoria y cada cambio se escribe de forma atómica.</summary>
public sealed class JsonSongLibraryRepository : ISongLibraryRepository
{
    public const string SinArtista = "Sin artista";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _file;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly LibraryDocument _doc;

    public JsonSongLibraryRepository(string file, string? seedFile = null, ILogger? logger = null)
    {
        _file = Path.GetFullPath(file);
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        if (!File.Exists(_file) && seedFile is not null && File.Exists(seedFile))
            File.Copy(seedFile, _file);
        _doc = Load(logger);
    }

    public Task<IReadOnlyList<SavedSong>> GetAllAsync(CancellationToken ct = default) =>
        Locked(ct, () => (IReadOnlyList<SavedSong>)_doc.Canciones.ToList());

    public Task<IReadOnlyList<SavedSong>> GetByArtistAsync(string artista, CancellationToken ct = default)
    {
        var n = TextNormalizer.Normalize(artista);
        return Filter(ct, s => s.Artista is not null && TextNormalizer.Normalize(s.Artista).Contains(n));
    }

    public Task<IReadOnlyList<SavedSong>> GetByGenreAsync(string genero, CancellationToken ct = default)
    {
        var n = TextNormalizer.Normalize(genero);
        return Filter(ct, s => TextNormalizer.Normalize(s.Genero).Contains(n));
    }

    public Task<IReadOnlyList<SongGroup>> GetGroupedAsync(string agruparPor, CancellationToken ct = default)
    {
        Func<SavedSong, string> clave = agruparPor == "genero" ? s => s.Genero : s => s.Artista ?? SinArtista;
        return Locked(ct, () => (IReadOnlyList<SongGroup>)_doc.Canciones
            .GroupBy(s => TextNormalizer.Normalize(clave(s)))
            .Select(g => new SongGroup(clave(g.First()), g.Count(), g.ToList()))
            .OrderBy(g => g.Clave, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }

    public async Task<bool> AddAsync(SavedSong song, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var key = Key(song);
            if (_doc.Canciones.Any(s => Key(s) == key || (song.IdExterno is not null && s.IdExterno == song.IdExterno)))
                return false;

            _doc.Canciones.Add(song);
            try { Save(); }
            catch { _doc.Canciones.Remove(song); throw; }   // memoria y disco no se desincronizan
            return true;
        }
        finally { _lock.Release(); }
    }

    private static string Key(SavedSong s) => $"{TextNormalizer.Normalize(s.Nombre)}|{TextNormalizer.Normalize(s.Artista)}";

    private Task<IReadOnlyList<SavedSong>> Filter(CancellationToken ct, Func<SavedSong, bool> predicate) =>
        Locked(ct, () => (IReadOnlyList<SavedSong>)_doc.Canciones.Where(predicate).ToList());

    private async Task<T> Locked<T>(CancellationToken ct, Func<T> action)
    {
        await _lock.WaitAsync(ct);
        try { return action(); }
        finally { _lock.Release(); }
    }

    private void Save()
    {
        _doc.Actualizado = DateTimeOffset.UtcNow;
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_doc, JsonOptions));
        File.Move(tmp, _file, overwrite: true);
    }

    private LibraryDocument Load(ILogger? logger)
    {
        if (!File.Exists(_file)) return new();
        try
        {
            return JsonSerializer.Deserialize<LibraryDocument>(File.ReadAllText(_file), JsonOptions) ?? new();
        }
        catch (JsonException ex)
        {
            var backup = $"{_file}.corrupto-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(_file, backup);
            logger?.LogWarning(ex, "La biblioteca no era JSON válido. Se renombró a {Backup} y se inicia vacía.", backup);
            return new();
        }
    }
}
