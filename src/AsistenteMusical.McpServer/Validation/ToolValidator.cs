using AsistenteMusical.McpServer.Models;
using AsistenteMusical.McpServer.Text;

namespace AsistenteMusical.McpServer.Validation;

/// <summary>Validaciones de argumentos de las herramientas. Devuelven null si el valor es válido.</summary>
public static class ToolValidator
{
    public const int MaxResultados = 10;
    public static readonly string[] Agrupaciones = ["ninguno", "artista", "genero"];

    public static ToolError? ValidarConsulta(string? consulta)
    {
        if (string.IsNullOrWhiteSpace(consulta))
            return new(ErrorCodes.ConsultaVacia, "consulta", "La consulta no puede estar vacía. Escribe el nombre de una canción.");
        var n = consulta.Trim().Length;
        return n is < 2 or > 100
            ? new(ErrorCodes.ConsultaLongitudInvalida, "consulta", $"La consulta debe tener entre 2 y 100 caracteres. Recibido: {n}.")
            : null;
    }

    public static ToolError? ValidarLimite(int limite) => limite is < 1 or > MaxResultados
        ? new(ErrorCodes.LimiteFueraDeRango, "limite", $"El límite debe estar entre 1 y {MaxResultados}. Recibido: {limite}.")
        : null;

    public static ToolError? ValidarId(string? id) => string.IsNullOrWhiteSpace(id)
        ? new(ErrorCodes.IdInvalido, "id", "El id de la canción es obligatorio. Usa el 'id' de un resultado de buscar_canciones.")
        : null;

    public static ToolError? ValidarNombre(string? nombre) =>
        Longitud("nombre", nombre, 1, 150, ErrorCodes.NombreRequerido, "El nombre de la canción es obligatorio.");

    public static ToolError? ValidarGenero(string? genero) =>
        Longitud("genero", genero, 2, 50, ErrorCodes.GeneroRequerido, "El género es obligatorio. Pídele al usuario el género de la canción.");

    /// <summary>Con <paramref name="requerido"/> = false, null o vacío se aceptan (artista omitido).</summary>
    public static ToolError? ValidarArtista(string? artista, bool requerido)
    {
        if (!requerido && string.IsNullOrWhiteSpace(artista)) return null;
        return Longitud("artista", artista, 1, 100, ErrorCodes.ArtistaRequerido, "El nombre del artista es obligatorio.");
    }

    private static readonly string[] Omitidos = ["none", "null", "nil", "n a", "na", "desconocido", "sin artista", "no se", "ninguno", "unknown", "anonimo"];

    /// <summary>Los modelos pequeños a veces mandan "None" o "desconocido" en vez de omitir un campo opcional.</summary>
    public static string? Opcional(string? valor) =>
        string.IsNullOrWhiteSpace(valor) || Omitidos.Contains(TextNormalizer.Normalize(valor)) ? null : valor.Trim();

    public static ToolError? ValidarAgrupacion(string? valor, out string agrupacion)
    {
        agrupacion = TextNormalizer.Normalize(valor) is { Length: > 0 } n ? n : "ninguno";
        return Agrupaciones.Contains(agrupacion)
            ? null
            : new(ErrorCodes.AgrupacionInvalida, "agrupar_por",
                $"Agrupación '{valor}' no válida. Valores permitidos: {string.Join(", ", Agrupaciones)}.");
    }

    private static ToolError? Longitud(string campo, string? valor, int min, int max, string codigoVacio, string mensajeVacio)
    {
        if (string.IsNullOrWhiteSpace(valor)) return new(codigoVacio, campo, mensajeVacio);
        var n = valor.Trim().Length;
        if (n < min) return new(ErrorCodes.CampoDemasiadoCorto, campo, $"El campo '{campo}' debe tener al menos {min} caracteres.");
        if (n > max) return new(ErrorCodes.CampoDemasiadoLargo, campo, $"El campo '{campo}' admite como máximo {max} caracteres. Recibido: {n}.");
        return null;
    }
}
