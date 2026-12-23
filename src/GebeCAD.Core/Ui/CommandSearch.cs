using System.Globalization;
using System.Text;

namespace GebeCAD.Core.Ui;

/// <summary>Buscador de comandos (Ctrl+K): sin distinguir mayúsculas ni tildes.</summary>
public static class CommandSearch
{
    public static IReadOnlyList<UiCommand> Find(string? query, int max = 10) => Find(query, CommandCatalog.All, max);

    public static IReadOnlyList<UiCommand> Find(string? query, IReadOnlyList<UiCommand> among, int max = 10)
    {
        var q = Normalize(query ?? "").Trim();
        if (q.Length == 0) return among.Take(max).ToArray();
        var scored = among
            .Select((c, i) => (c, i, score: Score(c, q)))
            .Where(x => x.score >= 0)
            .ToList();
        // Si hay coincidencias por nombre o palabra clave, no se mezclan con las que solo coinciden por dentro del texto.
        if (scored.Any(x => x.score <= 2)) scored.RemoveAll(x => x.score == 3);
        return scored
            .OrderBy(x => x.score).ThenBy(x => x.i)
            .Take(max)
            .Select(x => x.c)
            .ToArray();
    }

    private static int Score(UiCommand c, string q)
    {
        var name = Normalize(c.Name);
        if (name.StartsWith(q, StringComparison.Ordinal)) return 0;
        if (Words(name).Any(w => w.StartsWith(q, StringComparison.Ordinal))) return 1;
        if (Words(Normalize(c.Keywords)).Any(w => w.StartsWith(q, StringComparison.Ordinal))) return 2;
        if (name.Contains(q, StringComparison.Ordinal) || Normalize(c.Description).Contains(q, StringComparison.Ordinal)) return 3;
        return -1;
    }

    private static string[] Words(string s) => s.Split([' ', '-', '…', '(', ')'], StringSplitOptions.RemoveEmptyEntries);

    internal static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }
}
