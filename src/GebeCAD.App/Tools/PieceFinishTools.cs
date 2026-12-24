using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Base de Taladro y Anotación: clic dentro de una pieza = nueva marca; clic en una que ya está = la coges
/// y el siguiente clic la deja donde quieras; Mayús+clic en una = la quitas.
/// </summary>
internal abstract class PieceMarkTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    protected readonly Editor Editor = editor;
    private (int PieceId, int Index)? picked;
    private Vec2 cursor;

    public abstract ToolInputs Inputs { get; }

    protected abstract string Noun { get; }

    /// <summary>Marca más cercana bajo el cursor: pieza e índice, o null.</summary>
    protected abstract (int PieceId, int Index)? HitMark(Vec2 screenPx, Vec2 worldMm, ViewTransform v);

    protected abstract ICommand Add(PieceEntity piece, Vec2 at);

    protected abstract ICommand Move(int pieceId, int index, Vec2 to);

    protected abstract ICommand Remove(int pieceId, int index);

    /// <summary>Dónde está ahora esa marca.</summary>
    protected abstract Vec2? AtOf(int pieceId, int index);

    /// <summary>Se acaba de coger una marca: la herramienta puede enseñar sus datos.</summary>
    protected virtual void Taken(int pieceId, int index)
    {
    }

    protected abstract void DrawGhost(DrawingContext dc, ViewTransform v, PieceEntity piece, int index, Vec2 at);

    public virtual string Hint => picked is null
        ? $"{Noun}: haz clic dentro de una pieza para ponerlo · clic en uno para moverlo · Mayús+clic lo quita"
        : $"{Noun}: haz clic donde va (Esc cancela)";

    public bool IsMoving => picked is not null;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var v = view();
        if (picked is { } p)
        {
            picked = null;
            // Un segundo clic en la misma marca no la mueve.
            var to = HitMark(screenPx, worldMm, v) == p && AtOf(p.PieceId, p.Index) is { } own ? own : worldMm;
            if (EditRun.Run(Editor, () => Move(p.PieceId, p.Index, to), report, _ => { })) Editor.SelectPiece(p.PieceId);
            return;
        }
        if (HitMark(screenPx, worldMm, v) is { } hit)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                if (EditRun.Run(Editor, () => Remove(hit.PieceId, hit.Index), report, _ => { })) Editor.SelectPiece(hit.PieceId);
            }
            else
            {
                picked = hit;
                cursor = worldMm;
                Editor.SelectPiece(hit.PieceId);
                Taken(hit.PieceId, hit.Index);
            }
            return;
        }
        if (Editor.Document.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic dentro de una pieza.");
            return;
        }
        if (EditRun.Run(Editor, () => Add(piece, worldMm), report, _ => { })) Editor.SelectPiece(piece.Id);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel() => picked = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (picked is not { } p || Editor.Document.FindPiece(p.PieceId) is not { } piece) return;
        DrawGhost(dc, v, piece, p.Index, cursor);
    }
}

/// <summary>Taladro: marca circular con cruz dentro de la pieza.</summary>
internal sealed class DrillTool(Editor editor, Func<ViewTransform> view, Action<string> report) : PieceMarkTool(editor, view, report), ITool
{
    private const int GrowX = 1, GrowY = 2;

    public override ToolInputs Inputs { get; } = new("Taladro", ("Diámetro (cm)", "0,3"),
        ("Crece por talla en horizontal (cm; vacío = nada)", ""), ("Crece por talla en vertical (cm; vacío = nada)", ""))
    {
        Map = [(DataField.Dist, "diámetro"), null, null], TextFields = [GrowX, GrowY],
        OptionTexts = ["Solo en esta mitad (piezas simétricas)"],
        More = [GrowX, GrowY],
    };

    protected override string Noun => "Taladro";

    public override string Hint => IsMoving
        ? "Taladro: haz clic donde va · otro clic en él lo deja en su sitio y solo cambia lo que crece · Esc cancela"
        : base.Hint;

    protected override Vec2? AtOf(int pieceId, int index) => Editor.Document.FindPiece(pieceId) is { } p && index < p.Drills.Count ? p.Drills[index].Position : null;

    /// <summary>Al coger uno, los campos enseñan lo que crece (0.46).</summary>
    protected override void Taken(int pieceId, int index)
    {
        var steps = Editor.Document.FindPiece(pieceId)!.Drills[index].Grade;
        string Text(Func<Vec2, double> way) => steps is null || steps.All(s => way(s) == 0) ? ""
            : steps.All(s => way(s) == way(steps[0])) ? Units.Format(way(steps[0])) : string.Join("; ", steps.Select(s => Units.Format(way(s))));
        (Inputs.Values[GrowX], Inputs.Values[GrowY]) = (Text(s => s.X), Text(s => s.Y));
        Inputs.Options[0] = Editor.Document.FindPiece(pieceId)!.Drills[index].OneSide;
    }

    /// <summary>Lo escrito: un crecimiento para todos los saltos o uno por salto separados con «;». Null si no crece.</summary>
    private Vec2[]? Growth()
    {
        double[] Read(int field) => Inputs.IsEmpty(field) ? new double[Editor.Document.Sizes.StepCount] : AutoGrade.Growth([.. Inputs.Values[field].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(text =>
            Units.TryParse(text, out var mm) ? mm : throw new ArgumentException($"«{text.Trim()}» no es una medida. Escribe, por ejemplo, 0,5 o 0,5; 0,5; 1; 1."))], Editor.Document.Sizes.StepCount);
        var steps = Read(GrowX).Zip(Read(GrowY), (x, y) => new Vec2(x, y)).ToArray();
        return steps.All(s => s == Vec2.Zero) ? null : steps;
    }

    protected override (int PieceId, int Index)? HitMark(Vec2 screenPx, Vec2 worldMm, ViewTransform v)
    {
        (int, int, double)? best = null;
        foreach (var piece in Editor.Document.Pieces)
            for (var i = 0; i < piece.Drills.Count; i++)
            {
                var d = piece.Drills[i];
                var px = v.WorldToScreen(d.Position).DistanceTo(screenPx);
                var reach = Math.Max(d.DiameterMm / 2 * v.PixelsPerMm, 6) + 3;
                if (px <= reach && (best is null || px < best.Value.Item3)) best = (piece.Id, i, px);
            }
        return best is { } b ? (b.Item1, b.Item2) : null;
    }

    protected override ICommand Add(PieceEntity piece, Vec2 at)
    {
        var add = new AddDrillCommand(piece.Id, at, EditRun.Mm(Inputs, 0), Inputs.Option);
        return Growth() is { } steps ? new SequenceCommand(add.Description, _ => add, d => new GradeDrillCommand(piece.Id, d.FindPiece(piece.Id)!.Drills.Count - 1, steps)) : add;
    }

    protected override ICommand Move(int pieceId, int index, Vec2 to)
    {
        var drill = Editor.Document.FindPiece(pieceId)!.Drills[index];
        var steps = Growth();
        ICommand move = new MoveDrillCommand(pieceId, index, to);
        var side = Inputs.Option;
        if (drill.OneSide != side)
        {
            var moved = move;
            move = drill.Position == to ? new SetDrillSideCommand(pieceId, index, side) : new SequenceCommand(moved.Description, _ => moved, _ => new SetDrillSideCommand(pieceId, index, side));
        }
        if (steps is null ? drill.Grade is null : drill.Grade is not null && steps.SequenceEqual(drill.Grade)) return move;
        var grade = new GradeDrillCommand(pieceId, index, steps);
        return drill.Position == to && drill.OneSide == side ? grade : new SequenceCommand(move.Description, _ => move, _ => grade);
    }

    protected override ICommand Remove(int pieceId, int index) => new RemoveDrillCommand(pieceId, index);

    protected override void DrawGhost(DrawingContext dc, ViewTransform v, PieceEntity piece, int index, Vec2 at) =>
        Drawing.DrawingSurface.DrawDrill(dc, v, at, piece.Drills[index].DiameterMm, Preview.Pen);
}

/// <summary>Anotación: texto dentro de la pieza ({pieza} y {talla} se rellenan solos).</summary>
internal sealed class AnnotationTool(Editor editor, Func<ViewTransform> view, Action<string> report, Func<IReadOnlyList<string>> phrases) : PieceMarkTool(editor, view, report), ITool
{
    public const string DefaultText = "{pieza} · {talla}";

    public override ToolInputs Inputs { get; } = new("Anotación",
        ("Texto ({pieza} = nombre, {talla} = talla base)", DefaultText),
        ("Alto del texto (cm)", "1"),
        ("Ángulo desde la horizontal (°, vacío = horizontal)", ""),
        ("Frase", "0"))
    {
        TextFields = [0], Map = [null, null, (DataField.Ang, "ángulo"), null],
        // Una frase hecha (0.54) hace las veces del texto escrito.
        Choices = [(3, () => ["Escribirlo aquí", .. phrases()])],
        ShowIf = [(0, x => x.Choice(3) == 0)],
    };

    private string Words => Inputs.Choice(3) is > 0 and var k && k <= phrases().Count ? phrases()[k - 1] : Inputs.Values[0];

    protected override string Noun => "Anotación";

    protected override Vec2? AtOf(int pieceId, int index) => Editor.Document.FindPiece(pieceId) is { } p && index < p.Annotations.Count ? p.Annotations[index].Position : null;

    /// <summary>Caja aproximada del texto (en mm) para saber si el clic cae encima.</summary>
    internal static bool Contains(Annotation a, string text, Vec2 world, double extraMm)
    {
        var r = -a.AngleDeg * Math.PI / 180;
        var d = world - a.Position;
        var local = new Vec2(d.X * Math.Cos(r) - d.Y * Math.Sin(r), d.X * Math.Sin(r) + d.Y * Math.Cos(r));
        var halfW = Math.Max(text.Length, 1) * a.HeightMm * 0.3 + extraMm;
        var halfH = a.HeightMm * 0.6 + extraMm;
        return Math.Abs(local.X) <= halfW && Math.Abs(local.Y) <= halfH;
    }

    protected override (int PieceId, int Index)? HitMark(Vec2 screenPx, Vec2 worldMm, ViewTransform v)
    {
        var doc = Editor.Document;
        for (var k = doc.Pieces.Count - 1; k >= 0; k--)
        {
            var piece = doc.Pieces[k];
            for (var i = piece.Annotations.Count - 1; i >= 0; i--)
                if (Contains(piece.Annotations[i], doc.AnnotationText(piece, piece.Annotations[i]), worldMm, 3 / v.PixelsPerMm))
                    return (piece.Id, i);
        }
        return null;
    }

    protected override ICommand Add(PieceEntity piece, Vec2 at)
    {
        var angle = Inputs.IsEmpty(2) ? 0 : EditRun.Number(Inputs, 2);
        return new AddAnnotationCommand(piece.Id, at, Words, EditRun.Mm(Inputs, 1), angle);
    }

    protected override ICommand Move(int pieceId, int index, Vec2 to) => new MoveAnnotationCommand(pieceId, index, to);

    protected override ICommand Remove(int pieceId, int index) => new RemoveAnnotationCommand(pieceId, index);

    protected override void DrawGhost(DrawingContext dc, ViewTransform v, PieceEntity piece, int index, Vec2 at)
    {
        var a = piece.Annotations[index];
        Drawing.DrawingSurface.DrawAnnotation(dc, v, Editor.Document.AnnotationText(piece, a), a with { Position = at }, Preview.Pen.Brush, Preview.PixelsPerDip);
    }
}

/// <summary>Hilo al bies: clic dentro de la pieza y su hilo queda a 45° de la horizontal.</summary>
internal sealed class BiasGrainTool(Editor editor, Action<string> report) : ITool
{
    public string Hint => "Hilo al bies: haz clic dentro de la pieza para poner su hilo a 45°";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic dentro de una pieza.");
            return;
        }
        if (EditRun.Run(editor, () => PieceEdits.BiasGrain(editor.Document, piece.Id), report, _ => { })) editor.SelectPiece(piece.Id);
    }
}

/// <summary>
/// Margen en un tramo: clic en dos sitios de una línea del contorno; ese tramo recibe el margen escrito
/// (la línea se parte sola en esos dos sitios).
/// </summary>
internal sealed class SeamSpanTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int LineId, double Along)? first;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Margen en un tramo", ("Margen del tramo (cm)", "2"), ("Ini (cm, vacío = con el ratón)", ""), ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "margen"), (DataField.Ini, "dónde empieza el tramo"), (DataField.Fin, "dónde acaba")],
        ButtonText = "Aplicar",
    };

    public string Hint => first is null
        ? !Inputs.IsEmpty(1) && !Inputs.IsEmpty(2) ? "Margen en un tramo: haz clic en la línea; el tramo va de Ini a Fin"
            : "Margen en un tramo: haz clic en el contorno de una pieza, donde empieza el tramo"
        : "Margen en un tramo: haz clic en la misma línea, donde acaba el tramo (o escribe Fin y pulsa Intro) · Esc cancela";

    private (int PieceId, int LineId, double Along, Vec2 Point)? Locate(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit) return null;
        var poly = editor.Document.LinePolyline(hit.Line);
        var target = editor.HitPoint(screenPx, view()) is { } p && hit.Line.Uses(p.Id) ? p.Position : worldMm;
        var (along, point, _) = Polyline.Closest(poly, target);
        return (hit.Piece.Id, hit.Line.Id, along, point);
    }

    /// <summary>
    /// De dónde a dónde va el tramo en esa línea: Ini y Fin mandan aunque se escriban después del primer clic (0.53); si no, empieza en el primero y
    /// acaba en el ratón. Null si falta dónde acaba; error si no cabe.
    /// </summary>
    private (double From, double To)? Span(int lineId, double clicked, double? mouse)
    {
        var length = editor.Document.LineLength(editor.Document.FindLine(lineId)!);
        var (ini, fin) = (EditRun.OptionalMm(Inputs, 1), EditRun.OptionalMm(Inputs, 2));
        if ((ini ?? 0) < 0 || (fin ?? 0) < 0 || (ini ?? 0) + (fin ?? 0) >= length) throw new ArgumentException($"La línea mide {Units.Format(length)} {Units.Symbol}: ese tramo no cabe.");
        var from = ini ?? clicked;
        return (fin is double f ? length - f : mouse) is double to ? (Math.Min(from, to), Math.Max(from, to)) : null;
    }

    private bool Create(int pieceId, int lineId, (double From, double To) span)
    {
        if (!EditRun.Run(editor, () => PieceEdits.SeamOnSpan(editor.Document, pieceId, lineId, span.From, span.To, EditRun.Mm(Inputs, 0)), report, _ => { })) return false;
        editor.SelectPiece(pieceId);
        first = null;
        return true;
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        cursor = worldMm;
        try
        {
            if (first is not { } a)
            {
                if (Locate(screenPx, worldMm) is not { } at)
                {
                    report("Haz clic sobre el contorno de una pieza.");
                    return;
                }
                // Con las dos puntas ya sabidas (Ini y Fin, o Fin y el clic) no hace falta otro clic.
                if (!Inputs.IsEmpty(2) && Span(at.LineId, at.Along, null) is { } known)
                {
                    Create(at.PieceId, at.LineId, known);
                    return;
                }
                first = (at.PieceId, at.LineId, at.Along);
                editor.SelectPiece(at.PieceId);
                return;
            }
            if (Now(a) is { } span) Create(a.PieceId, a.LineId, span);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    /// <summary>El tramo tal como está ahora, con el ratón; null (y se empieza de nuevo) si la línea ya no está.</summary>
    private (double From, double To)? Now((int PieceId, int LineId, double Along) a)
    {
        if (editor.Document.FindLine(a.LineId) is not { } line || editor.Document.FindPiece(a.PieceId) is null)
        {
            first = null;
            return null;
        }
        return Span(a.LineId, a.Along, Polyline.Closest(editor.Document.LinePolyline(line), cursor).Along);
    }

    public void Submit()
    {
        try
        {
            if (first is not { } a) report("Primero haz clic en el contorno de una pieza.");
            else if (Inputs.IsEmpty(1) && Inputs.IsEmpty(2)) report("Escribe Ini o Fin, o haz clic donde acaba el tramo.");
            else if (Now(a) is { } span) Create(a.PieceId, a.LineId, span);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel() => first = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is not { } a || editor.Document.FindLine(a.LineId) is not { } line) return;
        var poly = editor.Document.LinePolyline(line);
        double lo, hi;
        try
        {
            if (Now(a) is not { } now) return;
            (lo, hi) = now;
        }
        catch (ArgumentException)
        {
            return;
        }
        Preview.Marker(dc, v, Polyline.AtDistance(poly, Inputs.IsEmpty(1) ? a.Along : lo).Point);
        if (hi - lo < 0.5) return;
        var span = new List<Vec2>();
        const int steps = 40;
        for (var k = 0; k <= steps; k++) span.Add(Polyline.AtDistance(poly, lo + (hi - lo) * k / steps).Point);
        Preview.Polyline(dc, v, span, Preview.Highlight);
        Preview.LabelAt(dc, v, span[^1], $"Tramo de {Units.Format(hi - lo)} {Units.Symbol}");
    }
}
