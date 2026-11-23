using AsistenteMusical.McpServer.Validation;

namespace AsistenteMusical.Tests;

public class ToolValidatorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Consulta_vacia(string? consulta) =>
        Assert.Equal(ErrorCodes.ConsultaVacia, ToolValidator.ValidarConsulta(consulta)?.Codigo);

    [Theory]
    [InlineData(1)]
    [InlineData(101)]
    public void Consulta_longitud_invalida(int largo) =>
        Assert.Equal(ErrorCodes.ConsultaLongitudInvalida, ToolValidator.ValidarConsulta(new string('x', largo))?.Codigo);

    [Theory]
    [InlineData(2)]
    [InlineData(100)]
    public void Consulta_valida(int largo) => Assert.Null(ToolValidator.ValidarConsulta(new string('x', largo)));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void Limite(int limite, bool valido)
    {
        var error = ToolValidator.ValidarLimite(limite);
        if (valido) Assert.Null(error);
        else Assert.Equal(ErrorCodes.LimiteFueraDeRango, error?.Codigo);
    }

    [Fact]
    public void Agrupacion_invalida() =>
        Assert.Equal(ErrorCodes.AgrupacionInvalida, ToolValidator.ValidarAgrupacion("fecha", out _)?.Codigo);

    [Theory]
    [InlineData("Género", "genero")]
    [InlineData("ARTISTA", "artista")]
    [InlineData(null, "ninguno")]
    public void Agrupacion_valida_se_normaliza(string? valor, string esperado)
    {
        Assert.Null(ToolValidator.ValidarAgrupacion(valor, out var agrupacion));
        Assert.Equal(esperado, agrupacion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Genero_vacio(string? genero) =>
        Assert.Equal(ErrorCodes.GeneroRequerido, ToolValidator.ValidarGenero(genero)?.Codigo);

    [Fact]
    public void Genero_demasiado_largo() =>
        Assert.Equal(ErrorCodes.CampoDemasiadoLargo, ToolValidator.ValidarGenero(new string('x', 51))?.Codigo);

    [Fact]
    public void Artista_null_aceptado_si_es_opcional() => Assert.Null(ToolValidator.ValidarArtista(null, requerido: false));

    [Fact]
    public void Artista_requerido() =>
        Assert.Equal(ErrorCodes.ArtistaRequerido, ToolValidator.ValidarArtista(" ", requerido: true)?.Codigo);

    [Theory]
    [InlineData("None", null)]
    [InlineData("desconocido", null)]
    [InlineData("N/A", null)]
    [InlineData("  ", null)]
    [InlineData(" Adele ", "Adele")]
    public void Opcional_trata_marcadores_como_omitido(string valor, string? esperado) =>
        Assert.Equal(esperado, ToolValidator.Opcional(valor));

    [Fact]
    public void Nombre_requerido() => Assert.Equal(ErrorCodes.NombreRequerido, ToolValidator.ValidarNombre("")?.Codigo);
}
