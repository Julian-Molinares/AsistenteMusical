using System.Text.Json;

namespace AsistenteMusical.Chat.Console;

using Console = System.Console;

/// <summary>Presenta el resultado de una herramienta (solo presentación; las decisiones son del LLM).</summary>
public static class ToolResultRenderer
{
    private const string Indent = "      ";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly (string Header, string Field)[] SearchColumns =
        [("#", "opcion"), ("Nombre", "nombre"), ("Artista", "artista"), ("Género", "genero"), ("Año", "anio"), ("Id", "id")];
    private static readonly (string Header, string Field)[] LibraryColumns =
        [("Nombre", "nombre"), ("Artista", "artista"), ("Género", "genero"), ("Año", "anio"), ("Origen", "origen")];

    public static void Render(string result)
    {
        JsonElement root;
        try { root = JsonDocument.Parse(result).RootElement; }
        catch (JsonException) { Write(ConsoleColor.Yellow, $"[MCP] Resultado: {result}"); return; }

        if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False)
        {
            var error = root.GetProperty("error");
            Write(ConsoleColor.Red, $"[MCP] Resultado (error): {Text(error, "codigo")} - {Text(error, "mensaje")}");
            return;
        }

        Write(ConsoleColor.Yellow, $"[MCP] Resultado (ok): {(root.TryGetProperty("mensaje", out var m) ? m.GetString() : "")}");
        if (!root.TryGetProperty("datos", out var datos)) return;

        if (datos.TryGetProperty("resultados", out var resultados)) Table(resultados, SearchColumns, maxRows: 10);
        else if (datos.TryGetProperty("grupos", out var grupos))
            foreach (var g in grupos.EnumerateArray())
            {
                Console.WriteLine($"{Indent}▸ {Text(g, "clave")} ({Text(g, "total")})");
                Table(g.GetProperty("canciones"), LibraryColumns);
            }
        else if (datos.TryGetProperty("canciones", out var canciones)) Table(canciones, LibraryColumns);
        else if (datos.TryGetProperty("guardada", out var guardada)) Table(JsonDocument.Parse($"[{guardada.GetRawText()}]").RootElement, LibraryColumns);
        else Console.WriteLine(Indent + JsonSerializer.Serialize(datos, Indented).ReplaceLineEndings("\n" + Indent));
    }

    private static void Table(JsonElement rows, (string Header, string Field)[] columns, int maxRows = int.MaxValue)
    {
        var data = rows.EnumerateArray().Take(maxRows)
            .Select(r => columns.Select(c => Truncate(Text(r, c.Field), 32)).ToArray()).ToList();
        if (data.Count == 0) return;

        var widths = columns.Select((c, i) => Math.Max(c.Header.Length, data.Max(r => r[i].Length))).ToArray();
        string Line(IEnumerable<string> cells) => Indent + string.Join("  ", cells.Select((v, i) => v.PadRight(widths[i]))).TrimEnd();

        Console.WriteLine(Line(columns.Select(c => c.Header)));
        foreach (var r in data) Console.WriteLine(Line(r));
    }

    private static string Text(JsonElement e, string field) =>
        e.TryGetProperty(field, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()!,
            JsonValueKind.Null => "-",
            _ => v.GetRawText()
        } : "-";

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static void Write(ConsoleColor color, string text)
    {
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ResetColor();
    }
}
