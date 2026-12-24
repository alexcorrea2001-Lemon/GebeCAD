using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Puntos de un arreglo (0.45), como las reglas de arreglo de AccuMark: por cada centímetro que se pida, qué parte se mueve cada punto. Un clic en un
/// punto o en una línea lo pone; otro con lo mismo escrito, lo quita. Enseña cómo queda la pieza con lo que se escriba en «Probar con».
/// </summary>
internal sealed class AlterationTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action inputsChanged) : GradeTool(editor, view, report, note)
{
    private const int Which = 0, NewName = 1, Across = 2, Up = 3, Try_ = 4;

    private ToolInputs? inputs;
    private (PatternDocument Doc, int Version, string Key)? tried;
    private IReadOnlyList<Vec2[]> lines = [];

    public override ToolInputs Inputs => inputs ??= new("Puntos del arreglo", ("Arreglo", "0"), ("Nombre (si es nuevo)", ""), ("A la derecha, % de lo que se pida (con menos, a la izquierda)", "0"), ("Hacia arriba, % (con menos, hacia abajo)", "-100"), ("Probar con (cm)", "5"))
    {
        TextFields = [NewName],
        Choices = [(Which, () => [.. Doc.Alterations.Select(a => a.Name), "Uno nuevo"])],
        ShowIf = [(NewName, x => x.Choice(Which) >= Doc.Alterations.Count)],
    };

    public override bool HasPopup => false;

    /// <summary>El arreglo elegido, o null si es uno nuevo.</summary>
    private Alteration? Chosen => Inputs.Choice(Which) < Doc.Alterations.Count ? Doc.Alterations[Inputs.Choice(Which)] : null;

    public override string Hint => Chosen is { } a
        ? $"{a.Name}: haz clic en cada punto que se mueve, o en una línea entera (otra vez, para quitarlo) · con 0 y 0 se queda quieto"
        : "Puntos del arreglo: escribe cómo se llama y haz clic en los puntos que se mueven, o en una línea entera";

    /// <summary>Elige el arreglo con el que se trabaja (desde la ventana de largos).</summary>
    public void Choose(string? name)
    {
        var at = name is null ? -1 : Doc.Alterations.ToList().FindIndex(a => a.Name == name);
        Inputs.Values[Which] = (at < 0 ? Doc.Alterations.Count : at).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        int[] points = Editor.HitPoint(screenPx, View) is { } point ? [point.Id] : Editor.HitLine(screenPx, View) is { } line ? [line.StartPointId, line.EndPointId] : [];
        if (points.Length == 0)
        {
            Say("Haz clic sobre un punto o sobre una línea.");
            return;
        }
        if (!Inputs.TryGetNumber(Across, Say, out var x) || !Inputs.TryGetNumber(Up, Say, out var y)) return;
        var share = new Vec2(x / 100, y / 100);
        var name = Chosen?.Name ?? Inputs.Values[NewName];
        // Si todos los puntos ya se movían eso mismo, el clic los quita.
        var remove = Chosen is { } now && points.All(id => now.Points.TryGetValue(id, out var own) && own.DistanceTo(share) < 1e-9);
        if (!Run(() => new SetSpecialSizesCommand(remove ? SpecialSizes.WithoutPoints(Doc.Alterations, name, points) : SpecialSizes.WithPoints(Doc.Alterations, name, points, share), Doc.SpecialSizes, null, "Puntos del arreglo"))) return;
        Choose(SpecialSizes.Find(Doc.Alterations, name)?.Name);
        Inputs.Values[NewName] = "";
        inputsChanged(); // el nuevo ya está en la lista
        var of = Chosen?.Points.Count ?? 0;
        Tell($"{Chosen?.Name}: {(of == 1 ? "1 punto" : $"{of} puntos")}. Cuánto se pide en cada talla se pone en «Largos y a medida».");
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Editor.HitPoint(MouseScreen, v) is { } hover) Preview.Marker(dc, v, hover.Position);
        else Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        if (Chosen is not { } a) return;
        var amount = Units.TryParse(Inputs.Values[Try_], out var mm) ? mm : 0;
        foreach (var line in Tried(a, amount)) Preview.Polyline(dc, v, line, Preview.Pen);
        foreach (var (id, share) in a.Points)
        {
            if (Doc.FindPoint(id) is not { } p) continue;
            Preview.Marker(dc, v, p.Position);
            var to = p.Position + share * amount;
            if (to.DistanceTo(p.Position) > 0.01) Preview.Polyline(dc, v, [p.Position, to], Preview.Highlight);
        }
    }

    /// <summary>Las líneas que cambian, como quedarían con esa medida en la talla base.</summary>
    private IReadOnlyList<Vec2[]> Tried(Alteration a, double amount)
    {
        var key = $"{a.Name}|{amount}";
        if (tried is { } t && ReferenceEquals(t.Doc, Doc) && t.Version == Doc.Version && t.Key == key) return lines;
        tried = (Doc, Doc.Version, key);
        lines = [];
        if (amount == 0 || a.Points.Count == 0) return lines;
        try
        {
            var copy = Doc.CloneForPreview();
            new SetSpecialSizesCommand(copy.Alterations, [new SpecialSize("prueba", copy.Sizes.BaseName, new Dictionary<string, double> { [a.Name] = amount })]).Do(copy);
            var sized = copy.ForSize(copy.Sizes.Count);
            lines = [.. copy.Lines.Where(l => l.PointIds.Any(id => sized.FindPoint(id)!.Position.DistanceTo(copy.FindPoint(id)!.Position) > 1e-6)).Select(l => sized.LinePolyline(l).ToArray())];
        }
        catch (ArgumentException)
        {
            // La medida de prueba no vale: no se enseña nada.
        }
        return lines;
    }
}
