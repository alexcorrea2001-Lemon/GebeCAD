using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.App.Tools;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Input;
using MouseAction = GebeCAD.Core.Input.MouseAction;
using MouseEvent = GebeCAD.Core.Input.MouseEvent;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>Área de dibujo: rejilla en cm, puntos y líneas, zoom y desplazamiento.</summary>
internal sealed class DrawingSurface : FrameworkElement
{
    private const double MinGridSpacingPx = 6;
    private const int MaxGridLines = 1000;
    private const double ViewMargin = 60;
    private const double MinPixelsPerMmForLabels = 0.6;

    private static readonly Brush Background = Frozen(new SolidColorBrush(Color.FromRgb(0xFC, 0xFC, 0xFB)));
    private static readonly Pen MinorPen = FrozenPen(Color.FromRgb(0xF0, 0xF1, 0xF2), 1);
    private static readonly Pen MajorPen = FrozenPen(Color.FromRgb(0xDD, 0xE1, 0xE5), 1);
    private static readonly Pen MetrePen = FrozenPen(Color.FromRgb(0xBF, 0xC6, 0xCD), 1);
    private static readonly Pen AxisPen = FrozenPen(Color.FromRgb(0x9A, 0xA6, 0xB2), 1);
    private static readonly Pen LinePen = FrozenPen(Color.FromRgb(0x2B, 0x33, 0x3D), 1.4);

    /// <summary>Línea de lomo: punto y raya, como en los patrones en papel.</summary>
    private static readonly Pen FoldPen = DashDotPen(Color.FromRgb(0x2B, 0x33, 0x3D), 1.4);

    /// <summary>Línea central de una pinza, y patas de una pinza que no es válida.</summary>
    private static readonly Pen DartAxisPen = DashDotPen(Color.FromRgb(0x7A, 0x86, 0x92), 1);
    private static readonly Pen MatchPen = DashPen(Color.FromRgb(0x7B, 0x3F, 0xB5), 3, [3, 2]);
    private static readonly Pen PleatPen = DashPen(Color.FromRgb(0x2B, 0x33, 0x3D), 1, [4, 3]);
    private static readonly Pen GatherPen = DashPen(Color.FromRgb(0xC0, 0x6A, 0x2B), 2.6, [1.5, 1.5]);

    private static Pen DashPen(Color color, double thickness, double[] dashes)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness) { DashStyle = new DashStyle(dashes, 0) };
        pen.Freeze();
        return pen;
    }

    private static readonly Pen InvalidDartPen = FrozenPen(Color.FromRgb(0xD6, 0x3B, 0x3B), 2.4);
    private static readonly Pen DartPressPen = FrozenPen(Color.FromRgb(0xC2, 0x5E, 0x00), 2);
    private static readonly Pen DimensionPen = FrozenPen(Color.FromRgb(0x2F, 0x5D, 0xA8), 1.2);
    private static readonly Pen BrokenDimensionPen = DashPen(Color.FromRgb(0xD6, 0x3B, 0x3B), 1.2, [4, 3]);
    private static readonly Brush DimensionBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2F, 0x5D, 0xA8)));
    private static readonly Brush BrokenDimensionBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xD6, 0x3B, 0x3B)));

    private static Pen DashDotPen(Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness) { DashStyle = new DashStyle([8, 3, 1.5, 3], 0) };
        pen.Freeze();
        return pen;
    }
    private static readonly Pen PointPen = FrozenPen(Color.FromRgb(0x2B, 0x33, 0x3D), 1.3);
    private static readonly Pen SelectedPen = FrozenPen(Color.FromRgb(0x1F, 0xA3, 0x9A), 2.6);
    private static readonly Brush PointFill = Frozen(new SolidColorBrush(Colors.White));
    private static readonly Pen HoverPen = FrozenPen(Color.FromArgb(0x90, 0x1F, 0xA3, 0x9A), 5);
    private static readonly Pen HoverRingPen = FrozenPen(Color.FromRgb(0x1F, 0xA3, 0x9A), 1.6);
    private static readonly Brush SelectedPointFill = Frozen(new SolidColorBrush(Color.FromRgb(0x1F, 0xA3, 0x9A)));
    private static readonly Brush LabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x5F, 0x6B, 0x78)));
    private static readonly Brush LabelStrongBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x17, 0x2C, 0x45)));
    private static readonly Brush LabelBackBrush = Frozen(new SolidColorBrush(Color.FromArgb(0xD8, 0xFC, 0xFC, 0xFB)));
    private static readonly Typeface LabelFont = new("Segoe UI");
    private static readonly Brush PieceFill = Frozen(new SolidColorBrush(Color.FromArgb(0x22, 0x2A, 0x9D, 0x8F)));
    private static readonly Brush PieceFillSelected = Frozen(new SolidColorBrush(Color.FromArgb(0x38, 0x1F, 0xA3, 0x9A)));
    private static readonly Pen CutPen = FrozenPen(Color.FromRgb(0x10, 0x30, 0x40), 2);
    private static readonly Pen CutPenSelected = FrozenPen(Color.FromRgb(0x1F, 0xA3, 0x9A), 2.6);
    private static readonly Pen SewPen = DashedPen(Color.FromRgb(0x40, 0x60, 0x70), 1);
    private static readonly Pen NotchPen = FrozenPen(Color.FromRgb(0x10, 0x30, 0x40), 1.5);
    private static readonly Pen GrainPen = FrozenPen(Color.FromRgb(0x80, 0x30, 0x10), 1.5);
    private static readonly Brush PieceLabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x10, 0x30, 0x40)));

    private int? hoverPointId;
    private int? hoverLineId;
    private bool initialized;
    private bool panning;
    private bool spaceDown;
    private Point lastPan;

    public DrawingSurface()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Cursor = Cursors.Cross;
    }

    public ViewTransform View { get; } = new();
    public Editor? Editor { get; set; }
    public ITool? Tool { get; set; }

    public bool ShowGrid { get; set; } = true;
    public bool ShowPointNames { get; set; } = true;

    /// <summary>Dibujar todas las tallas superpuestas (nido de escalado).</summary>
    public bool ShowGrading { get; set; }

    private static readonly Color[] SizeColors =
    [
        Color.FromRgb(0xE0, 0x6C, 0x3C), Color.FromRgb(0x3C, 0x8D, 0xD9), Color.FromRgb(0x8E, 0x5C, 0xD6),
        Color.FromRgb(0xD9, 0xA4, 0x1E), Color.FromRgb(0xC8, 0x3E, 0x8C), Color.FromRgb(0x4B, 0xA8, 0x4F),
    ];

    private static readonly Color BaseSizeColor = Color.FromRgb(0x2B, 0x33, 0x3D);
    private static readonly Pen[] SizePens = SizeColors.Select(c => FrozenPen(c, 1.1)).ToArray();
    private static readonly Brush[] SizeBrushes = SizeColors.Select(c => Frozen(new SolidColorBrush(c))).ToArray();
    private static readonly Brush BaseSizeBrush = Frozen(new SolidColorBrush(BaseSizeColor));

    public event Action<Vec2>? CursorMoved;
    public event Action? ViewChanged;
    public event Action? ToolStateChanged;

    public void ResetView()
    {
        View.FitTo(Vec2.Zero, new Vec2(1000, 600), Math.Max(ActualWidth, 1), Math.Max(ActualHeight, 1), ViewMargin);
        AfterViewChange();
    }

    /// <summary>Zoom alrededor del centro de la vista (teclado y botones).</summary>
    public void ZoomCentered(double factor)
    {
        View.ZoomAt(new Vec2(ActualWidth / 2, ActualHeight / 2), factor);
        AfterViewChange();
    }

    public void FitToDocument()
    {
        // Incluye los márgenes de costura, para que la línea de corte no quede fuera de la vista.
        if (Editor?.Document.Bounds() is not { } bounds)
        {
            ResetView();
            return;
        }
        View.FitTo(bounds.Min, bounds.Max, Math.Max(ActualWidth, 1), Math.Max(ActualHeight, 1), ViewMargin);
        AfterViewChange();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (!initialized && ActualWidth > 0 && ActualHeight > 0)
        {
            initialized = true;
            ResetView();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        dc.DrawRectangle(Background, null, new Rect(0, 0, w, h));
        if (ShowGrid) DrawGrid(dc, w, h);
        if (Editor is null) return;

        var doc = Editor.Document;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (ShowGrading) DrawGradingNest(dc, doc, dpi);
        foreach (var piece in doc.PiecesOnTable) DrawPiece(dc, piece, piece.Id == Editor.SelectedPieceId, dpi);
        // Lo que solo es de piezas guardadas aparte («Enviar al menú») no se dibuja.
        var (hiddenLines, hiddenPoints) = doc.HiddenGeometry();

        if (hoverPointId is null && hoverLineId is int hl && doc.FindLine(hl) is { } hoverLine)
            Preview.Polyline(dc, View, doc.LinePolyline(hoverLine), HoverPen);
        var folds = doc.Pieces.SelectMany(p => p.Internals).Where(i => i.Fold).Select(i => i.LineId).ToHashSet();
        foreach (var l in doc.Lines.Where(l => !hiddenLines.Contains(l.Id)))
            Preview.Polyline(dc, View, doc.LinePolyline(l), l.Id == Editor.SelectedLineId || Editor.SelectedLines.Contains(l.Id) ? SelectedPen : folds.Contains(l.Id) ? FoldPen : LinePen);
        for (var i = 0; i < doc.Dimensions.Count; i++) DrawDimension(dc, doc, doc.Dimensions[i], Editor.SelectedDimensions.Contains(i), dpi);
        var showLabels = ShowPointNames && View.PixelsPerMm >= MinPixelsPerMmForLabels;

        // Puntos: primero los marcadores; después una sola etiqueta por sitio, aunque haya varios
        // puntos en el mismo lugar, y colocadas para que no se pisen (si no caben, se ocultan;
        // el punto seleccionado o bajo el cursor siempre muestra su nombre).
        var groups = new List<(Vec2 Screen, List<GebeCAD.Core.Model.PointEntity> Points)>();
        var groupAt = new Dictionary<(long, long), int>();
        var visible = new Rect(-40, -40, w + 80, h + 80);
        foreach (var p in doc.Points)
        {
            if (hiddenPoints.Contains(p.Id)) continue;
            var s = View.WorldToScreen(p.Position);
            if (!visible.Contains(s.X, s.Y)) continue;
            var selected = p.Id == Editor.SelectedPointId || Editor.SelectedPoints.Contains(p.Id);
            dc.DrawEllipse(selected ? SelectedPointFill : PointFill, selected ? SelectedPen : PointPen, new Point(s.X, s.Y), selected ? 4.5 : 3.5, selected ? 4.5 : 3.5);
            if (p.Id == hoverPointId) dc.DrawEllipse(null, HoverRingPen, new Point(s.X, s.Y), 8, 8);
            var key = ((long)Math.Floor(s.X / 2), (long)Math.Floor(s.Y / 2));
            if (groupAt.TryGetValue(key, out var g)) groups[g].Points.Add(p);
            else
            {
                groupAt[key] = groups.Count;
                groups.Add((s, [p]));
            }
        }
        var texts = new List<FormattedText>();
        var requests = new List<LabelLayout.Request>();
        // Los puntos que salen solos de pliegues e hilvanes no se rotulan (solo si se eligen o se pasa por encima).
        var quiet = doc.QuietPointIds();
        foreach (var (s, pts) in groups)
        {
            var important = pts.Any(p => p.Id == Editor.SelectedPointId || p.Id == hoverPointId);
            if (!showLabels && !important) continue;
            if (!important && pts.All(p => quiet.Contains(p.Id))) continue;
            var text = pts.Count <= 3 ? string.Join(" · ", pts.Select(p => p.Name)) : $"{pts[0].Name} · {pts[1].Name} +{pts.Count - 2}";
            var label = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFont, 11,
                important ? LabelStrongBrush : LabelBrush, dpi);
            texts.Add(label);
            requests.Add(new LabelLayout.Request(s, label.Width, label.Height, important));
        }
        foreach (var placed in LabelLayout.Place(requests))
        {
            dc.DrawRoundedRectangle(LabelBackBrush, null, new Rect(placed.X - 3, placed.Y - 1, placed.Width + 6, placed.Height + 2), 3, 3);
            dc.DrawText(texts[placed.Index], new Point(placed.X, placed.Y));
        }

        Tool?.Render(dc, View);
    }

    /// <summary>
    /// Cota dibujada: línea con remates y la medida en el centro (en la talla base; con «Ver todas las tallas»,
    /// la de cada talla si sus puntos escalan). Rota (falta un punto): en rojo y discontinua.
    /// </summary>
    private void DrawDimension(DrawingContext dc, GebeCAD.Core.Model.PatternDocument doc, GebeCAD.Core.Model.Dimension d, bool selected, double dpi)
    {
        var (start, end, broken) = doc.DimensionEnds(d);
        var (a, b) = (View.WorldToScreen(start), View.WorldToScreen(end));
        var along = b - a;
        if (along.Length < 1) return;
        var pen = selected ? SelectedPen : broken ? BrokenDimensionPen : DimensionPen;
        var n = new Vec2(-along.Y, along.X) * (5 / along.Length);
        dc.DrawLine(pen, P(a), P(b));
        dc.DrawLine(pen, P(a - n), P(a + n));
        dc.DrawLine(pen, P(b - n), P(b + n));
        string text;
        if (broken) text = "cota rota (falta un punto)";
        else if (!doc.DimensionGraded(d)) text = $"{Units.Format(doc.DimensionLength(d))} {Units.Symbol}";
        else if (!ShowGrading) text = $"{Units.Format(doc.DimensionLength(d))} {Units.Symbol} (talla {doc.Sizes.BaseName})";
        else text = string.Join("\n", Enumerable.Range(0, doc.Sizes.Count)
            .Select(k => $"{doc.Sizes.Names[k]}: {Units.Format(doc.DimensionLength(d, k))} {Units.Symbol}"));
        var label = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFont, 12,
            broken ? BrokenDimensionBrush : DimensionBrush, dpi);
        var mid = (a + b) * 0.5;
        var at = new Point(mid.X - label.Width / 2, mid.Y - label.Height - 4);
        dc.DrawRoundedRectangle(LabelBackBrush, null, new Rect(at.X - 3, at.Y - 1, label.Width + 6, label.Height + 2), 3, 3);
        dc.DrawText(label, at);
    }

    private void DrawPiece(DrawingContext dc, GebeCAD.Core.Model.PieceEntity piece, bool selected, double dpi)
    {
        var doc = Editor!.Document;
        IReadOnlyList<Vec2> cut, sew;
        try
        {
            cut = doc.PieceCutLine(piece);
            sew = doc.PieceSewLine(piece);
        }
        catch (ArgumentException)
        {
            return;
        }

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(View.WorldToScreen(cut[0])), true, true);
            for (var i = 1; i < cut.Count; i++) ctx.LineTo(P(View.WorldToScreen(cut[i])), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(selected ? PieceFillSelected : PieceFill, selected ? CutPenSelected : CutPen, g);
        Preview.Polyline(dc, View, [.. sew, sew[0]], SewPen);

        foreach (var notch in piece.Notches)
        {
            var (outer, inner) = doc.NotchGeometry(piece, notch);
            dc.DrawLine(NotchPen, P(View.WorldToScreen(outer)), P(View.WorldToScreen(inner)));
        }

        DrawGrain(dc, View.WorldToScreen(piece.GrainStart), View.WorldToScreen(piece.GrainEnd));

        foreach (var drill in piece.Drills) DrawDrill(dc, View, drill.Position, drill.DiameterMm, NotchPen);
        // Pliegues: sus líneas de raya corta. Fruncidos: el tramo, marcado.
        foreach (var pleat in piece.Pleats)
            foreach (var id in pleat.LineIds)
                if (doc.FindLine(id) is { } line) Preview.Polyline(dc, View, doc.LinePolyline(line), PleatPen);
        foreach (var gather in piece.Gathers.Where(g => doc.GatherFits(piece, g)))
        {
            var polys = doc.PieceEdgePolylines(piece);
            foreach (var i in GebeCAD.Core.Construction.Gathers.GatherPath(doc, piece, gather)) Preview.Polyline(dc, View, polys[i], GatherPen);
        }
        foreach (var dart in piece.Darts)
        {
            // Pinza: línea central de punto y raya; si no es válida, las patas en rojo.
            if (GebeCAD.Core.Construction.DartGeometry.Problem(doc, piece, dart) is not null)
            {
                foreach (var leg in new[] { dart.LegALineId, dart.LegBLineId })
                    if (doc.FindLine(leg) is { } line) Preview.Polyline(dc, View, doc.LinePolyline(line), InvalidDartPen);
                continue;
            }
            var shape = GebeCAD.Core.Construction.DartGeometry.Shape(doc, piece, dart);
            dc.DrawLine(DartAxisPen, P(View.WorldToScreen(shape.Apex)), P(View.WorldToScreen(shape.MouthCenter)));
            DrawDartPress(dc, View.WorldToScreen(shape.Apex), View.WorldToScreen(shape.MouthCenter),
                View.WorldToScreen(dart.Press == GebeCAD.Core.Model.DartPress.TowardA ? shape.MouthA : shape.MouthB));
        }
        // Líneas de casado de la orden (0.19): violeta, gruesas, para que corte las vea.
        if (doc.Order is { } order)
            foreach (var m in order.MatchLines.Where(m => m.PieceId == piece.Id))
                if (doc.FindLine(m.LineId) is { } line) Preview.Polyline(dc, View, doc.LinePolyline(line), MatchPen);
        foreach (var note in piece.Annotations) DrawAnnotation(dc, View, doc.AnnotationText(piece, note), note, PieceLabelBrush, dpi);

        // Con textos propios, el nombre automático sobra (y se montaría encima). La nota de un fruncido no cuenta.
        if (!piece.ShowsAutoName) return;
        var c = View.WorldToScreen(Polygon.Centroid(sew));
        var label = new FormattedText(piece.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFont, 13, PieceLabelBrush, dpi);
        // Con modelo, debajo del nombre: «Cortar 2 (par) · Principal» (0.19).
        var cutText = GebeCAD.Core.Production.Cutting.Label(doc, piece);
        var cutLabel = cutText is null ? null : new FormattedText(cutText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFont, 11, PieceLabelBrush, dpi);
        var top = c.Y - (label.Height + (cutLabel?.Height ?? 0)) / 2;
        dc.DrawText(label, new Point(c.X - label.Width / 2 + 14, top));
        if (cutLabel is not null) dc.DrawText(cutLabel, new Point(c.X - cutLabel.Width / 2 + 14, top + label.Height));
    }

    private void DrawGradingNest(DrawingContext dc, GebeCAD.Core.Model.PatternDocument doc, double dpi)
    {
        var sizes = doc.Sizes;
        var colorIndex = 0;
        var legendY = 12.0;
        for (var k = 0; k < sizes.Count; k++)
        {
            var isBase = k == sizes.BaseIndex;
            var slot = isBase ? -1 : colorIndex++ % SizeColors.Length;
            var swatch = isBase ? BaseSizeBrush : SizeBrushes[slot];
            if (!isBase)
            {
                var pen = SizePens[slot];
                var sized = doc.ForSize(k);
                var sizedHidden = sized.HiddenGeometry().Lines;
                foreach (var l in sized.Lines.Where(l => !sizedHidden.Contains(l.Id))) Preview.Polyline(dc, View, sized.LinePolyline(l), pen);
                foreach (var piece in sized.PiecesOnTable)
                {
                    try
                    {
                        var cut = sized.PieceCutLine(piece);
                        Preview.Polyline(dc, View, [.. cut, cut[0]], pen);
                    }
                    catch (ArgumentException)
                    {
                    }
                }
            }

            dc.DrawRoundedRectangle(swatch, null, new Rect(12, legendY + 3, 12, 12), 3, 3);
            var text = new FormattedText(isBase ? $"{sizes.Names[k]} (base)" : sizes.Names[k], CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, LabelFont, 12, swatch, dpi);
            dc.DrawText(text, new Point(30, legendY));
            legendY += 20;
        }
    }

    /// <summary>Taladro: círculo del diámetro real (mínimo visible) con una cruz.</summary>
    internal static void DrawDrill(DrawingContext dc, ViewTransform view, Vec2 at, double diameterMm, Pen pen)
    {
        // Taladro: siempre una cruz «+» (como en el taller), sin nombre. Crece con el zoom pero nunca baja de 6 px.
        var c = P(view.WorldToScreen(at));
        var r = Math.Max(diameterMm / 2 * view.PixelsPerMm, 3);
        var arm = Math.Max(r * 2, 6);
        dc.DrawLine(pen, new Point(c.X - arm, c.Y), new Point(c.X + arm, c.Y));
        dc.DrawLine(pen, new Point(c.X, c.Y - arm), new Point(c.X, c.Y + arm));
    }

    /// <summary>Anotación: texto centrado en su posición, del alto real y girado con la pieza.</summary>
    internal static void DrawAnnotation(DrawingContext dc, ViewTransform view, string text, Annotation note, Brush brush, double dpi)
    {
        var size = note.HeightMm * view.PixelsPerMm;
        if (size < 3) return;
        var c = P(view.WorldToScreen(note.Position));
        var label = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFont, Math.Min(size, 2000), brush, dpi);
        dc.PushTransform(new RotateTransform(-note.AngleDeg, c.X, c.Y));
        dc.DrawText(label, new Point(c.X - label.Width / 2, c.Y - label.Height / 2));
        dc.Pop();
    }

    /// <summary>Flecha naranja en la pinza, hacia el lado donde se plancha (junto a la pata elegida).</summary>
    private static void DrawDartPress(DrawingContext dc, Vec2 apex, Vec2 mouthCenter, Vec2 pressedMouth)
    {
        var axis = mouthCenter - apex;
        if (axis.Length < 30) return;
        var u = axis * (1 / axis.Length);
        var n = new Vec2(-u.Y, u.X);
        if ((pressedMouth - mouthCenter).X * n.X + (pressedMouth - mouthCenter).Y * n.Y < 0) n = n * -1;
        // La pata hacia la que se plancha, en naranja, y una flecha clara cerca de la boca.
        dc.DrawLine(DartPressPen, P(apex), P(pressedMouth));
        var start = apex + axis * 0.7;
        var tip = start + n * 22;
        dc.DrawLine(DartPressPen, P(start), P(tip));
        foreach (var side in new[] { 1.0, -1.0 })
            dc.DrawLine(DartPressPen, P(tip), P(tip - n * 8 + u * (5 * side)));
    }

    private static void DrawGrain(DrawingContext dc, Vec2 a, Vec2 b)
    {
        var d = b - a;
        var len = d.Length;
        if (len < 2) return;
        dc.DrawLine(GrainPen, P(a), P(b));
        var u = d * (1 / len);
        var n = new Vec2(-u.Y, u.X);
        const double head = 9;
        foreach (var (tip, dir) in new[] { (b, u), (a, u * -1) })
        {
            var back = tip - dir * head;
            dc.DrawLine(GrainPen, P(tip), P(back + n * (head / 2)));
            dc.DrawLine(GrainPen, P(tip), P(back - n * (head / 2)));
        }
    }

    private void DrawGrid(DrawingContext dc, double w, double h)
    {
        var min = View.ScreenToWorld(new Vec2(0, h));
        var max = View.ScreenToWorld(new Vec2(w, 0));
        DrawGridLevel(dc, 10, MinorPen, min, max, w, h);
        DrawGridLevel(dc, 100, MajorPen, min, max, w, h);
        DrawGridLevel(dc, 1000, MetrePen, min, max, w, h);

        var o = View.WorldToScreen(Vec2.Zero);
        var ox = Math.Round(o.X) + 0.5;
        var oy = Math.Round(o.Y) + 0.5;
        dc.DrawLine(AxisPen, new Point(ox, 0), new Point(ox, h));
        dc.DrawLine(AxisPen, new Point(0, oy), new Point(w, oy));
    }

    private void DrawGridLevel(DrawingContext dc, double stepMm, Pen pen, Vec2 min, Vec2 max, double w, double h)
    {
        if (stepMm * View.PixelsPerMm < MinGridSpacingPx) return;
        long x0 = (long)Math.Ceiling(min.X / stepMm), x1 = (long)Math.Floor(max.X / stepMm);
        long y0 = (long)Math.Ceiling(min.Y / stepMm), y1 = (long)Math.Floor(max.Y / stepMm);
        if (x1 - x0 > MaxGridLines || y1 - y0 > MaxGridLines) return;
        for (var i = x0; i <= x1; i++)
        {
            var x = Math.Round(View.WorldToScreen(new Vec2(i * stepMm, 0)).X) + 0.5;
            dc.DrawLine(pen, new Point(x, 0), new Point(x, h));
        }
        for (var j = y0; j <= y1; j++)
        {
            var y = Math.Round(View.WorldToScreen(new Vec2(0, j * stepMm)).Y) + 0.5;
            dc.DrawLine(pen, new Point(0, y), new Point(w, y));
        }
    }

    private readonly MouseChord chord = new();
    private bool pressActive;

    /// <summary>Doble botón (izquierdo + derecho) o Tab: abrir los valores exactos en esa posición.</summary>
    public event Action<Vec2, Vec2>? PopupRequested;

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var pos = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && spaceDown && chord.IsIdle))
        {
            panning = true;
            lastPan = pos;
            CaptureMouse();
            Cursor = Cursors.SizeAll;
            e.Handled = true;
            return;
        }
        if (Tool is null) return;
        chord.ActsOnPress = Tool.ActsOnPress;
        chord.DragAsTwoClicks = Tool.DragAsTwoClicks;
        if (e.ChangedButton == MouseButton.Left) Dispatch(chord.LeftDown(V(pos), e.ClickCount));
        else if (e.ChangedButton == MouseButton.Right) Dispatch(chord.RightDown(V(pos)));
        else return;
        if (!chord.IsIdle) CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);
        if (panning)
        {
            View.Pan(new Vec2(pos.X - lastPan.X, pos.Y - lastPan.Y));
            lastPan = pos;
            AfterViewChange();
            return;
        }
        var s = V(pos);
        var world = View.ScreenToWorld(s);
        if (Editor is not null)
        {
            hoverPointId = Editor.HitPoint(s, View)?.Id;
            hoverLineId = hoverPointId is null ? Editor.HitLine(s, View)?.Id : null;
        }
        ToolMove(s, world);
        CursorMoved?.Invoke(world);
        InvalidateVisual();
    }

    /// <summary>Movimiento para la herramienta: si empieza un arrastre de dos pasos, primero su clic inicial.</summary>
    private void ToolMove(Vec2 screenPx, Vec2 world)
    {
        if (Tool is null) return;
        if (!chord.IsIdle)
        {
            chord.DragAsTwoClicks = Tool.DragAsTwoClicks;
            var events = chord.Move(screenPx);
            if (events.Count > 0) Dispatch(events);
        }
        Tool.OnMouseMove(screenPx, world);
    }

    /// <summary>Prueba de humo: simula que el ratón se mueve hasta ahí.</summary>
    internal void SimulateMove(Vec2 screenPx)
    {
        ToolMove(screenPx, View.ScreenToWorld(screenPx));
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (panning && (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left))
        {
            panning = false;
            ReleaseMouseCapture();
            Cursor = Cursors.Cross;
            return;
        }
        if (Tool is null) return;
        var s = V(e.GetPosition(this));
        if (e.ChangedButton == MouseButton.Left)
        {
            var events = chord.LeftUp(s);
            if (pressActive && events.Count == 0)
            {
                // Herramientas de arrastre: reciben el soltar como siempre.
                pressActive = false;
                Tool.OnMouseUp(s, View.ScreenToWorld(s));
                ToolStateChanged?.Invoke();
                InvalidateVisual();
            }
            Dispatch(events);
        }
        else if (e.ChangedButton == MouseButton.Right) Dispatch(chord.RightUp(s));
        if (chord.IsIdle && IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (chord.IsIdle) return;
        // Captura perdida a mitad de una pulsación (otra ventana, Alt+Tab): no se hace nada.
        chord.Reset();
        if (pressActive) Tool?.Cancel();
        pressActive = false;
        panning = false;
        Cursor = Cursors.Cross;
        ToolStateChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Justo antes de pasar un clic a la herramienta (para quitar el aviso anterior).</summary>
    public event Action? ActionStarting;

    /// <summary>Lleva a la herramienta lo que el autómata del ratón ha decidido.</summary>
    private void Dispatch(IReadOnlyList<MouseEvent> events)
    {
        if (Tool is null) return;
        chord.ActsOnPress = Tool.ActsOnPress;
        chord.DragAsTwoClicks = Tool.DragAsTwoClicks;
        if (events.Any(e => e.Action is MouseAction.Click or MouseAction.Press)) ActionStarting?.Invoke();
        foreach (var ev in events)
        {
            var world = View.ScreenToWorld(ev.Position);
            switch (ev.Action)
            {
                case MouseAction.Press:
                    pressActive = true;
                    Tool.OnMouseDown(ev.Position, world);
                    break;
                case MouseAction.Click:
                    Tool.OnMouseDown(ev.Position, world);
                    Tool.OnMouseUp(ev.Position, world);
                    break;
                case MouseAction.DoubleClick or MouseAction.Finish:
                    Tool.Finish();
                    break;
                case MouseAction.CancelPress:
                    pressActive = false;
                    Tool.Cancel();
                    break;
                case MouseAction.Chord:
                    PopupRequested?.Invoke(ev.Position, world);
                    break;
            }
        }
        if (events.Count == 0) return;
        ToolStateChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Prueba de humo: simula pulsaciones de ratón sin ratón real.</summary>
    internal void Simulate(MouseButton button, bool down, Vec2 screenPx, int clickCount = 1)
    {
        chord.ActsOnPress = Tool?.ActsOnPress ?? false;
        chord.DragAsTwoClicks = Tool?.DragAsTwoClicks ?? false;
        var events = (button, down) switch
        {
            (MouseButton.Left, true) => chord.LeftDown(screenPx, clickCount),
            (MouseButton.Left, false) => chord.LeftUp(screenPx),
            (MouseButton.Right, true) => chord.RightDown(screenPx),
            _ => chord.RightUp(screenPx),
        };
        if (button == MouseButton.Left && !down && pressActive && events.Count == 0)
        {
            pressActive = false;
            Tool?.OnMouseUp(screenPx, View.ScreenToWorld(screenPx));
        }
        Dispatch(events);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        View.ZoomAt(V(e.GetPosition(this)), e.Delta > 0 ? 1.2 : 1 / 1.2);
        AfterViewChange();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Space)
        {
            spaceDown = true;
            e.Handled = true;
        }
        else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && IsMouseOver && Tool is not null)
        {
            var p = V(Mouse.GetPosition(this));
            PopupRequested?.Invoke(p, View.ScreenToWorld(p));
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Tool is not null)
        {
            Tool.Finish();
            ToolStateChanged?.Invoke();
            InvalidateVisual();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Tool?.Cancel();
            Editor?.ClearSelection();
            ToolStateChanged?.Invoke();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) spaceDown = false;
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        spaceDown = false;
    }

    private void AfterViewChange()
    {
        InvalidateVisual();
        ViewChanged?.Invoke();
    }

    private static Point P(Vec2 v) => new(v.X, v.Y);
    private static Vec2 V(Point p) => new(p.X, p.Y);

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }

    private static Pen DashedPen(Color c, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(c), thickness) { DashStyle = new DashStyle([6, 4], 0) };
        pen.Freeze();
        return pen;
    }

    private static Pen FrozenPen(Color c, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(c), thickness);
        pen.Freeze();
        return pen;
    }
}
