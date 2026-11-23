using System.ComponentModel;
using System.Text.Json;
using AsistenteMusical.McpServer.Catalog;
using AsistenteMusical.McpServer.Library;
using AsistenteMusical.McpServer.Models;
using AsistenteMusical.McpServer.Validation;
using ModelContextProtocol.Server;

namespace AsistenteMusical.McpServer.Tools;

/// <summary>Herramientas MCP. Todas devuelven el sobre JSON { ok, mensaje, datos } o { ok:false, error }.</summary>
[McpServerToolType]
public sealed class MusicTools(
    ISongCatalogProvider catalog,
    ISongLibraryRepository library,
    SearchResultCache cache,
    ILogger<MusicTools> logger)
{
    public sealed record SearchResultDto(int Opcion, string Id, string Nombre, string Artista, string? Genero, string? Album, int? Anio);

    [McpServerTool(Name = "buscar_canciones", ReadOnly = true)]
    [Description("Busca canciones en el catálogo musical por nombre, y opcionalmente por artista, por ejemplo 'hello adele'. " +
                 "Devuelve como máximo 10 opciones numeradas. Úsala cuando el usuario quiera encontrar una canción; " +
                 "después pregúntale cuál de las opciones es la que busca.")]
    public async Task<string> BuscarCanciones(
        [Description("Nombre de la canción, opcionalmente con el artista. Ej: 'hello adele'")] string consulta,
        [Description("Máximo de resultados, entre 1 y 10. Por defecto 10.")] int limite = 10,
        CancellationToken ct = default)
    {
        if ((ToolValidator.ValidarConsulta(consulta) ?? ToolValidator.ValidarLimite(limite)) is { } error)
            return Json(ToolResponse.Fail(error));

        consulta = consulta.Trim();
        IReadOnlyList<CatalogSong> canciones;
        try { canciones = await catalog.SearchAsync(consulta, limite, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Error del proveedor de catálogo");
            return Json(ToolResponse.Fail(ErrorCodes.ErrorProveedor, null, "No fue posible consultar el catálogo en este momento."));
        }

        cache.AddRange(canciones);
        var resultados = canciones.Take(ToolValidator.MaxResultados)   // tope en el servidor, aunque el proveedor devuelva más
            .Select((c, i) => new SearchResultDto(i + 1, c.Id, c.Nombre, string.Join(", ", c.Artistas), c.Genero, c.Album, c.Anio))
            .ToList();
        return Json(ToolResponse.Exito(
            resultados.Count == 0
                ? $"No se encontraron canciones parecidas a '{consulta}'."
                : resultados.Count == 1
                    ? $"Se encontró 1 canción parecida a '{consulta}'."
                    : $"Se encontraron {resultados.Count} canciones parecidas a '{consulta}'.",
            new { consulta, total = resultados.Count, resultados }));
    }

    [McpServerTool(Name = "guardar_cancion_encontrada")]
    [Description("Guarda en la biblioteca del usuario una canción que salió en una búsqueda previa. " +
                 "Requiere el 'id' exacto del resultado elegido por el usuario.")]
    public async Task<string> GuardarCancionEncontrada(
        [Description("Id exacto de la canción tal como aparece en los resultados de buscar_canciones. Ej: 'trk-0001'")] string id,
        [Description("Género de la canción. Opcional: solo envíalo si el usuario lo indicó o si la canción no tiene género.")] string? genero = null,
        CancellationToken ct = default)
    {
        var generoDado = ToolValidator.Opcional(genero);
        if ((ToolValidator.ValidarId(id) ?? (generoDado is null ? null : ToolValidator.ValidarGenero(generoDado))) is { } error)
            return Json(ToolResponse.Fail(error));

        CatalogSong? song;
        try { song = cache.Get(id) ?? await catalog.GetByIdAsync(id.Trim(), ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Error del proveedor de catálogo");
            return Json(ToolResponse.Fail(ErrorCodes.ErrorProveedor, null, "No fue posible consultar el catálogo en este momento."));
        }
        if (song is null)
            return Json(ToolResponse.Fail(ErrorCodes.CancionNoEncontrada, "id",
                $"No existe una canción con id '{id}'. Usa un id de los resultados de buscar_canciones."));

        var artista = string.Join(", ", song.Artistas);
        var generoFinal = generoDado ?? song.Genero;
        if (generoFinal is null)
            return Json(ToolResponse.Fail(ErrorCodes.GeneroRequerido, "genero",
                $"La canción '{song.Nombre}' de {artista} no tiene género en el catálogo. " +
                "Pregúntale al usuario el género y vuelve a llamar a esta herramienta con 'genero'."));

        return await Guardar(new SavedSong
        {
            Nombre = song.Nombre, Artista = artista, Genero = generoFinal, Album = song.Album, Anio = song.Anio,
            Origen = "catalogo", Proveedor = song.Proveedor, IdExterno = song.Id
        }, ct);
    }

    [McpServerTool(Name = "guardar_cancion_manual")]
    [Description("Guarda una canción escrita por el usuario sin buscarla en el catálogo. " +
                 "'nombre' y 'genero' son obligatorios; 'artista' es opcional y se puede omitir.")]
    public async Task<string> GuardarCancionManual(
        [Description("Nombre de la canción (obligatorio).")] string nombre,
        [Description("Género musical (obligatorio). Ej: 'Rock', 'Pop', 'Bolero'.")] string genero,
        [Description("Artista (opcional). Si el usuario no lo sabe, no incluyas este campo; no envíes 'None' ni 'desconocido'.")] string? artista = null,
        CancellationToken ct = default)
    {
        artista = ToolValidator.Opcional(artista);
        if ((ToolValidator.ValidarNombre(nombre) ?? ToolValidator.ValidarGenero(genero) ?? ToolValidator.ValidarArtista(artista, requerido: false)) is { } error)
            return Json(ToolResponse.Fail(error));

        return await Guardar(new SavedSong { Nombre = nombre.Trim(), Genero = genero.Trim(), Artista = artista, Origen = "manual" }, ct);
    }

    [McpServerTool(Name = "listar_canciones_guardadas", ReadOnly = true)]
    [Description("Lista las canciones guardadas en la biblioteca del usuario. Puede agruparlas por artista o por género.")]
    public async Task<string> ListarCancionesGuardadas(
        [Description("Cómo agrupar: 'ninguno' (lista simple), 'artista' o 'genero'. Por defecto 'ninguno'.")] string agrupar_por = "ninguno",
        CancellationToken ct = default)
    {
        if (ToolValidator.ValidarAgrupacion(agrupar_por, out var agrupacion) is { } error)
            return Json(ToolResponse.Fail(error));

        var todas = await library.GetAllAsync(ct);
        if (todas.Count == 0)
            return Json(ToolResponse.Exito("La biblioteca está vacía.", new { total = 0, canciones = Array.Empty<SavedSong>() }));
        if (agrupacion == "ninguno")
            return Json(ToolResponse.Exito($"Tienes {todas.Count} canciones guardadas.", new { total = todas.Count, canciones = todas }));

        var grupos = await library.GetGroupedAsync(agrupacion, ct);
        return Json(ToolResponse.Exito(
            $"Tienes {todas.Count} canciones en {grupos.Count} grupos por {agrupacion}.",
            new { agrupadoPor = agrupacion, total = todas.Count, grupos }));
    }

    [McpServerTool(Name = "canciones_guardadas_por_artista", ReadOnly = true)]
    [Description("Devuelve las canciones guardadas de un artista. No distingue mayúsculas ni acentos y acepta parte del nombre.")]
    public async Task<string> CancionesPorArtista(
        [Description("Nombre del artista, completo o parcial. Ej: 'beatles'")] string artista,
        CancellationToken ct = default)
    {
        if (ToolValidator.ValidarArtista(artista, requerido: true) is { } error) return Json(ToolResponse.Fail(error));
        var canciones = await library.GetByArtistAsync(artista.Trim(), ct);
        return Json(ToolResponse.Exito(
            canciones.Count == 0 ? $"No tienes canciones guardadas de '{artista}'." : $"Tienes {canciones.Count} canciones de '{artista}'.",
            new { artista, total = canciones.Count, canciones }));
    }

    [McpServerTool(Name = "canciones_guardadas_por_genero", ReadOnly = true)]
    [Description("Devuelve las canciones guardadas de un género. No distingue mayúsculas ni acentos.")]
    public async Task<string> CancionesPorGenero(
        [Description("Género musical. Ej: 'rock', 'electronica'")] string genero,
        CancellationToken ct = default)
    {
        if (ToolValidator.ValidarGenero(genero) is { } error) return Json(ToolResponse.Fail(error));
        var canciones = await library.GetByGenreAsync(genero.Trim(), ct);
        return Json(ToolResponse.Exito(
            canciones.Count == 0 ? $"No tienes canciones guardadas del género '{genero}'." : $"Tienes {canciones.Count} canciones del género '{genero}'.",
            new { genero, total = canciones.Count, canciones }));
    }

    private async Task<string> Guardar(SavedSong song, CancellationToken ct)
    {
        var quien = song.Artista is null ? "" : $" de {song.Artista}";
        try
        {
            if (!await library.AddAsync(song, ct))
                return Json(ToolResponse.Fail(ErrorCodes.CancionDuplicada, null,
                    $"La canción '{song.Nombre}'{quien} ya está guardada en la biblioteca."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Error al escribir la biblioteca");
            return Json(ToolResponse.Fail(ErrorCodes.ErrorAlmacenamiento, null, "No fue posible guardar la canción en la biblioteca."));
        }
        return Json(ToolResponse.Exito($"Se guardó '{song.Nombre}'{quien} ({song.Genero}).", new { guardada = song }));
    }

    private static string Json(ToolResponse r) => JsonSerializer.Serialize(r, JsonSongLibraryRepository.JsonOptions);
}
