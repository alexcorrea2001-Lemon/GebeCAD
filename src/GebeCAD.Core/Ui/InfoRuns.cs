namespace GebeCAD.Core.Ui;

/// <summary>
/// Renglón de la ficha técnica partido en trozos (0.26): el nombre de cada dato normal y su valor en negrita.
/// «Tramos: 7 · Piquetes: 2» → «Tramos: » [7] « · Piquetes: » [2]. Lo que va entre paréntesis después del valor y
/// los avisos (⚠) no van en negrita.
/// </summary>
public static class InfoRuns
{
    public readonly record struct Run(string Text, bool Bold);

    public static IReadOnlyList<Run> Parse(string? line)
    {
        var runs = new List<Run>();
        if (string.IsNullOrEmpty(line)) return runs;
        if (line.StartsWith('⚠'))
        {
            runs.Add(new Run(line, false));
            return runs;
        }
        void Add(string text, bool bold)
        {
            if (text.Length == 0) return;
            if (runs.Count > 0 && runs[^1].Bold == bold) runs[^1] = new Run(runs[^1].Text + text, bold);
            else runs.Add(new Run(text, bold));
        }
        var inValue = false;
        var segments = line.Split(" · ");
        for (var i = 0; i < segments.Length; i++)
        {
            if (i > 0) Add(" · ", false);
            var seg = segments[i];
            var colon = seg.IndexOf(": ", StringComparison.Ordinal);
            if (colon >= 0)
            {
                Add(seg[..(colon + 2)], false);
                var value = seg[(colon + 2)..];
                var paren = value.IndexOf(" (", StringComparison.Ordinal);
                if (paren > 0)
                {
                    Add(value[..paren], true);
                    Add(value[paren..], false);
                }
                else Add(value, true);
                inValue = true;
            }
            else Add(seg, inValue);
        }
        return runs;
    }
}
