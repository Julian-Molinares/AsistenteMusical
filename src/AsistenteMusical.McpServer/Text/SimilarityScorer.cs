namespace AsistenteMusical.McpServer.Text;

/// <summary>Puntuación 0–100 de qué tan "parecida" es una canción a la consulta. Todas las entradas ya normalizadas.</summary>
public static class SimilarityScorer
{
    public const int MinScore = 30;

    public static int Score(string consulta, string nombre, string nombreYArtistas)
    {
        if (consulta.Length == 0) return 0;
        if (nombre == consulta) return 100;
        if (nombre.StartsWith(consulta, StringComparison.Ordinal)) return 85;
        if (nombre.Contains(consulta, StringComparison.Ordinal)) return 70;

        var palabras = nombreYArtistas.Split(' ').ToHashSet();
        var tokens = consulta.Split(' ');
        if (tokens.All(palabras.Contains)) return 65;

        var sim = Similarity(consulta, nombre);   // tolera errores como "despasito"
        if (sim >= 0.75) return 50 + (int)Math.Round((sim - 0.75) / 0.25 * 10);

        return (int)Math.Round(10.0 * tokens.Count(palabras.Contains) / tokens.Length);
    }

    public static double Similarity(string a, string b)
    {
        var max = Math.Max(a.Length, b.Length);
        return max == 0 ? 1 : 1.0 - (double)Levenshtein(a, b) / max;
    }

    private static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= b.Length; j++)
                curr[j] = Math.Min(Math.Min(curr[j - 1], prev[j]) + 1, prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, curr) = (curr, prev);
        }
        return prev[b.Length];
    }
}
