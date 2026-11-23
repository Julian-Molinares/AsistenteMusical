using AsistenteMusical.McpServer.Catalog;

namespace AsistenteMusical.Tests;

public class MockCatalogSearchTests
{
    private readonly MockSongCatalogProvider _catalog =
        new(Path.Combine(AppContext.BaseDirectory, "data", "mock-catalog.json"));

    [Fact]
    public void Catalogo_tiene_al_menos_50_canciones() => Assert.True(CountAll() >= 50);

    [Fact]
    public async Task Hello_devuelve_las_4_versiones()
    {
        var r = await _catalog.SearchAsync("hello", 10);
        Assert.Equal(4, r.Count);
        Assert.All(r, s => Assert.Equal("Hello", s.Nombre));
        Assert.Equal("Adele", r[0].Artistas[0]);   // desempate: año más reciente
    }

    [Fact]
    public async Task Hello_adele_solo_devuelve_adele()
    {
        var r = await _catalog.SearchAsync("hello adele", 10);
        Assert.Equal("trk-0001", Assert.Single(r).Id);
    }

    [Fact]
    public async Task Tolera_errores_de_escritura()
    {
        var r = await _catalog.SearchAsync("despasito", 10);
        Assert.Equal("Despacito", r[0].Nombre);
    }

    [Fact]
    public async Task Ignora_acentos()
    {
        var conAcento = (await _catalog.SearchAsync("bésame", 10)).Select(s => s.Id);
        var sinAcento = (await _catalog.SearchAsync("besame", 10)).Select(s => s.Id);
        Assert.Equal(conAcento, sinAcento);
        Assert.Equal(3, conAcento.Count());
    }

    [Fact]
    public async Task Love_respeta_el_tope_de_10()
    {
        Assert.True((await _catalog.SearchAsync("love", 50)).Count > 10);   // el catálogo tiene más de 10
        Assert.Equal(10, (await _catalog.SearchAsync("love", 10)).Count);
    }

    [Fact]
    public async Task Sin_coincidencias_devuelve_vacio() =>
        Assert.Empty(await _catalog.SearchAsync("zzxqwv", 10));

    [Fact]
    public async Task Cancion_sin_genero()
    {
        var s = await _catalog.GetByIdAsync("trk-0099");
        Assert.NotNull(s);
        Assert.Null(s.Genero);
    }

    private int CountAll() =>
        System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "mock-catalog.json")))
            .RootElement.GetProperty("tracks").GetProperty("items").GetArrayLength();
}
