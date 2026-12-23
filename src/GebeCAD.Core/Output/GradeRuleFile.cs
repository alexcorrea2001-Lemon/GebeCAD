using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Output;

/// <summary>
/// Tabla de reglas de escalado (.rul) que acompaña a un DXF AAMA / ASTM (0.46): texto con las tallas, la talla base y, en cada
/// regla, cuánto se mueve el punto en cada talla contado desde la base. Aquí, siempre en mm.
/// </summary>
public sealed partial record GradeRuleFile(string Name, IReadOnlyList<string> Sizes, string Sample, IReadOnlyDictionary<int, Vec2[]> Totals)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [GeneratedRegex(@"^\s*RULE\s*:\s*([A-Z]*)\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex RuleStart();

    [GeneratedRegex(@"[-+]?(\d+\.?\d*|\.\d+)(E[-+]?\d+)?", RegexOptions.IgnoreCase)]
    private static partial Regex Number();

    public static GradeRuleFile Read(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var rules = RuleStart().Matches(text);
        var head = rules.Count > 0 ? text[..rules[0].Index] : text;
        if (Field(head, "SIZE LIST") is not { Length: > 0 } list) throw new ArgumentException("No es una tabla de reglas: no dice qué tallas tiene (SIZE LIST).");
        var count = int.TryParse(Field(head, "NUMBER OF SIZES"), NumberStyles.Integer, Inv, out var c) ? c : (int?)null;
        var sizes = SizesOf(list, count);
        var sample = Field(head, "SAMPLE SIZE") ?? "";
        var factor = (Field(head, "UNITS") ?? "").StartsWith("ENGLISH", StringComparison.OrdinalIgnoreCase) ? 25.4 : 1;
        var totals = new Dictionary<int, Vec2[]>();
        for (var r = 0; r < rules.Count; r++)
        {
            var number = int.Parse(rules[r].Groups[2].Value, Inv);
            var from = rules[r].Index + rules[r].Length;
            var body = text[from..(r + 1 < rules.Count ? rules[r + 1].Index : text.Length)];
            var values = Number().Matches(body).Select(m => double.Parse(m.Value, NumberStyles.Float, Inv)).ToArray();
            if (values.Length < 2 * sizes.Length) throw new ArgumentException($"En la tabla de reglas, a la regla {number} le faltan tallas.");
            totals[number] = [.. Enumerable.Range(0, sizes.Length).Select(k => new Vec2(values[2 * k], values[2 * k + 1]) * factor)];
        }
        return new GradeRuleFile(Field(head, "GRADE RULE TABLE") ?? "", sizes, sample, totals);
    }

    /// <summary>Lo que hay detrás de «CLAVE:», hasta la clave siguiente (puede ocupar varios renglones).</summary>
    private static string? Field(string head, string key)
    {
        var m = Regex.Match(head, $@"^\s*{key}\s*:(.*?)(?=^[^\n:]*[A-Z][^\n:]*:|\z)", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    /// <summary>Las tallas van separadas por espacios, comas o renglones; si el nombre lleva espacios, no se parte por ellos.</summary>
    private static string[] SizesOf(string list, int? count)
    {
        static string[] By(string s, params char[] by) => [.. s.Split(by, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
        var all = By(list, ' ', ',', '\t', '\n');
        if (count is null || all.Length == count) return all;
        foreach (var by in new[] { new[] { ',', '\n' }, ['\t', '\n'], ['\n'] })
            if (By(list, by) is var some && some.Length == count) return some;
        return all;
    }

    public string Write(DateTime when)
    {
        var sb = new StringBuilder();
        void Line(string s) => sb.Append(s).Append("\r\n");
        Line("ASTM/D13 Proposal 1 VERSION: D6673-10");
        Line("AUTHOR: GEBECAD Professional");
        Line($"CREATION DATE: {when.ToString("dd-MM-yyyy", Inv)}");
        Line($"CREATION TIME: {when.ToString("HH:mm", Inv)}");
        Line("UNITS: METRIC");
        Line($"GRADE RULE TABLE: {Name}");
        Line($"SAMPLE SIZE: {Sample}");
        Line($"NUMBER OF SIZES: {Sizes.Count.ToString(Inv)}");
        Line($"SIZE LIST: {string.Join(Sizes.Any(s => s.Contains(' ')) ? "," : " ", Sizes)}");
        foreach (var (number, totals) in Totals.OrderBy(t => t.Key))
        {
            Line("");
            Line($"RULE: DELTA {number.ToString(Inv)}");
            foreach (var t in totals) Line($"{N(t.X)}, {N(t.Y)}");
        }
        return sb.ToString();
    }

    private static string N(double v) => (Math.Round(v, 4) + 0.0).ToString("0.0000", Inv);
}
