namespace AsistenteMusical.ChatCore.Configuration;

public sealed class AppConfig
{
    public McpOptions Mcp { get; set; } = new();
    public LlmOptions Llm { get; set; } = new();
    public ChatOptions Chat { get; set; } = new();
}

public sealed class McpOptions
{
    public string Url { get; set; } = "http://localhost:5000/mcp";
}

public sealed class LlmOptions
{
    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string ChatPath { get; set; } = "/api/chat";
    public string Model { get; set; } = "qwen3.5:9b";
    /// <summary>null = no se envía (para modelos que no admiten el parámetro "think").</summary>
    public bool? Think { get; set; }
    public double Temperature { get; set; } = 0.2;
    public int NumCtx { get; set; } = 8192;
    public int TimeoutSeconds { get; set; } = 180;

    public string ChatUrl => BaseUrl.TrimEnd('/') + ChatPath;
}

public sealed class ChatOptions
{
    public int MaxToolIterations { get; set; } = 6;
    public bool ShowRequestJson { get; set; }
}
