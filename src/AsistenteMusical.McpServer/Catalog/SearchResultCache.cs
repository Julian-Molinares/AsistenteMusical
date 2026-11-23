using AsistenteMusical.McpServer.Configuration;
using AsistenteMusical.McpServer.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AsistenteMusical.McpServer.Catalog;

/// <summary>Canciones devueltas por búsquedas recientes, por id. Al guardar no hace falta volver a consultar al proveedor.</summary>
public sealed class SearchResultCache(IMemoryCache cache, IOptions<CatalogOptions> options)
{
    private readonly TimeSpan _ttl = TimeSpan.FromMinutes(options.Value.SearchCacheMinutes);

    public void AddRange(IEnumerable<CatalogSong> songs)
    {
        foreach (var s in songs) cache.Set(Key(s.Id), s, _ttl);
    }

    public CatalogSong? Get(string id) => cache.TryGetValue(Key(id.Trim()), out CatalogSong? s) ? s : null;

    private static string Key(string id) => "cancion:" + id;
}
