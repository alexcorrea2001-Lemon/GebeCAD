using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Crear trazo (0.53; «Create Trace» y «Draft Trace» de AccuMark): se calca una pieza nueva de las líneas que se elijan, aunque se crucen, se pasen o sean
/// de varias piezas. Tres pasos: el contorno, las líneas de dentro (si las hay) y dónde se deja. El molde no cambia.
/// </summary>
internal sealed class TraceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : StepTool(editor, view, report, note), ITool
{
    private const int What = 0, Name = 1, Seam = 2;
    private const int Fold = 0, ToModel = 1;

    private readonly List<TracePick> contour = [];
    private readonly List<int> internals = [];
    private int step;

    /// <summary>El contorno que forman ahora las líneas elegidas y los extremos que faltan por unir.</summary>
    private (PatternDocument Doc, int Version, string Key, TraceRoute? Route, IReadOnlyList<Vec2> Loose)? found;

    /// <summary>La pieza tal como va a salir, para llevarla con el ratón: sus líneas y su centro.</summary>
    private (PatternDocument Doc, int Version, string Key, IReadOnlyList<Vec2>[] Lines, Vec2 Center)? made;

    public override ToolInputs Inputs { get; } = new("Crear trazo", ("Las líneas que elijas son", "0"), ("Nombre (vacío = Pieza y su número)", ""), ("Margen de las líneas sueltas (cm, vacío = el de siempre)", ""))
    {
        TextFields = [Name],
        Choices = [(What, () => ["La costura (el margen va por fuera)", "El corte (la costura va por dentro)"])],
        OptionTexts = ["Simétrica: la primera línea que elijas es el lomo", "Añadir al modelo"],
        More = [Name, Seam],
        MoreOptions = [ToModel],
        ButtonText = "Aplicar",
    };

    public override bool HasPopup => false;
    public override bool UsesFinish => true;

    public override string Hint => step switch
    {
        2 => "Crear trazo (3 de 3): haz clic donde va la pieza nueva · Esc vuelve atrás",
        1 => $"Crear trazo (2 de 3): haz clic en las líneas de dentro que quieras copiar ({internals.Count}) y pulsa Intro; si no hay, solo Intro · Esc vuelve atrás",
        _ when contour.Count == 0 => Inputs.Options[Fold]
            ? "Crear trazo (1 de 3): haz clic en la recta del lomo y después en las demás líneas del contorno"
            : "Crear trazo (1 de 3): haz clic en las líneas del contorno, en el trozo que se queda. Pueden cruzarse y ser de varias piezas",
        _ => ContourHint(),
    };

    private string ContourHint()
    {
        var (route, loose) = Now();
        return route is not null ? $"Crear trazo (1 de 3): contorno cerrado ({contour.Count} {(contour.Count == 1 ? "línea" : "líneas")}). Pulsa Intro para seguir"
            : loose.Count > 0 ? $"Crear trazo (1 de 3): {contour.Count} {(contour.Count == 1 ? "línea" : "líneas")}; quedan {loose.Count} extremos por unir (en rojo). Elige las líneas que los cierran"
            : $"Crear trazo (1 de 3): {contour.Count} líneas, pero no cierran una vuelta que pase por todas. Otro clic en una la quita";
    }

    /// <summary>Quita lo que ya no está en el dibujo.</summary>
    private void Clean()
    {
        contour.RemoveAll(p => Doc.FindLine(p.LineId) is null);
        internals.RemoveAll(id => Doc.FindLine(id) is null);
        if (contour.Count == 0) (step, made) = (0, null);
    }

    private (TraceRoute? Route, IReadOnlyList<Vec2> Loose) Now()
    {
        Clean();
        var key = string.Join(";", contour);
        if (found is not { } f || !ReferenceEquals(f.Doc, Doc) || f.Version != Doc.Version || f.Key != key)
        {
            var route = Tracing.Find(Doc, contour, out var loose);
            found = f = (Doc, Doc.Version, key, route, loose);
        }
        return (f.Route, f.Loose);
    }

    private TraceOptions Options() => new([.. internals], Inputs.Options[Fold], Inputs.Choice(What) == 1, EditRun.OptionalMm(Inputs, Seam) ?? defaultSeam(),
        Inputs.IsEmpty(Name) ? null : Inputs.Values[Name], Inputs.Options[ToModel]);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        Clean();
        if (step == 2)
        {
            Place();
            return;
        }
        if (LineUnder(screenPx) is not { } line) return;
        if (step == 1)
        {
            if (internals.Remove(line.Id)) return;
            if (contour.Any(p => p.LineId == line.Id)) Say("Esa línea ya es del contorno.");
            else internals.Add(line.Id);
            return;
        }
        if (contour.RemoveAll(p => p.LineId == line.Id) > 0) return;
        if (Inputs.Options[Fold] && contour.Count == 0 && line.PointIds.Count != 2) Say("El lomo tiene que ser una recta.");
        else contour.Add(new TracePick(line.Id, worldMm));
    }

    /// <summary>Intro, «Aplicar» o «Aceptar»: el paso siguiente.</summary>
    public override void Finish()
    {
        Clean();
        if (step == 2)
        {
            Place();
            return;
        }
        if (step == 0)
        {
            if (contour.Count == 0) Say("Haz clic en las líneas del contorno.");
            // Se dice por qué no cierra con las mismas palabras que al crearla.
            else if (Try(() => Tracing.Create(Doc, contour, Options() with { Internals = [] }, default))) step = 1;
            return;
        }
        // Se prueba entera antes de llevarla con el ratón: si algo no vale, se dice aquí.
        if (Try(() => Shape())) step = 2;
    }

    public override void Submit() => Finish();

    /// <summary>La pieza hecha en una copia, para dibujarla donde esté el ratón.</summary>
    private (IReadOnlyList<Vec2>[] Lines, Vec2 Center) Shape()
    {
        var key = string.Join(";", contour) + "|" + string.Join(",", internals) + "|" + Typed;
        if (made is { } m && ReferenceEquals(m.Doc, Doc) && m.Version == Doc.Version && m.Key == key) return (m.Lines, m.Center);
        var copy = Doc.CloneForPreview();
        var before = copy.Pieces.Select(p => p.Id).ToHashSet();
        Tracing.Create(copy, contour, Options(), default).Do(copy);
        var id = copy.Pieces.Last(p => !before.Contains(p.Id)).Id;
        var whole = copy.Whole;
        var piece = whole.FindPiece(id)!;
        var (sew, cut) = (whole.PieceSewLine(piece), whole.PieceCutLine(piece));
        IReadOnlyList<Vec2>[] lines = [[.. sew, sew[0]], [.. cut, cut[0]], .. piece.Internals.Select(i => whole.LinePolyline(whole.FindLine(i.LineId)!))];
        var center = new Vec2((cut.Min(p => p.X) + cut.Max(p => p.X)) / 2, (cut.Min(p => p.Y) + cut.Max(p => p.Y)) / 2);
        made = (Doc, Doc.Version, key, lines, center);
        return (lines, center);
    }

    /// <summary>La deja donde se ve.</summary>
    private void Place()
    {
        var before = Doc.Pieces.Select(p => p.Id).ToHashSet();
        if (!Run(() => Tracing.Create(Doc, contour, Options(), Cursor - Shape().Center))) return;
        if (Doc.Pieces.LastOrDefault(p => !before.Contains(p.Id)) is { } piece)
        {
            Editor.SelectPiece(piece.Id);
            Tell($"Creada «{piece.Name}» calcando {contour.Count} líneas. El molde no ha cambiado.");
        }
        Reset();
    }

    public override void Cancel()
    {
        if (step > 0) step--;
        else Reset();
    }

    public void Leave() => Reset();

    private void Reset()
    {
        contour.Clear();
        internals.Clear();
        (step, found, made) = (0, null, null);
    }

    private static readonly Pen LoosePen = MakeLoosePen();

    private static Pen MakeLoosePen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xD6, 0x45, 0x45)), 2.5);
        pen.Freeze();
        return pen;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        var (route, loose) = Now();
        if (step == 2)
        {
            try
            {
                var (lines, center) = Shape();
                var move = Cursor - center;
                for (var i = 0; i < lines.Length; i++) Preview.Polyline(dc, v, [.. lines[i].Select(p => p + move)], i == 1 ? Preview.Highlight : Preview.Pen);
                return;
            }
            catch (ArgumentException)
            {
                step = 1;
            }
        }
        if (Editor.HitLine(MouseScreen, v) is { } under && contour.All(p => p.LineId != under.Id)) Preview.Polyline(dc, v, Doc.LinePolyline(under), Preview.Pen);
        for (var k = 0; k < contour.Count; k++)
        {
            var poly = Doc.LinePolyline(Doc.FindLine(contour[k].LineId)!);
            // Cerrado, se resalta solo el trozo que se queda; si no, la línea entera.
            if (route is null) Preview.Polyline(dc, v, poly, Preview.Highlight);
            else Preview.Polyline(dc, v, poly, Preview.Pen);
            Preview.LabelAt(dc, v, Polyline.Closest(poly, contour[k].At).Point, Inputs.Options[Fold] && k == 0 ? "Lomo" : (k + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (route is not null) Preview.Polyline(dc, v, [.. route.Outline, route.Outline[0]], Preview.Highlight);
        foreach (var id in internals) Preview.Polyline(dc, v, Doc.LinePolyline(Doc.FindLine(id)!), Preview.Highlight);
        foreach (var p in loose) dc.DrawEllipse(null, LoosePen, Preview.P(v.WorldToScreen(p)), 7, 7);
    }
}
