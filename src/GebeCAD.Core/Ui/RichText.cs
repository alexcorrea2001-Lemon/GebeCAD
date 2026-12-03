using System.Text;

namespace GebeCAD.Core.Ui;

public enum RichBlockKind
{
    Heading,
    Paragraph,
    Bullet,
}

/// <summary>Trozo de texto, en negrita o no.</summary>
public sealed record RichRun(string Text, bool Bold);

/// <summary>Bloque de texto con formato: título, párrafo o viñeta.</summary>
public sealed record RichBlock(RichBlockKind Kind, IReadOnlyList<RichRun> Runs)
{
    public bool Equals(RichBlock? other) => other is not null && Kind == other.Kind && Runs.SequenceEqual(other.Runs);
    public override int GetHashCode() => HashCode.Combine(Kind, Runs.Count);
}

/// <summary>
/// Lee el formato sencillo de las notas de versión (títulos con #, viñetas con - o *, **negrita**,
/// `código`) para mostrarlo con formato en lugar de enseñar los símbolos.
/// </summary>
public static class RichText
{
    public static IReadOnlyList<RichBlock> Parse(string? text)
    {
        var blocks = new List<RichBlock>();
        if (string.IsNullOrWhiteSpace(text)) return blocks;
        RichBlockKind? kind = null;
        var current = new StringBuilder();

        void Flush()
        {
            if (kind is { } k && current.Length > 0) blocks.Add(new RichBlock(k, Runs(current.ToString())));
            kind = null;
            current.Clear();
        }

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                Flush();
                continue;
            }
            if (line.StartsWith('#'))
            {
                Flush();
                kind = RichBlockKind.Heading;
                current.Append(line.TrimStart('#').Trim());
                Flush();
                continue;
            }
            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                Flush();
                kind = RichBlockKind.Bullet;
                current.Append(line[2..].Trim());
                continue;
            }
            // Línea que sigue a la anterior: continúa el párrafo o la viñeta.
            if (kind is null) kind = RichBlockKind.Paragraph;
            else current.Append(' ');
            current.Append(line);
        }
        Flush();
        return blocks;
    }

    private static IReadOnlyList<RichRun> Runs(string text)
    {
        text = text.Replace("`", "");
        var runs = new List<RichRun>();
        var i = 0;
        while (i < text.Length)
        {
            var open = text.IndexOf("**", i, StringComparison.Ordinal);
            var close = open < 0 ? -1 : text.IndexOf("**", open + 2, StringComparison.Ordinal);
            if (open < 0 || close < 0)
            {
                runs.Add(new RichRun(text[i..], false));
                break;
            }
            if (open > i) runs.Add(new RichRun(text[i..open], false));
            if (close > open + 2) runs.Add(new RichRun(text[(open + 2)..close], true));
            i = close + 2;
        }
        return runs;
    }
}
