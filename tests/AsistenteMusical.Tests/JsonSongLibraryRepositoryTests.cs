using System.Text.Json;
using AsistenteMusical.McpServer.Library;
using AsistenteMusical.McpServer.Models;

namespace AsistenteMusical.Tests;

public sealed class JsonSongLibraryRepositoryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("biblioteca-test-").FullName;
    private string LibFile => Path.Combine(_dir, "biblioteca.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static SavedSong Song(string nombre, string? artista, string genero) =>
        new() { Nombre = nombre, Artista = artista, Genero = genero, Origen = "manual" };

    [Fact]
    public async Task Se_crea_desde_el_seed()
    {
        var seed = Path.Combine(AppContext.BaseDirectory, "data", "biblioteca.seed.json");
        var repo = new JsonSongLibraryRepository(LibFile, seed);
        Assert.Equal(4, (await repo.GetAllAsync()).Count);
        Assert.True(File.Exists(LibFile));
    }

    [Fact]
    public async Task Agregar_persiste_con_escritura_atomica()
    {
        var repo = new JsonSongLibraryRepository(LibFile);
        Assert.True(await repo.AddAsync(Song("Canción", "Artista", "Rock")));

        using var doc = JsonDocument.Parse(File.ReadAllText(LibFile));   // sigue siendo JSON válido
        Assert.Contains("Canción", File.ReadAllText(LibFile));          // acentos legibles
        Assert.False(File.Exists(LibFile + ".tmp"));
        Assert.Single(await new JsonSongLibraryRepository(LibFile).GetAllAsync());
    }

    [Fact]
    public async Task Rechaza_duplicados_sin_distinguir_acentos_ni_mayusculas()
    {
        var repo = new JsonSongLibraryRepository(LibFile);
        Assert.True(await repo.AddAsync(Song("Canción", "Artista", "Rock")));
        Assert.False(await repo.AddAsync(Song("CANCION", "artista", "Pop")));
        Assert.True(await repo.AddAsync(Song("Canción", null, "Rock")));   // otro artista (ninguno) → no es duplicado
    }

    [Fact]
    public async Task Agrupa_por_artista_con_sin_artista()
    {
        var repo = new JsonSongLibraryRepository(LibFile);
        await repo.AddAsync(Song("A", "The Beatles", "Rock"));
        await repo.AddAsync(Song("B", "the beatles", "Rock"));
        await repo.AddAsync(Song("C", null, "Pop"));

        var grupos = await repo.GetGroupedAsync("artista");
        Assert.Equal(2, grupos.Single(g => g.Clave == "The Beatles").Total);
        Assert.Equal(1, grupos.Single(g => g.Clave == JsonSongLibraryRepository.SinArtista).Total);
    }

    [Fact]
    public async Task Filtra_sin_distinguir_acentos_y_parcial()
    {
        var repo = new JsonSongLibraryRepository(LibFile);
        await repo.AddAsync(Song("A", "The Beatles", "Rock"));
        await repo.AddAsync(Song("B", "Daft Punk", "Electrónica"));
        await repo.AddAsync(Song("C", null, "Electrónica"));

        Assert.Single(await repo.GetByArtistAsync("beatles"));
        Assert.Equal(2, (await repo.GetByGenreAsync("ELECTRONICA")).Count);
    }

    [Fact]
    public async Task Archivo_corrupto_se_respalda_y_arranca_vacio()
    {
        File.WriteAllText(LibFile, "{ esto no es json");
        var repo = new JsonSongLibraryRepository(LibFile);
        Assert.Empty(await repo.GetAllAsync());
        Assert.Single(Directory.GetFiles(_dir, "biblioteca.json.corrupto-*"));
    }
}
