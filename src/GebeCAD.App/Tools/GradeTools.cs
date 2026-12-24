using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Base de las herramientas de escalado (0.36): eligen puntos y enseñan cómo quedarían las líneas en todas las tallas.</summary>
internal abstract class GradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    protected const string GrowthLabel = "Crece por talla (cm; uno, o uno por salto con «;»; vacío = nada)";

    private (PatternDocument Doc, int Version, string Key)? shown;
    private (Vec2[][] Lines, Vec2[] Marks) nest = ([], []);

    protected PointEntity? PointUnder(Vec2 screenPx)
    {
        var point = Editor.HitPoint(screenPx, View);
        if (point is null) Say("Haz clic sobre un punto.");
        return point;
    }

    /// <summary>Lo escrito como crecimiento: un valor para todos los saltos o uno por salto. Null si está vacío.</summary>
    protected IReadOnlyList<double>? Growth(int index)
    {
        if (Inputs.IsEmpty(index)) return null;
        return AutoGrade.Growth([.. Inputs.Values[index].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(text =>
            Units.TryParse(text, out var mm) ? mm : throw new ArgumentException($"«{text.Trim()}» no es una medida. Escribe, por ejemplo, 0,5 o 0,5; 0,5; 1; 1."))], Doc.Sizes.StepCount);
    }

    protected bool Grade(Func<ICommand> make, string done)
    {
        if (!Run(make)) return false;
        Tell(done);
        return true;
    }

    /// <summary>Dibuja en todas las tallas las líneas que cambiarían con ese comando.</summary>
    protected void Nest(DrawingContext dc, ViewTransform v, string key, Func<ICommand> make)
    {
        var now = (Doc, Doc.Version, key + "|" + Typed);
        if (shown is not { } s || !ReferenceEquals(s.Doc, now.Doc) || s.Version != now.Version || s.Key != now.Item3)
        {
            shown = now;
            nest = Build(make);
        }
        foreach (var line in nest.Lines) Preview.Polyline(dc, v, line, Preview.Pen);
        foreach (var mark in nest.Marks) Preview.Marker(dc, v, mark);
    }

    private (Vec2[][], Vec2[]) Build(Func<ICommand> make)
    {
        try
        {
            var command = make();
            var copy = Doc.CloneForPreview();
            command.Do(copy);
            var points = copy.Points.Where(p => !ReferenceEquals(p.Grade, Doc.FindPoint(p.Id)?.Grade)).Select(p => p.Id).ToHashSet();
            var sizes = Enumerable.Range(0, Doc.Sizes.Count).Where(k => k != Doc.Sizes.BaseIndex).Select(copy.ForSize).ToArray();
            var lines = copy.Lines.Where(l => l.PointIds.Any(points.Contains)).ToArray();
            var notches = copy.Pieces.SelectMany(p => p.Notches.Select((n, i) => (Piece: p.Id, Index: i, Notch: n)))
                .Where(x => Doc.FindPiece(x.Piece) is { } old && x.Index < old.Notches.Count && !Equals(old.Notches[x.Index].Grade, x.Notch.Grade)).ToArray();
            return ([.. sizes.SelectMany(d => lines.Select(l => d.LinePolyline(l).ToArray()))],
                [.. sizes.SelectMany(d => points.Select(id => d.FindPoint(id)!.Position)), .. sizes.SelectMany(d => notches.Select(n =>
                    Polyline.AtDistance(d.LinePolyline(d.FindLine(n.Notch.LineId)!), d.FindPiece(n.Piece)!.Notches[n.Index].AlongMm).Point))]);
        }
        catch (ArgumentException)
        {
            return ([], []);
        }
    }

    protected void Ring(DrawingContext dc, ViewTransform v, int? pointId)
    {
        if (pointId is int id && Doc.FindPoint(id) is { } p) Preview.Marker(dc, v, p.Position);
    }

    protected string Name(int pointId) => Doc.FindPoint(pointId)?.Name ?? "";

    protected int? HoverPoint => Editor.HitPoint(MouseScreen, View)?.Id;
}

/// <summary>Igualar largo («Match Line X / Y»): la línea crece en cada talla lo mismo que otra (o que la suma de varias).</summary>
internal sealed class MatchGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int Way = 0;

    private (int Line, int Point)? graded;
    private readonly List<int> targets = [];

    public override ToolInputs Inputs { get; } = new("Igualar largo", ("La punta se mueve", "0"))
    {
        Choices = [(Way, () => ["En horizontal", "En vertical"])],
        OptionTexts = ["Igualar con la suma de varias líneas (Intro para terminar)"],
    };

    public override bool HasPopup => false;

    public override bool UsesFinish => Inputs.Option;

    private bool Horizontal => Inputs.Choice(Way) == 0;

    public override string Hint => graded is null
        ? "Igualar largo: haz clic en la línea, cerca de la punta que tiene que crecer"
        : Inputs.Option ? "Igualar largo: haz clic en cada línea con la que se cose y pulsa Intro · Esc cancela" : "Igualar largo: haz clic en la línea con la que se cose · Esc cancela";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } line) return;
        if (graded is not { } g || Doc.FindLine(g.Line) is null)
        {
            var (a, b) = (Doc.FindPoint(line.StartPointId)!, Doc.FindPoint(line.EndPointId)!);
            graded = (line.Id, a.Position.DistanceTo(worldMm) <= b.Position.DistanceTo(worldMm) ? a.Id : b.Id);
            targets.Clear();
            return;
        }
        if (line.Id == g.Line)
        {
            Say("Haz clic en otra línea.");
            return;
        }
        if (!targets.Remove(line.Id)) targets.Add(line.Id);
        if (!Inputs.Option) Apply();
    }

    public override void Finish()
    {
        if (graded is null || targets.Count == 0) Say("Elige primero la línea que crece y con cuál se iguala.");
        else Apply();
    }

    private void Apply()
    {
        var (line, point) = graded!.Value;
        var with = targets.ToArray();
        if (Grade(() => AutoGrade.MatchLine(Doc, line, point, with, Horizontal), $"{Name(point)}: la línea crece lo mismo que la otra en todas las tallas.")) Cancel();
        else targets.Clear();
    }

    public override void Cancel()
    {
        graded = null;
        targets.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var t in targets) Glow(dc, v, t);
        if (graded is not { } g)
        {
            Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
            return;
        }
        Glow(dc, v, g.Line);
        Ring(dc, v, g.Point);
        var with = targets.ToList();
        if (Editor.HitLine(MouseScreen, v) is { } under && under.Id != g.Line && !with.Contains(under.Id)) with.Add(under.Id);
        if (with.Count > 0) Nest(dc, v, $"{g}|{string.Join(",", with)}", () => AutoGrade.MatchLine(Doc, g.Line, g.Point, with, Horizontal));
    }
}

/// <summary>Mantener ángulo («Keep Angle Apex / Edge X / Edge Y / Edge Ext»).</summary>
internal sealed class KeepAngleTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int How = 0, Length = 1;

    private int? point;
    private int? apex;

    public override ToolInputs Inputs { get; } = new("Mantener ángulo", ("Qué ángulo", "0"), (GrowthLabel, ""))
    {
        TextFields = [Length],
        Choices = [(How, () => ["El del propio punto", "El de la esquina de al lado, moviéndolo en horizontal", "El de la esquina de al lado, moviéndolo en vertical", "El de la esquina de al lado, a lo largo de la línea"])],
        ShowIf = [(Length, x => x.Choice(How) == 3)],
    };

    public override bool HasPopup => false;

    private int Mode => Inputs.Choice(How);

    public override string Hint => point is null ? "Mantener ángulo: haz clic en el punto que se gradúa"
        : apex is null ? "Mantener ángulo: haz clic en la esquina cuyo ángulo se mantiene · Esc cancela"
        : "Mantener ángulo: haz clic en el punto del otro lado de esa esquina · Esc cancela";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PointUnder(screenPx) is not { } hit) return;
        if (Mode == 0) Grade(() => AutoGrade.KeepAngle(Doc, hit.Id), $"{hit.Name}: su ángulo es el mismo en todas las tallas.");
        else if (point is not int p || Doc.FindPoint(p) is null) (point, apex) = (hit.Id, null);
        else if (apex is not int corner) apex = hit.Id == p ? null : hit.Id;
        else if (Grade(() => Make(p, corner, hit.Id), $"{Name(p)}: el ángulo de {Name(corner)} es el mismo en todas las tallas.")) Cancel();
    }

    private ICommand Make(int p, int corner, int other) => AutoGrade.KeepAngleEdge(Doc, p, corner, other, (GradeWay)(Mode - 1), Mode == 3 ? Growth(Length) : null);

    public override void Cancel() => (point, apex) = (null, null);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Ring(dc, v, point);
        Ring(dc, v, apex);
        if (HoverPoint is not int hover) return;
        Ring(dc, v, hover);
        if (Mode == 0) Nest(dc, v, $"{hover}", () => AutoGrade.KeepAngle(Doc, hover));
        else if (point is int p && apex is int corner) Nest(dc, v, $"{p}|{corner}|{hover}", () => Make(p, corner, hover));
    }
}

/// <summary>Paralela en todas las tallas («Parallel X / Y / Ext»).</summary>
internal sealed class ParallelGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int How = 0, Length = 1;

    private int? point;

    public override ToolInputs Inputs { get; } = new("Paralela en tallas", ("El punto se mueve", "0"), (GrowthLabel, ""))
    {
        TextFields = [Length],
        Choices = [(How, () => ["En horizontal", "En vertical", "A lo largo de la línea"])],
        ShowIf = [(Length, x => x.Choice(How) == 2)],
    };

    public override bool HasPopup => false;

    public override string Hint => point is null ? "Paralela en tallas: haz clic en el punto que se gradúa" : "Paralela en tallas: haz clic en el otro extremo de la línea · Esc cancela";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PointUnder(screenPx) is not { } hit) return;
        if (point is not int p || Doc.FindPoint(p) is null) point = hit.Id;
        else if (Grade(() => Make(p, hit.Id), $"{Name(p)}: la línea queda paralela en todas las tallas.")) Cancel();
    }

    private ICommand Make(int p, int other) => AutoGrade.Parallel(Doc, p, other, (GradeWay)Inputs.Choice(How), Inputs.Choice(How) == 2 ? Growth(Length) : null);

    public override void Cancel() => point = null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Ring(dc, v, point);
        if (HoverPoint is not int hover) return;
        Ring(dc, v, hover);
        if (point is int p && p != hover) Nest(dc, v, $"{p}|{hover}", () => Make(p, hover));
    }
}

/// <summary>Distancia fija («Specify Distance»): un piquete o un punto de la línea, a la misma distancia de una de sus puntas en todas las tallas.</summary>
internal sealed class AlongGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int Length = 0;

    private (int Piece, int Index)? notch;
    private (int Line, int Point)? point;

    public override ToolInputs Inputs { get; } = new("Distancia fija", (GrowthLabel, "")) { TextFields = [Length] };

    public override bool HasPopup => false;

    public override string Hint => notch is null && point is null
        ? "Distancia fija: haz clic en un piquete, o en un punto de en medio de una línea"
        : "Distancia fija: haz clic en la punta de la línea desde la que se mide · Esc cancela";

    private LineEntity? TheLine => notch is { } n && Doc.FindPiece(n.Piece) is { } piece && n.Index < piece.Notches.Count ? Doc.FindLine(piece.Notches[n.Index].LineId)
        : point is { } p ? Doc.FindLine(p.Line) : null;

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (TheLine is not { } line)
        {
            Cancel();
            if (NotchHelp.Hit(Editor, View, screenPx) is { } hit) notch = (hit.Piece.Id, hit.Index);
            else if (Editor.HitPoint(screenPx, View) is { } p && Doc.Lines.FirstOrDefault(l => l.PointIds.Skip(1).SkipLast(1).Contains(p.Id)) is { } its) point = (its.Id, p.Id);
            else Say("Haz clic en un piquete, o en un punto de en medio de una línea.");
            return;
        }
        if (End(line, screenPx, worldMm) is not int end)
        {
            Say("Haz clic en una de las dos puntas de la línea.");
            return;
        }
        if (Grade(() => Make(line, end), "Queda a la misma distancia de esa punta en todas las tallas.")) Cancel();
    }

    /// <summary>La punta de la línea que se ha pulsado: el punto o, cerca de la línea, la que quede más a mano.</summary>
    private int? End(LineEntity line, Vec2 screenPx, Vec2 worldMm)
    {
        if (Editor.HitPoint(screenPx, View) is { } p && (p.Id == line.StartPointId || p.Id == line.EndPointId)) return p.Id;
        if (Editor.HitLine(screenPx, View)?.Id != line.Id) return null;
        var (a, b) = (Doc.FindPoint(line.StartPointId)!, Doc.FindPoint(line.EndPointId)!);
        return a.Position.DistanceTo(worldMm) <= b.Position.DistanceTo(worldMm) ? a.Id : b.Id;
    }

    private ICommand Make(LineEntity line, int end) => notch is { } n
        ? AutoGrade.NotchAlong(Doc, n.Piece, n.Index, end == line.EndPointId, Growth(Length))
        : AutoGrade.AlongLine(Doc, point!.Value.Point, line.Id, end, Growth(Length));

    public override void Cancel() => (notch, point) = (null, null);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (TheLine is not { } line) return;
        Glow(dc, v, line.Id);
        Ring(dc, v, point?.Point);
        if (notch is { } n) Preview.Marker(dc, v, Polyline.AtDistance(Doc.LinePolyline(line), Doc.FindPiece(n.Piece)!.Notches[n.Index].AlongMm).Point);
        if (End(line, MouseScreen, Mouse) is not int end) return;
        Ring(dc, v, end);
        Nest(dc, v, $"{notch}|{point}|{end}", () => Make(line, end));
    }
}

/// <summary>Hasta el contorno («Intersection X / Y / Parallel / Offset»): la punta de una línea de dentro llega al borde en todas las tallas.</summary>
internal sealed class ContourGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int How = 0, Away = 1;
    private const int Horizontal = 0, Vertical = 1, Parallel = 2;

    public override ToolInputs Inputs { get; } = new("Hasta el contorno", ("La punta se mueve", "0"), ("Se separa por talla (cm; uno, o uno por salto con «;»)", ""))
    {
        TextFields = [Away],
        Choices = [(How, () => ["En horizontal", "En vertical", "Paralela, siguiendo a su otra punta", "Paralela, separándose lo escrito"])],
        OptionTexts = ["Separándose: las dos puntas a la vez"],
        ShowIf = [(Away, x => x.Choice(How) == 3)],
        ShowOptionIf = [(0, x => x.Choice(How) == 3)],
    };

    public override bool HasPopup => false;

    public override string Hint => "Hasta el contorno: haz clic en la punta de la línea de dentro que tiene que llegar al borde";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PointUnder(screenPx) is { } hit) Grade(() => Make(hit.Id), $"{hit.Name}: llega al contorno en todas las tallas.");
    }

    private ICommand Make(int point)
    {
        var mode = Inputs.Choice(How);
        if (mode is Horizontal or Vertical) return AutoGrade.ToContour(Doc, point, mode == Horizontal);
        var line = Doc.Lines.FirstOrDefault(l => (l.StartPointId == point || l.EndPointId == point) && Doc.Pieces.Any(p => p.UsesInternal(l.Id)))
            ?? throw new ArgumentException("Elige la punta de una línea de dentro de una pieza.");
        var other = line.StartPointId == point ? line.EndPointId : line.StartPointId;
        if (mode == Parallel) return AutoGrade.ToContourParallel(Doc, point, other);
        var growth = Growth(Away) ?? throw new ArgumentException("Escribe cuánto se separa la línea en cada talla.");
        return Inputs.Option ? AutoGrade.ToContourOffset(Doc, line.Id, growth, point, other) : AutoGrade.ToContourOffset(Doc, line.Id, growth, point);
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (HoverPoint is not int hover) return;
        Ring(dc, v, hover);
        Nest(dc, v, $"{hover}", () => Make(hover));
    }
}

/// <summary>Por desplazamiento («Create / Edit Offset»): cuánto salen en cada talla los dos bordes que se juntan en la esquina.</summary>
internal sealed class OffsetGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int First = 0, Second = 1;

    private (int Piece, int Point)? corner;

    public override ToolInputs Inputs { get; } = new("Por desplazamiento", ("Borde 1: sale por talla (cm; uno, o uno por salto con «;»)", ""), ("Borde 2: sale por talla (cm)", ""))
    {
        TextFields = [First, Second],
        ButtonText = "Aplicar",
    };

    public override bool HasPopup => false;

    public override string Hint => corner is null ? "Por desplazamiento: haz clic en una esquina de la pieza"
        : "Por desplazamiento: escribe cuánto salen el borde 1 y el 2 (negativo, hacia dentro) y pulsa «Aplicar» · otro clic cambia de esquina";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PointUnder(screenPx) is not { } hit) return;
        if (Doc.PiecesInUse.FirstOrDefault(p => p.Edges.Any(e => Doc.FindLine(e.LineId)!.Uses(hit.Id))) is not { } piece) Say("Elige un punto del contorno de una pieza.");
        else
        {
            corner = (piece.Id, hit.Id);
            Editor.SelectPiece(piece.Id);
        }
    }

    public override void Submit()
    {
        if (corner is not { } c || Doc.FindPoint(c.Point) is null) Say("Primero haz clic en la esquina.");
        else if (Inputs.IsEmpty(First) && Inputs.IsEmpty(Second)) Say("Escribe cuánto sale cada borde en cada talla.");
        else Grade(() => Make(c.Piece, c.Point), $"{Name(c.Point)}: escalado por el desplazamiento de sus bordes.");
    }

    private ICommand Make(int piece, int point)
    {
        var none = new double[Doc.Sizes.StepCount];
        return AutoGrade.Offset(Doc, piece, point, Growth(First) ?? none, Growth(Second) ?? none);
    }

    public override void Cancel() => corner = null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (corner is not { } c || Doc.FindPoint(c.Point) is not { } p || Doc.FindPiece(c.Piece) is null)
        {
            Ring(dc, v, HoverPoint);
            return;
        }
        Ring(dc, v, p.Id);
        try
        {
            // Qué borde es el 1 y cuál el 2.
            var (incoming, outgoing) = AutoGrade.EdgesAt(Doc, c.Piece, c.Point);
            var away = 45 / v.PixelsPerMm;
            Preview.LabelAt(dc, v, p.Position - incoming * away, "Borde 1");
            Preview.LabelAt(dc, v, p.Position + outgoing * away, "Borde 2");
        }
        catch (ArgumentException)
        {
            return;
        }
        if (!Inputs.IsEmpty(First) || !Inputs.IsEmpty(Second)) Nest(dc, v, $"{c}", () => Make(c.Piece, c.Point));
    }
}

/// <summary>Copiar escalado (0.36: «Copy Grade Rule», «Copy X / Y Rule»): entero, solo X o solo Y, a los puntos que se quiera; o de pieza a pieza.</summary>
internal sealed class CopyGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int What = 0;
    private const int Piece = 3;

    private int? source;

    public override ToolInputs Inputs { get; } = new("Copiar escalado", ("Qué se copia", "0"))
    {
        Choices = [(What, () => ["La regla entera", "Solo lo horizontal (X)", "Solo lo vertical (Y)", "Todas las de una pieza a otra"])],
        OptionTexts = ["Invertir X (simetría izquierda-derecha)", "Invertir Y (simetría arriba-abajo)"],
    };

    public override bool HasPopup => false;

    private bool Whole => Inputs.Choice(What) == Piece;

    public override string Hint => (Whole, source) switch
    {
        (false, null) => "Copiar escalado: haz clic en el punto que ya tiene la regla",
        (false, _) => "Copiar escalado: haz clic en cada punto que debe recibirla (Esc para elegir otro origen)",
        (true, null) => "Copiar escalado: haz clic en una esquina de la pieza que ya está escalada",
        _ => "Copiar escalado: haz clic en la esquina que le corresponde en la otra pieza · Esc cancela",
    };

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PointUnder(screenPx) is not { } hit) return;
        if (source is not int from || Doc.FindPoint(from) is null)
        {
            if (!Whole && hit.Grade is null)
            {
                Say("Ese punto no tiene regla de escalado. Elige uno que la tenga.");
                return;
            }
            source = hit.Id;
            Editor.SelectPoint(hit.Id);
            return;
        }
        if (!Whole) Grade(() => Make(from, hit.Id), $"Regla copiada a {hit.Name}.");
        else if (Grade(() => Make(from, hit.Id), "Reglas copiadas a la otra pieza.")) Cancel();
    }

    private ICommand Make(int from, int to)
    {
        var (x, y) = (Inputs.Options[0], Inputs.Options[1]);
        if (!Whole) return GradeEdits.Copy(Doc, from, [to], (GradePart)Inputs.Choice(What), x, y);
        int Owner(int point) => Doc.PiecesInUse.FirstOrDefault(p => p.Edges.Any(e => Doc.FindLine(e.LineId)!.Uses(point)))?.Id ?? throw new ArgumentException("Elige una esquina de una pieza.");
        return GradeEdits.CopyPiece(Doc, Owner(from), from, Owner(to), to, x, y);
    }

    public override void Cancel() => source = null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Ring(dc, v, source);
        if (HoverPoint is not int hover) return;
        Ring(dc, v, hover);
        if (source is int from && from != hover) Nest(dc, v, $"{from}|{hover}", () => Make(from, hover));
    }
}

/// <summary>Girar regla («Flip X / Y Rule» y «Rotate 90»).</summary>
internal sealed class TurnGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Girar regla", ("Qué se hace", "0"))
    {
        Choices = [(0, () => ["Cambiar el signo de X (izquierda ↔ derecha)", "Cambiar el signo de Y (arriba ↔ abajo)", "Girar 90° en el sentido del reloj"])],
    };

    public override bool HasPopup => false;

    public override string Hint => "Girar regla: haz clic en cada punto escalado que quieras cambiar";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PointUnder(screenPx) is { } hit) Grade(() => Make(hit.Id), $"{hit.Name}: regla cambiada.");
    }

    private ICommand Make(int point) => Inputs.Choice(0) switch
    {
        0 => GradeEdits.Flip(Doc, [point], true, false),
        1 => GradeEdits.Flip(Doc, [point], false, true),
        _ => GradeEdits.Rotate90(Doc, [point]),
    };

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (HoverPoint is not int hover) return;
        Ring(dc, v, hover);
        Nest(dc, v, $"{hover}", () => Make(hover));
    }
}

/// <summary>Punto escalado («Add Grade Point»): da regla a un punto de la línea, o lo crea, sin cambiar la forma en ninguna talla.</summary>
internal sealed class AddGradePointTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int Ini = 0, Fin = 1;

    public override ToolInputs Inputs { get; } = new("Punto escalado", ("Ini: desde el principio (cm, vacío = con el ratón)", ""), ("Fin: desde el final (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Ini, "sitio del punto"), (DataField.Fin, "")],
    };

    public override string Hint => "Punto escalado: haz clic en un punto de en medio de la línea, o en cualquier sitio de ella para crear uno";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PlaceUnder(screenPx, worldMm, Ini, Fin) is not { } place) return;
        if (Grade(() => Make(place), "Punto escalado: la forma no cambia en ninguna talla.")) Inputs.Values[Ini] = Inputs.Values[Fin] = "";
    }

    private ICommand Make(LinePlace place)
    {
        if (place.PointId is int point) return GradeEdits.AddGradePoint(Doc, place.LineId, point);
        if (!Doc.FindLine(place.LineId)!.PointIds.Any(id => Doc.FindPoint(id)!.Grade is not null)) throw new ArgumentException("Esa línea no tiene ningún punto escalado: no hay nada que repartir.");
        return new SequenceCommand("Punto escalado",
            d => LineEdits.InsertPoint(d, place.LineId, place.Along),
            d => GradeEdits.AddGradePoint(d, place.LineId, d.FindLine(place.LineId)!.PointIds.MinBy(id => d.FindPoint(id)!.Position.DistanceTo(place.At))));
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        MarkPlace(dc, v, Ini, Fin);
    }
}

/// <summary>Guardar reglas («Export Rules»): las de un punto o las de una pieza entera pasan a la biblioteca, con número.</summary>
internal sealed class SaveRulesTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private static readonly ToolInputs None = new("Guardar reglas");

    public override ToolInputs Inputs => None;

    protected override bool HasInputs => false;

    public override string Hint => "Guardar reglas: haz clic en un punto escalado, o dentro de una pieza para guardar todas las suyas";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        int[] points;
        if (Editor.HitPoint(screenPx, View) is { } hit) points = [hit.Id];
        else if (Doc.PieceAt(worldMm) is { } piece)
            points = [.. piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(id => Doc.FindLine(id)?.PointIds ?? []).Distinct()];
        else
        {
            Say("Haz clic en un punto o dentro de una pieza.");
            return;
        }
        var before = Doc.GradeRules.Count;
        if (!Run(() => GradeEdits.SaveRules(Doc, points))) return;
        var made = Doc.GradeRules.Count - before;
        Tell(made == 0 ? "Puntos enlazados a las reglas que ya estaban." : $"{made} regla{(made == 1 ? "" : "s")} nueva{(made == 1 ? "" : "s")} en la biblioteca («Reglas…»).");
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v) => Ring(dc, v, HoverPoint);
}

/// <summary>Qué tallas se ven superpuestas («Show Breaks», «Show Selected Sizes», «Stack On/Off»), y en qué punto se apilan.</summary>
internal sealed class SizesViewTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : GradeTool(editor, view, report, note)
{
    private const int What = 0, From = 1, To = 2;

    private ToolInputs? inputs;

    /// <summary>Punto en el que se apila cada pieza.</summary>
    private readonly Dictionary<int, int> stacks = [];

    public override ToolInputs Inputs => inputs ??= new("Qué tallas se ven", ("Tallas", "0"), ("De la talla", "0"), ("A la talla", "0"))
    {
        Choices = [(What, () => ["Todas", "Solo donde cambia el salto", "De una talla a otra", "Una sola (con la base)"]), (From, () => Doc.Sizes.Names), (To, () => Doc.Sizes.Names)],
        ShowIf = [(From, x => x.Choice(What) >= 2), (To, x => x.Choice(What) == 2)],
    };

    public override bool HasPopup => false;

    public override string Hint => "Qué tallas se ven: elígelas a la derecha · haz clic en un punto para apilar ahí las tallas de su pieza (otra vez, para soltarlas)";

    /// <summary>Lo elegido: lo usa el lienzo, también con otras herramientas.</summary>
    public SizeView Chosen => Inputs.Choice(What) switch
    {
        1 => SizeView.Breaks,
        2 => SizeView.Range(Inputs.Choice(From), Inputs.Choice(To)),
        3 => SizeView.Range(Inputs.Choice(From), Inputs.Choice(From)),
        _ => SizeView.All,
    };

    /// <summary>Punto en el que se apilan las tallas de la pieza, o null.</summary>
    public int? StackOf(int pieceId) => stacks.TryGetValue(pieceId, out var point) && Doc.FindPoint(point) is not null ? point : null;

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PointUnder(screenPx) is not { } hit) return;
        if (Doc.PiecesInUse.FirstOrDefault(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId)).Any(id => Doc.FindLine(id)?.Uses(hit.Id) == true)) is not { } piece)
        {
            Say("Ese punto no es de ninguna pieza.");
            return;
        }
        if (stacks.TryGetValue(piece.Id, out var now) && now == hit.Id)
        {
            stacks.Remove(piece.Id);
            Tell($"{piece.Name}: las tallas, en su sitio.");
            return;
        }
        stacks[piece.Id] = hit.Id;
        Tell($"{piece.Name}: tallas apiladas en {hit.Name}.");
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var piece in Doc.PiecesInUse) Ring(dc, v, StackOf(piece.Id));
        Ring(dc, v, HoverPoint);
    }
}

/// <summary>Medir por tallas («Measure Line»): tabla con el largo de unas líneas en cada talla y, si se quiere, la diferencia con otras.</summary>
internal sealed class MeasureSizesTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action<IReadOnlyList<PieceMeasures.LineRow>> show) : GradeTool(editor, view, report, note)
{
    private readonly List<int> first = [];
    private readonly List<int> second = [];
    private bool comparing;

    public override ToolInputs Inputs { get; } = new("Medir por tallas") { OptionTexts = ["Comparar con otras líneas"] };

    public override bool HasPopup => false;

    public override bool UsesFinish => true;

    public override string Hint => comparing ? "Medir por tallas: haz clic en las líneas con las que se comparan y pulsa Intro · Esc cancela"
        : "Medir por tallas: haz clic en las líneas que quieres medir y pulsa Intro";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } line) return;
        var group = comparing ? second : first;
        if (!group.Remove(line.Id)) group.Add(line.Id);
    }

    public override void Finish()
    {
        first.RemoveAll(id => Doc.FindLine(id) is null);
        second.RemoveAll(id => Doc.FindLine(id) is null);
        if ((comparing ? second : first).Count == 0)
        {
            Say("Haz clic en las líneas.");
            return;
        }
        if (Inputs.Option && !comparing)
        {
            comparing = true;
            return;
        }
        show(PieceMeasures.LinesBySize(Doc, first, second));
        Cancel();
    }

    public override void Cancel()
    {
        first.Clear();
        second.Clear();
        comparing = false;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        void Label(List<int> group, string letter)
        {
            for (var i = 0; i < group.Count; i++)
            {
                if (Find(group[i]) is not { } line) continue;
                Glow(dc, v, line.Id);
                var poly = Doc.LinePolyline(line);
                Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, $"{letter}{i + 1}");
            }
        }
        Label(first, "A");
        Label(second, "B");
    }
}
