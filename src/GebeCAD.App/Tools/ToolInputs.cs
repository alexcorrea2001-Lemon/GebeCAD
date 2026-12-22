using GebeCAD.Core.Input;

namespace GebeCAD.App.Tools;

/// <summary>Campos numéricos (en cm) que una herramienta muestra en el panel derecho.</summary>
internal sealed class ToolInputs
{
    public ToolInputs(string title, params (string Label, string Default)[] fields)
    {
        Title = title;
        Labels = fields.Select(f => f.Label).ToArray();
        Values = fields.Select(f => f.Default).ToArray();
    }

    /// <summary>
    /// Modo de la caja de datos, común a todas las herramientas y hasta que se cambie: true = Valor (manda lo escrito),
    /// false = Cursor (mandan los clics).
    /// </summary>
    public static bool ValueMode { get; set; }

    /// <summary>Qué campo fijo de la caja (Ini, Fin, Dist, X, Y, Ang) es cada valor, y qué significa aquí. Null = valor propio.</summary>
    public (DataField Field, string Meaning)?[] Map { get; init; } = [];

    /// <summary>Valores que se eligen de una lista desplegable (0.29): índice del valor y textos. El valor es el elegido, desde 0.</summary>
    public (int Index, Func<IReadOnlyList<string>> Items)[] Choices { get; init; } = [];

    public Func<IReadOnlyList<string>>? ItemsOf(int index)
    {
        foreach (var c in Choices)
            if (c.Index == index) return c.Items;
        return null;
    }

    /// <summary>Elemento elegido en la lista de ese valor.</summary>
    public int Choice(int index) => int.TryParse(Values[index], out var n) && n >= 0 ? n : 0;

    public DataField? FieldOf(int index) => index >= 0 && index < Map.Length ? Map[index]?.Field : null;

    /// <summary>Índice del valor que va en ese campo fijo, o -1.</summary>
    public int IndexOf(DataField field) => Array.FindIndex(Map, m => m?.Field == field);

    /// <summary>¿Ese valor también lo puede dar el ratón (vacío = con el ratón)?</summary>
    public bool IsMouseField(int index) => index >= 0 && index < Labels.Length
        && (Labels[index].Contains("ratón", StringComparison.Ordinal) || Labels[index].Contains("donde hagas clic", StringComparison.Ordinal) || Labels[index].StartsWith('Δ'));

    /// <summary>¿Hay escrita alguna medida que también puede dar el ratón?</summary>
    public bool HasTyped => Enumerable.Range(0, Values.Length).Any(i => IsMouseField(i) && !IsEmpty(i));

    /// <summary>Vacía las medidas que puede dar el ratón (al pasar a Cursor).</summary>
    public void ClearTyped()
    {
        for (var i = 0; i < Values.Length; i++)
            if (IsMouseField(i)) Values[i] = "";
    }

    public string Title { get; }
    public string[] Labels { get; }
    public string[] Values { get; }

    /// <summary>Campos de texto libre (no son números: no se comprueban como operaciones).</summary>
    public int[] TextFields { get; init; } = [];

    /// <summary>Textos de las casillas opcionales (por ejemplo «Es un porcentaje»).</summary>
    public string[] OptionTexts { get; init; } = [];

    private bool[]? options;

    /// <summary>Estado de cada casilla, en el mismo orden que <see cref="OptionTexts"/>.</summary>
    public bool[] Options => options ??= new bool[OptionTexts.Length];

    /// <summary>Las opciones se excluyen entre sí (se ven como botones de opción y siempre hay una elegida).</summary>
    public bool ExclusiveOptions { get; init; }

    /// <summary>Elige la opción <paramref name="index"/> (con opciones excluyentes, quita las demás).</summary>
    public void SelectOption(int index)
    {
        if (ExclusiveOptions)
            for (var i = 0; i < Options.Length; i++) Options[i] = i == index;
        else Options[index] = true;
    }

    /// <summary>Opción elegida (con opciones excluyentes), o -1.</summary>
    public int SelectedOption => Array.IndexOf(Options, true);

    /// <summary>Estado de la primera casilla.</summary>
    public bool Option => Options.Length > 0 && Options[0];

    /// <summary>
    /// Índice del campo X de una posición (el Y es el siguiente). El pop-up de valores exactos lo rellena
    /// con la posición donde se abrió. Null si la herramienta no tiene campos de posición.
    /// </summary>
    public int? PositionField { get; init; }

    /// <summary>Acción del botón del panel (y de Intro en los campos); null si no hay botón.</summary>
    public string? ButtonText { get; init; }

    /// <summary>Lee el campo como medida en cm y la devuelve en mm. Si no es válido, informa y devuelve false.</summary>
    public bool TryGetMm(int index, Action<string> report, out double mm)
    {
        if (Units.TryParse(Values[index], out mm)) return true;
        report($"«{Units.Text(Labels[index])}» no es un número válido. Escribe, por ejemplo, 12,5");
        return false;
    }

    /// <summary>Campo opcional en cm: vacío = null (sin valor). Si tiene texto no válido, informa y devuelve false.</summary>
    /// <summary>¿El campo está vacío? (vacío = lo decide el ratón).</summary>
    public bool IsEmpty(int index) => string.IsNullOrWhiteSpace(Values[index]);

    public bool TryGetOptionalMm(int index, Action<string> report, out double? mm)
    {
        mm = null;
        if (string.IsNullOrWhiteSpace(Values[index])) return true;
        if (!TryGetMm(index, report, out var value)) return false;
        mm = value;
        return true;
    }

    /// <summary>Lee el campo como número sin unidades (por ejemplo un porcentaje); acepta operaciones y «%» final.</summary>
    public bool TryGetNumber(int index, Action<string> report, out double value)
    {
        if (Calculator.TryEvaluate(Values[index], out value, out _)) return true;
        value = 0;
        report($"«{Labels[index]}» no es un número válido.");
        return false;
    }
}
