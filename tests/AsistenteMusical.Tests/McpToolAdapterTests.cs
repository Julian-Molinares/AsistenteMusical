using System.Text.Json;
using AsistenteMusical.ChatCore.Mcp;
using ModelContextProtocol.Protocol;

namespace AsistenteMusical.Tests;

public class McpToolAdapterTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Argumentos_como_objeto()
    {
        var args = McpToolAdapter.ToArguments(Json("""{"consulta":"hello","limite":5}"""));
        Assert.Equal("hello", ((JsonElement)args["consulta"]!).GetString());
        Assert.Equal(5, ((JsonElement)args["limite"]!).GetInt32());
    }

    [Fact]
    public void Argumentos_como_string_json()
    {
        var args = McpToolAdapter.ToArguments(Json("""  "{\"consulta\":\"hello\"}"  """));
        Assert.Equal("hello", ((JsonElement)args["consulta"]!).GetString());
    }

    [Theory]
    [InlineData("\"no es json\"")]
    [InlineData("\"\"")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    public void Argumentos_invalidos_dan_diccionario_vacio(string json) =>
        Assert.Empty(McpToolAdapter.ToArguments(Json(json)));

    [Fact]
    public void Argumentos_ausentes_dan_diccionario_vacio() => Assert.Empty(McpToolAdapter.ToArguments(default));

    [Fact]
    public void Conversion_del_esquema()
    {
        var schema = Json("""{"type":"object","properties":{"consulta":{"type":"string"}},"required":["consulta"]}""");
        var tool = McpToolAdapter.ToOllamaTool(new Tool { Name = "buscar_canciones", Description = "Busca", InputSchema = schema });

        Assert.Equal("function", tool.Type);
        Assert.Equal("buscar_canciones", tool.Function.Name);
        Assert.Equal("Busca", tool.Function.Description);
        Assert.Equal("consulta", tool.Function.Parameters.GetProperty("required")[0].GetString());
    }

    [Fact]
    public void Resultado_usa_el_texto_y_no_el_nombre_del_tipo()
    {
        var r = new CallToolResult { Content = [new TextContentBlock { Text = """{"ok":true}""" }] };
        Assert.Equal("""{"ok":true}""", McpToolAdapter.ResultToText(r));
        Assert.Equal("Sin resultado.", McpToolAdapter.ResultToText(new CallToolResult { Content = [] }));
    }
}
