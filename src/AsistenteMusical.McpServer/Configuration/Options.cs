namespace AsistenteMusical.McpServer.Configuration;

public sealed class ServerOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5000;
    public string Path { get; set; } = "/mcp";
}

public sealed class CatalogOptions
{
    public string Provider { get; set; } = "Mock";
    public string MockFile { get; set; } = "data/mock-catalog.json";
    public int MaxResults { get; set; } = 10;
    public int SearchCacheMinutes { get; set; } = 30;
}

public sealed class LibraryOptions
{
    public string File { get; set; } = "data/biblioteca.json";
    public string? SeedFile { get; set; } = "data/biblioteca.seed.json";
}
