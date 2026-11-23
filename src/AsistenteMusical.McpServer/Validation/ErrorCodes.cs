namespace AsistenteMusical.McpServer.Validation;

public static class ErrorCodes
{
    public const string ConsultaVacia = "CONSULTA_VACIA";
    public const string ConsultaLongitudInvalida = "CONSULTA_LONGITUD_INVALIDA";
    public const string LimiteFueraDeRango = "LIMITE_FUERA_DE_RANGO";
    public const string IdInvalido = "ID_INVALIDO";
    public const string CancionNoEncontrada = "CANCION_NO_ENCONTRADA";
    public const string NombreRequerido = "NOMBRE_REQUERIDO";
    public const string GeneroRequerido = "GENERO_REQUERIDO";
    public const string ArtistaRequerido = "ARTISTA_REQUERIDO";
    public const string CampoDemasiadoCorto = "CAMPO_DEMASIADO_CORTO";
    public const string CampoDemasiadoLargo = "CAMPO_DEMASIADO_LARGO";
    public const string CancionDuplicada = "CANCION_DUPLICADA";
    public const string AgrupacionInvalida = "AGRUPACION_INVALIDA";
    public const string ErrorProveedor = "ERROR_PROVEEDOR";
    public const string ErrorAlmacenamiento = "ERROR_ALMACENAMIENTO";
}
