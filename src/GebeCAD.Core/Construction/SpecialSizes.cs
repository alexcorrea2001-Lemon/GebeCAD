using System.Globalization;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Preparar arreglos y tallas especiales (0.45): qué puntos mueve cada arreglo, un largo para todas las tallas y leer lo que se escribe.</summary>
public static class SpecialSizes
{
    public const int MaxNameLength = 40;
    public const double MaxAmountMm = 2000;

    /// <summary>Ese arreglo mueve esos puntos esa parte. Si no existe, se crea; si ya movía alguno, se cambia.</summary>
    public static IReadOnlyList<Alteration> WithPoints(IReadOnlyList<Alteration> all, string name, IEnumerable<int> points, Vec2 share)
    {
        name = name.Trim();
        if (name.Length == 0) throw new ArgumentException("Escribe cómo se llama el arreglo, por ejemplo «Largo de pierna».");
        var own = Find(all, name) ?? new Alteration(name, new Dictionary<int, Vec2>());
        var now = new Dictionary<int, Vec2>(own.Points);
        foreach (var id in points) now[id] = share;
        var made = own with { Points = now };
        return Find(all, name) is null ? [.. all, made] : [.. all.Select(a => ReferenceEquals(a, own) ? made : a)];
    }

    public static IReadOnlyList<Alteration> WithoutPoints(IReadOnlyList<Alteration> all, string name, IEnumerable<int> points)
    {
        var out_ = points.ToHashSet();
        return [.. all.Select(a => !SameName(a.Name, name) ? a : a with { Points = a.Points.Where(p => !out_.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value) })];
    }

    public static Alteration? Find(IReadOnlyList<Alteration> all, string name) => all.FirstOrDefault(a => SameName(a.Name, name.Trim()));

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Un largo para todas las tallas de la tabla: «36 L», «38 L»… Las que ya estén con ese nombre toman las medidas nuevas.</summary>
    public static IReadOnlyList<SpecialSize> ForAll(PatternDocument doc, IReadOnlyList<SpecialSize> all, string suffix, IReadOnlyDictionary<string, double> amounts)
    {
        suffix = suffix.Trim();
        if (suffix.Length == 0) throw new ArgumentException("Escribe qué se añade al nombre de la talla, por ejemplo «L».");
        var list = all.ToList();
        foreach (var size in doc.Sizes.Names)
        {
            var name = $"{size} {suffix}";
            var at = list.FindIndex(s => SameName(s.Name, name));
            if (at >= 0) list[at] = list[at] with { Size = size, Amounts = amounts };
            else list.Add(new SpecialSize(name, size, amounts));
        }
        return list;
    }

    /// <summary>De qué largo es («L» en «40 L»), o null si no es uno: la de un cliente, o una con otro nombre.</summary>
    public static string? SuffixOf(SpecialSize size) =>
        !size.Custom && size.Name.StartsWith(size.Size + " ", StringComparison.OrdinalIgnoreCase) && size.Name[(size.Size.Length + 1)..].Trim() is { Length: > 0 } suffix ? suffix : null;

    /// <summary>
    /// Lo escrito en una casilla, en mm: «2» son dos centímetros más, «−1,5» uno y medio menos, y «=76», que el cliente mide 76: se resta lo que mide esa
    /// talla. Vacío es nada.
    /// </summary>
    public static double ParseAmount(string text, Alteration alteration, string size)
    {
        text = text.Trim();
        if (text.Length == 0) return 0;
        var measure = text.StartsWith('=');
        var number = (measure ? text[1..] : text.TrimStart('+')).Trim().Replace('−', '-');
        if (!Calculator.TryEvaluate(number, out var cm, out _) || !double.IsFinite(cm))
            throw new ArgumentException($"{alteration.Name}: «{text}» no es una medida. Escribe, por ejemplo, 2 o -1,5 (lo que cambia), o =76 (lo que mide).");
        if (!measure) return Math.Round(cm * 10, 6);
        if (!alteration.Measures.TryGetValue(size, out var own))
            throw new ArgumentException($"{alteration.Name}: para escribir lo que mide el cliente hace falta saber cuánto mide la talla {size}. Escríbelo en «Medidas de cada talla».");
        return Math.Round(cm * 10 - own, 6);
    }

    /// <summary>Comprueba arreglos y tallas antes de guardarlos. Devuelve el motivo si algo no vale, o null.</summary>
    public static string? Validate(PatternDocument doc, IReadOnlyList<Alteration> alterations, IReadOnlyList<SpecialSize> sizes)
    {
        if (alterations.Count > 200) return "Hay demasiados arreglos.";
        if (alterations.Any(a => string.IsNullOrWhiteSpace(a.Name) || a.Name.Length > MaxNameLength)) return $"Cada arreglo necesita un nombre, de {MaxNameLength} letras como mucho.";
        if (alterations.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != alterations.Count) return "Hay dos arreglos con el mismo nombre.";
        if (alterations.Any(a => a.Points.Values.Any(v => !v.IsFinite || Math.Abs(v.X) > 100 || Math.Abs(v.Y) > 100))) return "Hay un punto que se mueve una parte no válida.";
        if (alterations.Any(a => a.Measures.Values.Any(v => !double.IsFinite(v) || v <= 0 || v > 10_000))) return "Las medidas de cada talla tienen que ser mayores que cero.";
        if (sizes.Count > 500) return "Hay demasiadas tallas especiales.";
        var names = new HashSet<string>(doc.Sizes.Names, StringComparer.OrdinalIgnoreCase);
        foreach (var s in sizes)
        {
            if (string.IsNullOrWhiteSpace(s.Name) || s.Name.Trim() != s.Name || s.Name.Length > MaxNameLength) return $"Cada talla especial necesita un nombre, de {MaxNameLength} letras como mucho.";
            if (!names.Add(s.Name)) return $"Hay dos tallas que se llaman «{s.Name}».";
            if (!doc.Sizes.Names.Contains(s.Size)) return $"«{s.Name}» sale de la talla {s.Size}, que no está en la tabla de tallas.";
            foreach (var (name, mm) in s.Amounts)
            {
                if (alterations.All(a => a.Name != name)) return $"«{s.Name}» lleva el arreglo «{name}», que no existe.";
                if (!double.IsFinite(mm) || Math.Abs(mm) > MaxAmountMm) return $"«{s.Name}»: {name} no puede cambiar más de {MaxAmountMm / 10:0} cm.";
            }
        }
        return null;
    }

    /// <summary>«+5 cm de Largo, −2 cm de Cintura», o «sin arreglos».</summary>
    public static string Describe(SpecialSize size)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var parts = size.Amounts.Where(a => a.Value != 0).Select(a => $"{(a.Value > 0 ? "+" : "−")}{(Math.Abs(a.Value) / 10).ToString("0.##", es)} cm de {a.Key}").ToArray();
        return parts.Length == 0 ? "sin arreglos" : string.Join(", ", parts);
    }
}
