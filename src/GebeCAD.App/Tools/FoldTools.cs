using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Base de las herramientas de plegar para ver (0.38: «Asymm Fold»): la pieza se ve doblada como si fuera papel, para comprobarla, y se
/// despliega cuando se quiera. Sus líneas no cambian.
/// </summary>
internal abstract class FoldTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note)
    : PieceStepTool(editor, view, report, note, () => PieceEntity.DefaultSeamMm)
{
    public override ToolInputs Inputs { get; } = new("Plegar");

    protected override bool HasInputs => false;

    /// <summary>Pieza de la que es ese punto, línea o sitio. Si ya está plegada, lo dice y no vale.</summary>
    protected bool Take(PieceEntity? piece)
    {
        if (piece is null)
        {
            Say("Haz clic en una pieza.");
            return false;
        }
        if (Doc.FoldOf(piece.Id) is not null)
        {
            Say("Esa pieza ya está plegada: despliégala antes («Desplegar»).");
            return false;
        }
        if (PieceId is int id && id != piece.Id)
        {
            Say("Tiene que ser de la misma pieza.");
            return false;
        }
        PieceId = piece.Id;
        return true;
    }

    /// <summary>Pieza y sitio bajo el ratón: uno de sus puntos, si lo hay.</summary>
    protected (PieceEntity? Piece, FoldPoint At) PlaceIn(Vec2 screenPx, Vec2 worldMm)
    {
        if (Editor.HitPoint(screenPx, View) is { } p
            && Doc.PiecesOnTable.Where(x => PieceId is null || x.Id == PieceId).FirstOrDefault(x => x.Edges.Select(e => e.LineId).Concat(x.Internals.Select(i => i.LineId)).Any(l => Doc.FindLine(l)!.Uses(p.Id))) is { } owner)
            return (owner, new FoldPoint(p.Position, p.Id));
        // Los piquetes no son puntos: el imán va a su línea.
        var at = Editor.SnapOnLine(screenPx, worldMm, View).Position;
        return (Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece ?? Doc.PieceAt(worldMm), new FoldPoint(at));
    }

    /// <summary>Línea del borde o de dentro bajo el ratón, con su pieza.</summary>
    protected (PieceEntity Piece, LineEntity Line)? LineOfPiece(Vec2 screenPx, Vec2 worldMm) => InnerUnder(screenPx) ?? Editor.HitPieceEdge(screenPx, worldMm, View);

    /// <summary>Cómo quedaría plegada, encima del dibujo.</summary>
    protected void Show(DrawingContext dc, ViewTransform v, Func<FoldCommand> make)
    {
        try
        {
            FoldDrawing.Draw(dc, v, make().View);
        }
        catch (ArgumentException)
        {
        }
    }

    protected void Fold(Func<FoldCommand> make)
    {
        if (Do(make)) Tell("Plegada. Se corta y se imprime entera; para extenderla, «Desplegar».");
    }
}

/// <summary>«Line Fold»: clic en una línea de dentro (o en el hilo) y clic en el lado que se pliega.</summary>
internal sealed class FoldLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : FoldTool(editor, view, report, note)
{
    private int? lineId;
    private bool grain;

    public override string Hint => lineId is null && !grain
        ? "Plegar por una línea: haz clic en una línea de dentro de la pieza, o en su línea de hilo"
        : "Plegar por una línea: haz clic en el lado que se pliega sobre el otro";

    private PieceEntity? GrainUnder(Vec2 screenPx, Vec2 worldMm) =>
        Doc.PiecesOnTable.FirstOrDefault(p => Polyline.Closest([View.WorldToScreen(p.GrainStart), View.WorldToScreen(p.GrainEnd)], screenPx).Distance <= 6) is { } near && Doc.PieceAt(worldMm)?.Id == near.Id ? near : null;

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (lineId is not null || grain) Fold(() => Make(worldMm));
        else if (InnerUnder(screenPx) is { } hit)
        {
            if (Take(hit.Piece)) lineId = hit.Line.Id;
        }
        else if (GrainUnder(screenPx, worldMm) is { } piece) grain = Take(piece);
        else Say("Haz clic en una línea de dentro de la pieza o en su línea de hilo.");
    }

    private FoldCommand Make(Vec2 side) => grain ? Folding.ByGrain(Doc, PieceId!.Value, side) : Folding.ByLine(Doc, PieceId!.Value, lineId!.Value, side);

    public override void Cancel()
    {
        base.Cancel();
        (lineId, grain) = (null, false);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (PieceId is not null && (lineId is not null || grain)) Show(dc, v, () => Make(Mouse));
        else if (InnerUnder(MouseScreen) is { } hit) Glow(dc, v, hit.Line.Id);
        else if (GrainUnder(MouseScreen, Mouse) is { } piece) Preview.Polyline(dc, v, [piece.GrainStart, piece.GrainEnd], Preview.Highlight);
    }
}

/// <summary>«Line to Line Fold»: la primera línea va encima de la segunda; clic en el lado que se pliega.</summary>
internal sealed class FoldLinesTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : FoldTool(editor, view, report, note)
{
    private int? first, second;

    public override string Hint => first is null ? "Plegar línea con línea: haz clic en una línea de la pieza"
        : second is null ? "Plegar línea con línea: haz clic en la línea con la que tiene que casar"
        : "Plegar línea con línea: haz clic en el lado que se pliega sobre el otro";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (second is not null)
        {
            Fold(() => Make(worldMm));
            return;
        }
        if (LineOfPiece(screenPx, worldMm) is not { } hit) Say("Haz clic en una línea de la pieza.");
        else if (!Take(hit.Piece)) return;
        else if (first is null) first = hit.Line.Id;
        else if (Try(() => Folding.LineToLine(Doc, hit.Piece.Id, first.Value, hit.Line.Id, worldMm))) second = hit.Line.Id;
    }

    private FoldCommand Make(Vec2 side) => Folding.LineToLine(Doc, PieceId!.Value, first!.Value, second!.Value, side);

    public override void Cancel()
    {
        base.Cancel();
        (first, second) = (null, null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, first);
        Glow(dc, v, second);
        if (PieceId is not null && second is not null) Show(dc, v, () => Make(Mouse));
        else if (LineOfPiece(MouseScreen, Mouse) is { } hit) Glow(dc, v, hit.Line.Id);
    }
}

/// <summary>«Match Points»: el primer punto se queda quieto y el segundo va encima de él.</summary>
internal sealed class FoldPointsTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : FoldTool(editor, view, report, note)
{
    private FoldPoint? stay;

    public override string Hint => stay is null ? "Plegar punto con punto: haz clic en el punto que se queda quieto" : "Plegar punto con punto: haz clic en el punto que va encima de él";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        var (piece, at) = PlaceIn(screenPx, worldMm);
        if (!Take(piece)) return;
        if (stay is not { } first) stay = at;
        else Fold(() => Folding.MatchPoints(Doc, PieceId!.Value, first, at));
    }

    public override void Cancel()
    {
        base.Cancel();
        stay = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        var at = PlaceIn(MouseScreen, Mouse).At;
        Preview.Marker(dc, v, at.At);
        if (stay is not { } first || PieceId is not int id) return;
        Preview.Marker(dc, v, first.At);
        Show(dc, v, () => Folding.MatchPoints(Doc, id, first, at));
    }
}

/// <summary>«Perim Pt Fold»: por la recta entre dos puntos del borde; clic en el lado que se pliega.</summary>
internal sealed class FoldEdgeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : FoldTool(editor, view, report, note)
{
    private FoldPoint? first, second;

    public override string Hint => first is null ? "Plegar por dos puntos: haz clic en el borde de la pieza, donde empieza el doblez"
        : second is null ? "Plegar por dos puntos: haz clic en el borde, donde termina el doblez"
        : "Plegar por dos puntos: haz clic en el lado que se pliega sobre el otro";

    /// <summary>Sitio del borde bajo el ratón: un punto suyo o el más cercano de la línea.</summary>
    private (PieceEntity Piece, FoldPoint At)? EdgePlace(Vec2 screenPx, Vec2 worldMm)
    {
        if (Editor.HitPieceEdge(screenPx, worldMm, View) is not { } hit) return null;
        return Editor.HitPoint(screenPx, View) is { } p && hit.Line.Uses(p.Id) ? (hit.Piece, new FoldPoint(p.Position, p.Id))
            : (hit.Piece, new FoldPoint(Polyline.Closest(Doc.LinePolyline(hit.Line), worldMm).Point));
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (second is not null)
        {
            Fold(() => Make(worldMm));
            return;
        }
        if (EdgePlace(screenPx, worldMm) is not { } place) Say("Haz clic en el borde de la pieza.");
        else if (!Take(place.Piece)) return;
        else if (first is not { } from) first = place.At;
        else if (Try(() => Folding.ByEdge(Doc, place.Piece.Id, from, place.At, worldMm))) second = place.At;
    }

    private FoldCommand Make(Vec2 side) => Folding.ByEdge(Doc, PieceId!.Value, first!.Value, second!.Value, side);

    public override void Cancel()
    {
        base.Cancel();
        (first, second) = (null, null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is { } a) Preview.Marker(dc, v, a.At);
        if (PieceId is not null && second is not null)
        {
            Show(dc, v, () => Make(Mouse));
            return;
        }
        if (EdgePlace(MouseScreen, Mouse) is not { } place) return;
        Preview.Marker(dc, v, place.At.At);
        if (first is { } from) Preview.Polyline(dc, v, [from.At, place.At.At], Preview.Pen);
    }
}

/// <summary>«Dart Fold»: clic en una pinza y la pieza se ve con ella cosida.</summary>
internal sealed class FoldDartViewTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : FoldTool(editor, view, report, note)
{
    public override string Hint => "Plegar una pinza: haz clic en una pinza y la pieza se ve como con ella cosida (se abre por el otro lado)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (DartPick.Hit(Editor, screenPx, View) is not { } hit) Say("Haz clic en una pata de la pinza.");
        else if (Take(Doc.FindPiece(hit.PieceId))) Fold(() => Folding.Dart(Doc, hit.PieceId, hit.Index));
        PieceId = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (DartPick.Hit(Editor, MouseScreen, v) is { } hit) Show(dc, v, () => Folding.Dart(Doc, hit.PieceId, hit.Index));
    }
}

/// <summary>«Pleat Fold»: dos puntos por pliegue, uno o dos pliegues.</summary>
internal sealed class FoldPleatTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : FoldTool(editor, view, report, note)
{
    private const int HowMany = 0;

    private readonly List<FoldPoint> points = [];

    public override ToolInputs Inputs { get; } = new("Plegar un pliegue", ("Cuántos pliegues", "0"))
    {
        Choices = [(HowMany, () => ["Uno", "Dos"])],
    };

    protected override bool HasInputs => true;

    public override bool HasPopup => false;

    private int Needed => Inputs.Choice(HowMany) == 0 ? 2 : 4;

    public override string Hint => (points.Count % 2 == 0
        ? "Plegar un pliegue: haz clic donde empieza el pliegue (el lado que se queda encima)"
        : "Plegar un pliegue: haz clic en el punto que va encima del anterior") + (Needed == 4 ? $" · pliegue {points.Count / 2 + 1} de 2" : "");

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        var (piece, at) = PlaceIn(screenPx, worldMm);
        if (!Take(piece)) return;
        FoldPoint[] all = [.. points, at];
        if (all.Length >= Needed) Fold(() => Folding.Pleats(Doc, PieceId!.Value, [.. all.Take(Needed)]));
        else if (all.Length % 2 == 1 || Try(() => Folding.Pleats(Doc, piece!.Id, all))) points.Add(at);
    }

    public override void Cancel()
    {
        base.Cancel();
        points.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        var at = PlaceIn(MouseScreen, Mouse).At;
        foreach (var p in points.Append(at)) Preview.Marker(dc, v, p.At);
        if (PieceId is not int id || points.Count == 0) return;
        FoldPoint[] all = points.Count % 2 == 1 ? [.. points, at] : [.. points];
        Show(dc, v, () => Folding.Pleats(Doc, id, all));
    }
}

/// <summary>«Unfold» y «Unfold Keep»: clic en la pieza plegada y se extiende; con la segunda, la línea del doblez se queda dibujada.</summary>
internal sealed class UnfoldViewTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, bool keep) : FoldTool(editor, view, report, note)
{
    public override string Hint => keep
        ? "Desplegar con línea: haz clic en la pieza plegada; la línea del doblez se queda dentro de la pieza"
        : "Desplegar: haz clic en la pieza plegada y se extiende";

    private PieceEntity? Under(Vec2 worldMm) =>
        Doc.PiecesOnTable.LastOrDefault(p => Editor.Folded(p)?.Contains(worldMm) == true) ?? (Doc.PieceAt(worldMm) is { } flat && Doc.FoldOf(flat.Id) is not null ? flat : null);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(worldMm) is not { } piece)
        {
            Say(Doc.PiecesOnTable.Any(p => Doc.FoldOf(p.Id) is not null) ? "Haz clic en una pieza plegada." : "No hay ninguna pieza plegada.");
            return;
        }
        PieceId = piece.Id;
        Do(() => Folding.Unfold(Doc, piece.Id, keep));
        PieceId = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Under(Mouse) is { } piece && Editor.Folded(piece) is { } seen)
            foreach (var line in seen.Lines.Where(l => l.Part == FoldedPart.Contour)) Preview.Polyline(dc, v, line.Points, Preview.Highlight);
    }
}
