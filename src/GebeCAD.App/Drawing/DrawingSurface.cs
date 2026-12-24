using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.App.Chrome;
using GebeCAD.App.Tools;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Input;
using MouseAction = GebeCAD.Core.Input.MouseAction;
using MouseEvent = GebeCAD.Core.Input.MouseEvent;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>
/// Área de dibujo: rejilla en cm, puntos y líneas, zoom y desplazamiento. Va en dos capas (0.37.2): el patrón, que solo se pinta cuando cambia
/// algo o se mueve la vista, y encima lo que sigue al ratón (vista previa de la herramienta y lo que hay debajo). Mover el ratón solo
/// pinta la de arriba.
/// </summary>
internal sealed class DrawingSurface : FrameworkElement
{
    private const double MinGridSpacingPx = 6;
    private const int MaxGridLines = 1000;
    private const double ViewMargin = 60;
    private const double MinPixelsPerMmForLabels = 0.6;

    // Colores del lienzo (0.25): salen de la paleta clara u oscura y se rehacen al cambiar de modo.
    private int paletteVersion = -1;
    private Brush Background = null!;
    private Pen MinorPen = null!, MajorPen = null!, MetrePen = null!, AxisPen = null!, LinePen = null!;

    /// <summary>Línea de lomo: punto y raya, como en los patrones en papel.</summary>
    private Pen FoldPen = null!;

    /// <summary>Línea central de una pinza, y patas de una pinza que no es válida.</summary>
    private Pen DartAxisPen = null!;
    /// <summary>Dónde estaba lo que se ha plegado, y el doblez (0.38).</summary>
    private Pen FlatPen = null!, CreasePen = null!;
    private Brush FlatBrush = null!, FoldPaper = null!;
    private Pen MatchPen = null!, PleatPen = null!, GatherPen = null!;
    private Pen InvalidDartPen = null!, DartPressPen = null!, DimensionPen = null!, BrokenDimensionPen = null!;
    private Brush DimensionBrush = null!, BrokenDimensionBrush = null!;
    private Pen PointPen = null!, SelectedPen = null!, HoverPen = null!, HoverRingPen = null!;
    private Brush PointFill = null!, SelectedPointFill = null!, LabelBrush = null!, LabelStrongBrush = null!, LabelBackBrush = null!;
    private static readonly Typeface LabelFont = new("Segoe UI");
    private Pen CutPen = null!, CutPenSelected = null!, SewPen = null!, NotchPen = null!, GrainPen = null!;
    private Brush PieceLabelBrush = null!, GrainBrush = null!;
    private Color BaseSizeColor;
    private Brush BaseSizeBrush = null!;

    private void EnsurePalette()
    {
        if (paletteVersion == ThemeManager.Version) return;
        paletteVersion = ThemeManager.Version;
        texts.Clear();
        var c = ThemeManager.Canvas;
        Pen P(uint argb, double t, double[]? dash = null) => ThemeManager.Pen(argb, t, dash);
        Brush B(uint argb) => ThemeManager.Brush(argb);
        double[] dashDot = [8, 3, 1.5, 3];
        Background = B(c.Background);
        MinorPen = P(c.GridMinor, 1);
        // Copias: los del tema cambian de color con él y no se pueden congelar.
        RulerBack = Copy("InspectorBackBrush");
        RulerText = Copy("MutedTextBrush");
        RulerPen = Line("MutedTextBrush", 1);
        RulerEdge = Line("CardBorderBrush", 1);
        RulerMouse = Line("AccentBrush", 1.5);

        static Brush Copy(string name)
        {
            var brush = DialogParts.Res(name).CloneCurrentValue();
            brush.Freeze();
            return brush;
        }
        static Pen Line(string name, double width)
        {
            var pen = new Pen(Copy(name), width);
            pen.Freeze();
            return pen;
        }
        MajorPen = P(c.GridMajor, 1);
        MetrePen = P(c.GridMetre, 1);
        AxisPen = P(c.Axis, 1);
        LinePen = P(c.Line, 1.4);
        FoldPen = P(c.Line, 1.4, dashDot);
        DartAxisPen = P(c.DartAxis, 1, dashDot);
        FlatPen = P((c.Line & 0x00FFFFFF) | 0x40000000, 1, [2, 3]);
        FlatBrush = B((c.Line & 0x00FFFFFF) | 0x50000000);
        CreasePen = P(c.Selected, 2, dashDot);
        FoldPaper = FoldDrawing.Paper(0xC8);
        MatchPen = P(c.Match, 3, [3, 2]);
        PleatPen = P(c.Line, 1, [4, 3]);
        GatherPen = P(c.Gather, 2.6, [1.5, 1.5]);
        InvalidDartPen = P(c.Error, 2.4);
        DartPressPen = P(c.DartPress, 2);
        DimensionPen = P(c.Dimension, 1);
        BrokenDimensionPen = P(c.Error, 1.2, [4, 3]);
        DimensionBrush = B(c.Dimension);
        BrokenDimensionBrush = B(c.Error);
        // Puntos como en el rediseño: bolitas rellenas del color de las líneas.
        PointPen = P(c.Point, 1.3);
        PointFill = B(c.Point);
        SelectedPen = P(c.Selected, 2.2);
        HoverPen = P((c.Hover & 0x00FFFFFF) | 0xB0000000, 4);
        HoverRingPen = P(c.Selected, 1.6);
        SelectedPointFill = B(c.Background);
        LabelBrush = B(c.Label);
        LabelStrongBrush = B(c.LabelStrong);
        LabelBackBrush = B(c.LabelBack);
        CutPen = P(c.Cut, 2);
        CutPenSelected = P(c.Cut, 2.6);
        SewPen = P(c.Sew, 1.1, [6, 4]);
        NotchPen = P(c.Notch, 1.5);
        GrainPen = P(c.Grain, 1.5);
        GrainBrush = B(c.Grain);
        PieceLabelBrush = B(c.PieceLabel);
        BaseSizeColor = ThemeManager.ToColor(c.Line);
        BaseSizeBrush = B(c.Line);
    }

    private readonly DrawingVisual patternLayer = new(), mouseLayer = new();
    private readonly TextShapes texts = new(LabelFont);

    /// <summary>Dónde está escrito el nombre de cada punto en la capa del patrón.</summary>
    private readonly Dictionary<int, (string Text, Point At)> written = [];

    private bool mouseLayerPending;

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
        AddVisualChild(patternLayer);
        AddVisualChild(mouseLayer);
    }

    /// <summary>Lo que ocupa la imagen guardada del patrón (prueba de humo): no puede ser más que lo que se ve.</summary>
    internal Rect PatternBounds => VisualTreeHelper.GetContentBounds(patternLayer);

    protected override int VisualChildrenCount => 2;

    protected override Visual GetVisualChild(int index) => index switch
    {
        0 => patternLayer,
        1 => mouseLayer,
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    /// <summary>Vuelve a pintar solo lo que sigue al ratón, una vez por fotograma aunque el ratón avise varias.</summary>
    private void InvalidateMouseLayer()
    {
        if (mouseLayerPending) return;
        mouseLayerPending = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
        {
            if (mouseLayerPending) DrawMouseLayer();
        });
    }

    public ViewTransform View { get; } = new();
    public Editor? Editor { get; set; }
    public ITool? Tool { get; set; }

    public bool ShowGrid { get; set; } = true;
    public double GridStepMm { get; set; } = 10;

    /// <summary>Regla en los bordes (0.49).</summary>
    public bool ShowRulers { get; set; }

    /// <summary>Lo que ocupa la regla en cada borde (píxeles).</summary>
    public const double RulerPx = 20;

    private Brush RulerBack = null!, RulerText = null!;
    private Pen RulerPen = null!, RulerEdge = null!, RulerMouse = null!;
    private Vec2? mouseAt;
    public bool ShowPointNames { get; set; } = true;

    /// <summary>Dibujar todas las tallas superpuestas (nido de escalado).</summary>
    public bool ShowGrading { get; set; }

    /// <summary>Qué tallas se ven y en qué punto se apila cada pieza («Qué tallas se ven», 0.36).</summary>
    public Func<SizeView> SizesShown { get; set; } = () => SizeView.All;
    /// <summary>Datos de puntos y líneas que se ven escritos («Datos en el dibujo», 0.37).</summary>
    public Func<GebeCAD.Core.Verification.InfoShow> InfoShown { get; set; } = () => GebeCAD.Core.Verification.InfoShow.None;
    /// <summary>La medida de la prenda que se señala en su tabla (0.47): sus líneas y lo que mide.</summary>
    public (IReadOnlyList<IReadOnlyList<Vec2>> Shapes, string Text)? MeasureShown { get; set; }

    // ---------- Foto debajo del patrón (0.50) ----------

    private IReadOnlyList<PhotoBackdrop> backdrops = [];
    private PatternDocument? backdropsOf;

    /// <summary>¿Hay fotos puestas en este patrón? Al abrir otro, dejan de estar.</summary>
    public bool HasBackdrops => backdrops.Count > 0 && ReferenceEquals(backdropsOf, Editor?.Document);

    public bool ShowBackdrops { get; set; } = true;

    public void AddBackdrops(IReadOnlyList<PhotoBackdrop> more)
    {
        backdrops = HasBackdrops ? [.. backdrops, .. more] : more;
        (backdropsOf, ShowBackdrops) = (Editor?.Document, true);
        InvalidateVisual();
    }

    private void DrawBackdrops(DrawingContext dc)
    {
        if (!HasBackdrops)
        {
            (backdrops, backdropsOf) = ([], null);
            return;
        }
        if (!ShowBackdrops) return;
        // Clara: lo que manda es el dibujo.
        dc.PushOpacity(0.62);
        foreach (var photo in backdrops) photo.Draw(dc, View);
        dc.Pop();
    }

    public Func<int, int?> StackPointOf { get; set; } = _ => null;

    /// <summary>El color con que se dibuja una talla (la base no tiene: va con el de las líneas).</summary>
    internal static Brush SizeBrush(int size, int baseIndex) => Inks.SizeBrush(size, baseIndex);

    /// <summary>Con qué se rellenan las piezas (0.54).</summary>
    public GebeCAD.Core.Ui.PieceFillMode FillMode { get; set; }

    /// <summary>El relleno de esa pieza, en claro para que se lean las líneas; la elegida, algo más.</summary>
    private Brush? FillOf(PatternDocument doc, PieceEntity piece, bool selected) => GebeCAD.Core.Ui.PieceColors.FillOf(doc, piece, FillMode) is { } hex
        ? Inks.BrushOf(Inks.Parse(hex) with { A = (byte)(selected ? 0x58 : 0x38) }) : null;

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
        var drawn = Editor?.Document is not { } all ? null : all.OthersHidden ? BoundsOf(all.FocusPieces) : all.Bounds();
        if (HasBackdrops && ShowBackdrops && Editor!.Document is { OthersHidden: false })
            foreach (var at in backdrops.SelectMany(b => new[] { b.Min, b.Max, new Vec2(b.Min.X, b.Max.Y), new Vec2(b.Max.X, b.Min.Y) }.Select(b.Move.Apply)))
                drawn = drawn is { } d ? (new Vec2(Math.Min(d.Min.X, at.X), Math.Min(d.Min.Y, at.Y)), new Vec2(Math.Max(d.Max.X, at.X), Math.Max(d.Max.Y, at.Y))) : (at, at);
        if (drawn is not { } bounds)
        {
            ResetView();
            return;
        }
        // Lo plegado (0.38) puede salirse por el otro lado.
        var (min, max) = bounds;
        foreach (var at in Editor!.Document.PiecesInUse.Select(Editor.Folded).OfType<GebeCAD.Core.Construction.FoldedView>().SelectMany(f => f.Panels).SelectMany(p => p.Seen))
            (min, max) = (new Vec2(Math.Min(min.X, at.X), Math.Min(min.Y, at.Y)), new Vec2(Math.Max(max.X, at.X), Math.Max(max.Y, at.Y)));
        View.FitTo(min, max, Math.Max(ActualWidth, 1), Math.Max(ActualHeight, 1), ViewMargin);
        AfterViewChange();
    }

    /// <summary>Lo que ocupan esas piezas, con su margen de costura.</summary>
    private (Vec2 Min, Vec2 Max)? BoundsOf(IReadOnlyList<int> pieceIds)
    {
        var doc = Editor!.Document;
        var all = new List<Vec2>();
        foreach (var piece in pieceIds.Select(doc.FindPiece).OfType<PieceEntity>())
            try
            {
                all.AddRange(Editor.Folded(piece) is { } seen ? seen.Panels.SelectMany(p => p.Seen) : doc.PieceCutLine(piece).Concat(doc.OtherHalf(piece)));
            }
            catch (ArgumentException)
            {
                all.AddRange(doc.PieceSewLine(piece));
            }
        return all.Count == 0 ? null : (new Vec2(all.Min(p => p.X), all.Min(p => p.Y)), new Vec2(all.Max(p => p.X), all.Max(p => p.Y)));
    }

    /// <summary>Encuadra unas piezas (0.48).</summary>
    public void FitTo(IReadOnlyList<int> pieceIds)
    {
        if (BoundsOf(pieceIds) is not { } b) return;
        View.FitTo(b.Min, b.Max, Math.Max(ActualWidth, 1), Math.Max(ActualHeight, 1), ViewMargin);
        AfterViewChange();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(IntPtr dc, int index);

    /// <summary>Tamaño real (0.48), con los milímetros que Windows dice que mide la pantalla. Si no lo sabe o no tiene sentido, 96 puntos por pulgada.</summary>
    public void ZoomReal()
    {
        const int widthMm = 4, widthPixels = 118;
        var screen = GetDC(IntPtr.Zero);
        var (mm, pixels) = (GetDeviceCaps(screen, widthMm), GetDeviceCaps(screen, widthPixels));
        _ = ReleaseDC(IntPtr.Zero, screen);
        var scale = mm > 0 ? pixels / (double)mm / VisualTreeHelper.GetDpi(this).DpiScaleX : 0;
        if (scale is < 1.5 or > 12) scale = ViewTransform.RealSizePixelsPerMm;
        View.ZoomAt(new Vec2(ActualWidth / 2, ActualHeight / 2), scale / View.PixelsPerMm);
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

    /// <summary>Todo: el patrón y lo que sigue al ratón.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        EnsurePalette();
        // El fondo, para que el lienzo reciba el ratón en todas partes.
        dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        // El patrón ya pintado se guarda como imagen: al mover el ratón no hay que volver a trazar sus líneas.
        if (patternLayer.CacheMode is not BitmapCache { } cache || cache.RenderAtScale != dpi)
            patternLayer.CacheMode = new BitmapCache(dpi) { EnableClearType = true, SnapsToDevicePixels = true };
        using (var layer = patternLayer.RenderOpen())
        {
            // Recortado a lo que se ve: de cerca, el patrón entero sería una imagen enorme (0.52.1).
            layer.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
            DrawPattern(layer, dpi);
            layer.Pop();
        }
        DrawMouseLayer();
    }

    private void DrawMouseLayer()
    {
        mouseLayerPending = false;
        EnsurePalette();
        using var dc = mouseLayer.RenderOpen();
        if (Editor is null) return;
        DrawHover(dc, Editor.Document);
        if (MeasureShown is { Shapes: { Count: > 0 } shapes } shown)
        {
            foreach (var shape in shapes) Preview.Polyline(dc, View, shape, Preview.Highlight);
            foreach (var end in shapes.SelectMany(s => new[] { s[0], s[^1] })) Preview.Marker(dc, View, end);
            Preview.LabelAt(dc, View, Polyline.AtDistance(shapes[0], Polyline.Length(shapes[0]) / 2).Point, shown.Text);
        }
        Tool?.Render(dc, View);
        Overlay?.Invoke(dc);
        if (ShowRulers) DrawRulers(dc);
    }

    /// <summary>Regla arriba y a la izquierda, en la unidad de los ajustes, con el sitio del ratón marcado en las dos.</summary>
    private void DrawRulers(DrawingContext dc)
    {
        var (w, h) = (ActualWidth, ActualHeight);
        if (w < 80 || h < 80) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var unit = Units.Current.MmPerUnit;
        dc.DrawRectangle(RulerBack, null, new Rect(0, 0, w, RulerPx));
        dc.DrawRectangle(RulerBack, null, new Rect(0, 0, RulerPx, h));
        var corner = View.ScreenToWorld(new Vec2(RulerPx, RulerPx));
        foreach (var t in RulerScale.Ticks(corner.X, View.PixelsPerMm, w - RulerPx, false, unit))
        {
            var x = Math.Round(RulerPx + t.Px) + 0.5;
            dc.DrawLine(RulerPen, new Point(x, RulerPx - TickLength(t.Level)), new Point(x, RulerPx));
            if (t.Label is { } text) TextShapes.Draw(dc, texts.Get(text, 9.5, RulerText, dpi), new Point(x + 3, 0));
        }
        foreach (var t in RulerScale.Ticks(corner.Y, View.PixelsPerMm, h - RulerPx, true, unit))
        {
            var y = Math.Round(RulerPx + t.Px) + 0.5;
            dc.DrawLine(RulerPen, new Point(RulerPx - TickLength(t.Level), y), new Point(RulerPx, y));
            if (t.Label is not { } text) continue;
            // De abajo arriba, como en un plano. El que no cabe entero por arriba no se escribe.
            var label = texts.Get(text, 9.5, RulerText, dpi);
            if (y - label.Width - 5 < RulerPx) continue;
            dc.PushTransform(new RotateTransform(-90, 0, y));
            TextShapes.Draw(dc, label, new Point(3, y));
            dc.Pop();
        }
        dc.DrawRectangle(RulerBack, null, new Rect(0, 0, RulerPx, RulerPx));
        dc.DrawLine(RulerEdge, new Point(RulerPx, RulerPx + 0.5), new Point(w, RulerPx + 0.5));
        dc.DrawLine(RulerEdge, new Point(RulerPx + 0.5, RulerPx), new Point(RulerPx + 0.5, h));
        if (mouseAt is not { } m) return;
        if (m.X > RulerPx) dc.DrawLine(RulerMouse, new Point(m.X, 0), new Point(m.X, RulerPx));
        if (m.Y > RulerPx) dc.DrawLine(RulerMouse, new Point(0, m.Y), new Point(RulerPx, m.Y));

        static double TickLength(int level) => level switch { 2 => 12, 1 => 7, _ => 4 };
    }

    /// <summary>Punto o línea bajo el ratón: resaltados, y el nombre del punto aunque los nombres estén apagados.</summary>
    private void DrawHover(DrawingContext dc, PatternDocument doc)
    {
        if (hoverPointId is null && hoverLineId is int hl && doc.FindLine(hl) is { } line) Preview.Polyline(dc, View, doc.LinePolyline(line), HoverPen);
        if (hoverPointId is not int id || doc.FindPoint(id) is not { } point) return;
        var s = View.WorldToScreen(point.Position);
        dc.DrawEllipse(null, HoverRingPen, new Point(s.X, s.Y), 8, 8);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var (text, at) = written.TryGetValue(id, out var there) ? (there.Text, (Point?)there.At) : (GroupName(doc, s), null);
        var label = texts.Get(text, 11, LabelStrongBrush, dpi);
        var place = at ?? LabelLayout.Place([new LabelLayout.Request(s, label.Width, label.Height, true)]).Select(p => new Point(p.X, p.Y)).First();
        dc.DrawRoundedRectangle(LabelBackBrush, null, new Rect(place.X - 3, place.Y - 1, label.Width + 6, label.Height + 2), 3, 3);
        TextShapes.Draw(dc, label, place);
    }

    /// <summary>Nombre de los puntos que hay en ese sitio de la pantalla (puede haber varios en el mismo lugar).</summary>
    private string GroupName(PatternDocument doc, Vec2 screen)
    {
        var hidden = doc.UntouchableGeometry().Points;
        var key = PlaceKey(screen);
        return NameOf([.. doc.Points.Where(p => !hidden.Contains(p.Id) && PlaceKey(View.WorldToScreen(p.Position)) == key)]);
    }

    private static (long, long) PlaceKey(Vec2 screen) => ((long)Math.Floor(screen.X / 2), (long)Math.Floor(screen.Y / 2));

    private static string NameOf(List<PointEntity> points) =>
        points.Count <= 3 ? string.Join(" · ", points.Select(p => p.Name)) : $"{points[0].Name} · {points[1].Name} +{points.Count - 2}";

    private void DrawPattern(DrawingContext dc, double dpi)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        written.Clear();
        dc.DrawRectangle(Background, null, new Rect(0, 0, w, h));
        DrawBackdrops(dc);
        if (ShowGrid) DrawGrid(dc, w, h);
        if (Editor is null) return;

        var doc = Editor.Document;
        if (ShowGrading) DrawGradingNest(dc, doc, dpi);
        // Las plegadas (0.38) se dibujan como se ven; donde estaba la parte plegada queda una marca muy clara, que se puede tocar.
        var folded = new Dictionary<int, GebeCAD.Core.Construction.FoldedView>();
        foreach (var piece in doc.PiecesInUse)
            if (Editor.Folded(piece) is { } seen) folded[piece.Id] = seen;
            else
            {
                if (doc.IsMirrored(piece)) DrawOtherHalf(dc, doc, piece, piece.Id == Editor.SelectedPieceId);
                DrawPiece(dc, piece, piece.Id == Editor.SelectedPieceId, dpi);
            }
        var flat = LinesOf(doc.PiecesInUse.Where(p => folded.ContainsKey(p.Id)));
        flat.ExceptWith(LinesOf(doc.PiecesInUse.Where(p => !folded.ContainsKey(p.Id))));
        var away = folded.Values.SelectMany(f => f.Points.Keys).ToHashSet();
        // Lo que solo es de piezas guardadas aparte («Enviar al menú») no se dibuja.
        var hiddenLines = doc.HiddenGeometry().Lines;
        // Las piezas en las que no se trabaja (0.48) se ven en claro, sin puntos ni marcas.
        var (offLines, hiddenPoints) = doc.UntouchableGeometry();

        var folds = doc.Pieces.SelectMany(p => p.Internals).Where(i => i.Fold).Select(i => i.LineId)
            .Concat(doc.PiecesInUse.Where(doc.IsMirrored).SelectMany(p => doc.MirrorEdges(p).Select(i => p.Edges[i].LineId))).ToHashSet();
        // El contorno de las piezas, más grueso (como en el rediseño); el de la pieza elegida, algo más.
        var contour = doc.PiecesInUse.SelectMany(p => p.Edges).Select(e => e.LineId).Concat(doc.PiecesInUse.SelectMany(doc.WholeHolesOf).SelectMany(h => h.LineIds)).ToHashSet();
        var selectedContour = Editor.SelectedPieceId is int sp && doc.FindPiece(sp) is { } spc ? spc.Edges.Select(e => e.LineId).ToHashSet() : [];
        foreach (var l in doc.Lines.Where(l => !hiddenLines.Contains(l.Id)))
            Preview.Polyline(dc, View, doc.LinePolyline(l), !offLines.Contains(l.Id) && (l.Id == Editor.SelectedLineId || Editor.SelectedLines.Contains(l.Id)) ? SelectedPen
                : offLines.Contains(l.Id) || flat.Contains(l.Id) ? FlatPen : folds.Contains(l.Id) ? FoldPen : selectedContour.Contains(l.Id) ? CutPenSelected : contour.Contains(l.Id) ? CutPen : LinePen);
        foreach (var (id, seen) in folded)
        {
            FoldDrawing.Draw(dc, View, seen, new FoldPens(id == Editor.SelectedPieceId ? CutPenSelected : CutPen, SewPen, LinePen, FoldPen, PleatPen, NotchPen, GrainPen, CreasePen, FoldPaper));
            foreach (var at in seen.Points.Values)
            {
                var s = View.WorldToScreen(at);
                dc.DrawEllipse(PointFill, null, new Point(s.X, s.Y), 2.5, 2.5);
            }
            var name = texts.Get($"{doc.FindPiece(id)!.Name} · plegada", 13, PieceLabelBrush, dpi);
            var middle = View.WorldToScreen(Polygon.Centroid(seen.Panels[0].Loop));
            TextShapes.Draw(dc, name, new Point(middle.X - name.Width / 2, middle.Y - name.Height / 2));
        }
        for (var i = 0; i < doc.Dimensions.Count; i++) DrawDimension(dc, doc, doc.Dimensions[i], Editor.SelectedDimensions.Contains(i), dpi);
        var showLabels = ShowPointNames && View.PixelsPerMm >= MinPixelsPerMmForLabels;

        // Puntos: primero los marcadores; después una sola etiqueta por sitio, aunque haya varios
        // puntos en el mismo lugar, y colocadas para que no se pisen (si no caben, se ocultan;
        // el punto seleccionado o bajo el cursor siempre muestra su nombre).
        var groups = new List<(Vec2 Screen, List<GebeCAD.Core.Model.PointEntity> Points)>();
        var groupAt = new Dictionary<(long, long), int>();
        var visible = new Rect(-40, -40, w + 80, h + 80);
        var marked = doc.MarkedPoints.ToHashSet();
        foreach (var p in doc.Points)
        {
            if (hiddenPoints.Contains(p.Id)) continue;
            var s = View.WorldToScreen(p.Position);
            if (!visible.Contains(s.X, s.Y)) continue;
            var selected = p.Id == Editor.SelectedPointId || Editor.SelectedPoints.Contains(p.Id);
            if (away.Contains(p.Id) && !selected)
            {
                dc.DrawEllipse(FlatBrush, null, new Point(s.X, s.Y), 2.5, 2.5);
                continue;
            }
            if (marked.Contains(p.Id))
            {
                var pen = selected ? SelectedPen : NotchPen;
                dc.DrawLine(pen, new Point(s.X - 6, s.Y - 6), new Point(s.X + 6, s.Y + 6));
                dc.DrawLine(pen, new Point(s.X - 6, s.Y + 6), new Point(s.X + 6, s.Y - 6));
            }
            else dc.DrawEllipse(selected ? SelectedPointFill : PointFill, selected ? SelectedPen : PointPen, new Point(s.X, s.Y), selected ? 4.5 : 3.5, selected ? 4.5 : 3.5);
            var key = PlaceKey(s);
            if (groupAt.TryGetValue(key, out var g)) groups[g].Points.Add(p);
            else
            {
                groupAt[key] = groups.Count;
                groups.Add((s, [p]));
            }
        }
        var labels = new List<(TextShape Shape, string Text, List<GebeCAD.Core.Model.PointEntity>? Points)>();
        var requests = new List<LabelLayout.Request>();
        // Los puntos que salen solos de pliegues e hilvanes no se rotulan (solo si se eligen o se pasa por encima).
        var quiet = doc.QuietPointIds();
        foreach (var (s, pts) in groups)
        {
            var important = pts.Any(p => p.Id == Editor.SelectedPointId);
            if (!showLabels && !important) continue;
            if (!important && pts.All(p => quiet.Contains(p.Id))) continue;
            var text = NameOf(pts);
            var label = texts.Get(text, 11, important ? LabelStrongBrush : LabelBrush, dpi);
            labels.Add((label, text, pts));
            requests.Add(new LabelLayout.Request(s, label.Width, label.Height, important));
        }
        foreach (var (at, text) in GebeCAD.Core.Verification.InfoLabels.Of(doc, InfoShown()))
        {
            var s = View.WorldToScreen(at);
            if (!visible.Contains(s.X, s.Y)) continue;
            var label = texts.Get(text, 11, LabelStrongBrush, dpi);
            labels.Add((label, text, null));
            requests.Add(new LabelLayout.Request(s, label.Width, label.Height, true));
        }
        foreach (var placed in LabelLayout.Place(requests))
        {
            dc.DrawRoundedRectangle(LabelBackBrush, null, new Rect(placed.X - 3, placed.Y - 1, placed.Width + 6, placed.Height + 2), 3, 3);
            var (shape, text, points) = labels[placed.Index];
            var at = new Point(placed.X, placed.Y);
            TextShapes.Draw(dc, shape, at);
            foreach (var p in points ?? []) written[p.Id] = (text, at);
        }
    }

    private static HashSet<int> LinesOf(IEnumerable<PieceEntity> pieces) =>
        pieces.SelectMany(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId))).ToHashSet();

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
        var label = texts.Get(text, 12, broken ? BrokenDimensionBrush : DimensionBrush, dpi);
        var mid = (a + b) * 0.5;
        var at = new Point(mid.X - label.Width / 2, mid.Y - label.Height - 4);
        dc.DrawRoundedRectangle(LabelBackBrush, null, new Rect(at.X - 3, at.Y - 1, label.Width + 6, label.Height + 2), 3, 3);
        TextShapes.Draw(dc, label, at);
    }

    /// <summary>
    /// La otra mitad de una pieza simétrica (0.49): la misma, reflejada y en claro, con lo que lleva por dentro. No se toca: se trabaja en la dibujada. En
    /// el lomo, la marca de siempre: una línea con dos flechas que lo señalan.
    /// </summary>
    private void DrawOtherHalf(DrawingContext dc, PatternDocument doc, PieceEntity piece, bool selected)
    {
        if (doc.MirrorMap(piece) is not { } map || doc.MirrorAxis(piece) is not { } axis) return;
        // De la pantalla a la pantalla, pasando por el lomo.
        var (o, x, y) = (View.WorldToScreen(map.Apply(View.ScreenToWorld(Vec2.Zero))), View.WorldToScreen(map.Apply(View.ScreenToWorld(new Vec2(1, 0)))), View.WorldToScreen(map.Apply(View.ScreenToWorld(new Vec2(0, 1)))));
        dc.PushOpacity(selected ? 0.55 : 0.4);
        dc.PushTransform(new MatrixTransform(x.X - o.X, x.Y - o.Y, y.X - o.X, y.Y - o.Y, o.X, o.Y));
        try
        {
            var fold = doc.MirrorEdges(piece);
            var cut = ScreenPath.Of(piece.Style.Hidden ? doc.PieceSewLine(piece) : doc.PieceCutLine(piece), View);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(P(cut[0]), true, true);
                for (var i = 1; i < cut.Count; i++) ctx.LineTo(P(cut[i]), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(FillOf(doc, piece, selected), SewPen, WithoutHoles(g, doc.WholeHolesOf(piece)));
            for (var i = 0; i < piece.Edges.Count; i++)
                if (!fold.Contains(i) && doc.FindLine(piece.Edges[i].LineId) is { } edge) Preview.Polyline(dc, View, doc.LinePolyline(edge), CutPen);
            var pleats = piece.Pleats.SelectMany(p => p.LineIds).ToHashSet();
            foreach (var inner in piece.Internals.Where(i => !piece.Style.OneSide.Contains(i.LineId)))
                if (doc.FindLine(inner.LineId) is { } line) Preview.Polyline(dc, View, doc.LinePolyline(line), pleats.Contains(line.Id) ? PleatPen : LinePen);
            foreach (var notch in piece.Notches)
                foreach (var line in doc.NotchLines(piece, notch)) Preview.Polyline(dc, View, line, Inks.NotchPen(notch.Type, NotchPen));
            foreach (var drill in piece.Drills) DrawDrill(dc, View, drill.Position, drill.DiameterMm, NotchPen);
        }
        catch (ArgumentException)
        {
            // Mientras el contorno no cierra no hay nada que reflejar.
        }
        dc.Pop();
        dc.Pop();

        var (a, b) = (View.WorldToScreen(axis.A), View.WorldToScreen(axis.B));
        var length = a.DistanceTo(b);
        if (length < 110) return;
        var u = (b - a) * (1 / length);
        var n = new Vec2(-u.Y, u.X);
        // La marca va hacia dentro de la mitad dibujada.
        if ((View.WorldToScreen(Polygon.Centroid(doc.PieceSewLine(piece))) - a).Dot(n) < 0) n *= -1;
        // Donde no se monte en la línea de hilo.
        var arm = Math.Min(length * 0.14, 60);
        var (g0, g1) = (View.WorldToScreen(piece.GrainStart), View.WorldToScreen(piece.GrainEnd));
        var mid = new[] { 0.5, 0.82, 0.18 }.Select(t => a + (b - a) * t).MaxBy(m => Math.Min(24, Enumerable.Range(0, 9).Min(i => Polyline.Closest([g0, g1], m + n * 12 + u * (arm * (i - 4) / 4)).Distance)));
        var (from, to) = (mid - u * arm, mid + u * arm);
        dc.DrawLine(GrainPen, P(from + n * 16), P(to + n * 16));
        foreach (var end in new[] { from, to })
        {
            dc.DrawLine(GrainPen, P(end + n * 16), P(end + n * 2));
            dc.DrawLine(GrainPen, P(end + n * 2), P(end + n * 9 + u * 4));
            dc.DrawLine(GrainPen, P(end + n * 2), P(end + n * 9 - u * 4));
        }
    }

    /// <summary>La pieza sin sus huecos (0.54): por ellos se ve la mesa.</summary>
    private Geometry WithoutHoles(Geometry whole, IReadOnlyList<Hole> holes)
    {
        foreach (var hole in holes)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(P(View.WorldToScreen(hole.Cut[0])), true, true);
                for (var i = 1; i < hole.Cut.Count; i++) ctx.LineTo(P(View.WorldToScreen(hole.Cut[i])), true, false);
            }
            g.Freeze();
            whole = Geometry.Combine(whole, g, GeometryCombineMode.Exclude, null);
        }
        return whole;
    }

    private void DrawPiece(DrawingContext dc, GebeCAD.Core.Model.PieceEntity piece, bool selected, double dpi)
    {
        var doc = Editor!.Document;
        IReadOnlyList<Vec2> cut, sew;
        try
        {
            cut = doc.PieceCutLine(piece);
            sew = doc.PieceSewLine(piece);
            if (piece.Style.Hidden) cut = sew;
        }
        catch (ArgumentException)
        {
            return;
        }

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            var path = ScreenPath.Of(cut, View);
            ctx.BeginFigure(P(path[0]), true, true);
            for (var i = 1; i < path.Count; i++) ctx.LineTo(P(path[i]), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(FillOf(doc, piece, selected), SewPen, WithoutHoles(g, doc.WholeHolesOf(piece)));
        if (selected && !piece.Style.Hidden) DrawSeamCallout(dc, piece, sew, dpi);

        foreach (var notch in piece.Notches)
        {
            foreach (var line in doc.NotchLines(piece, notch)) Preview.Polyline(dc, View, line, Inks.NotchPen(notch.Type, NotchPen));
        }

        if (!piece.Style.Hidden)
            foreach (var notch in doc.CornerNotches(piece))
                foreach (var line in notch.Lines) Preview.Polyline(dc, View, line, NotchPen);

        DrawGrain(dc, View.WorldToScreen(piece.GrainStart), View.WorldToScreen(piece.GrainEnd), dpi);
        var grains = doc.GradeLinesOf(piece);
        for (var i = 0; i < grains.Count; i++)
            DrawGrain(dc, View.WorldToScreen(doc.FindPoint(grains[i].StartPointId)!.Position), View.WorldToScreen(doc.FindPoint(grains[i].EndPointId)!.Position), dpi, $"HILO {i + 1}");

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
                if (doc.FindLine(m.LineId) is { } line)
                {
                    var points = doc.LinePolyline(line);
                    Preview.Polyline(dc, View, points, MatchPen);
                    if (m.Number == 0) continue;
                    var middle = View.WorldToScreen(points.Count == 2 ? (points[0] + points[1]) * 0.5 : points[points.Count / 2]);
                    var number = texts.Get(m.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), 12, MatchPen.Brush, dpi);
                    TextShapes.Draw(dc, number, new Point(middle.X + 6, middle.Y - number.Height - 2));
                }
        foreach (var note in piece.Annotations) DrawAnnotation(dc, View, doc.AnnotationText(piece, note), note, PieceLabelBrush, dpi);
        foreach (var text in GebeCAD.Core.Construction.LineTexts.Of(piece)) TextOnLineTool.Draw(dc, View, doc, piece, text, PieceLabelBrush, dpi);

        // Con textos propios, el nombre automático sobra (y se montaría encima). La nota de un fruncido no cuenta.
        if (doc.IsAnchored(piece.Id)) DrawAnchor(dc, View.WorldToScreen(Polygon.Centroid(sew)));
        if (!piece.ShowsAutoName) return;
        // Con huecos dentro, el nombre va donde más tela hay.
        var holes = doc.WholeHolesOf(piece);
        var c = View.WorldToScreen(holes.Count == 0 ? Polygon.Centroid(sew) : GebeCAD.Core.View.PieceLabel.Roomiest(sew, [.. holes.Select(h => h.Sew)]));
        var label = texts.Get(piece.Name, 13, PieceLabelBrush, dpi);
        // Con modelo, debajo del nombre: «Cortar 2 (par) · Principal» (0.19).
        var cutText = GebeCAD.Core.Production.Cutting.Label(doc, piece);
        var cutLabel = cutText is null ? null : texts.Get(cutText, 11, PieceLabelBrush, dpi);
        // 0.26: el nombre se aparta de la línea de hilo (antes se montaba sobre la flecha y «HILO»).
        var width = Math.Max(label.Width, cutLabel?.Width ?? 0);
        var height = label.Height + (cutLabel?.Height ?? 0);
        var at = GebeCAD.Core.View.PieceLabel.Place(c, View.WorldToScreen(piece.GrainStart), View.WorldToScreen(piece.GrainEnd), width, height);
        if (piece.Internals.Count is > 0 and <= 30)
            at = GebeCAD.Core.View.PieceLabel.Avoid(at, width, height, [.. piece.Internals.Select(i => doc.FindLine(i.LineId)).OfType<LineEntity>().Select(l => ScreenPath.Of(doc.LinePolyline(l), View))]);
        var mid = at.X + width / 2;
        TextShapes.Draw(dc, label, new Point(mid - label.Width / 2, at.Y));
        if (cutLabel is not null) TextShapes.Draw(dc, cutLabel, new Point(mid - cutLabel.Width / 2, at.Y + label.Height));
    }

    /// <summary>Pieza anclada (0.35): un ancla junto a su centro.</summary>
    private void DrawAnchor(DrawingContext dc, Vec2 center)
    {
        if (TryFindResource("IconAnchorPiece") is not Geometry icon) return;
        dc.PushTransform(new TranslateTransform(center.X - 32, center.Y + 26));
        dc.DrawGeometry(null, new Pen(PieceLabelBrush, 1.8), icon);
        dc.Pop();
    }

    private void DrawGradingNest(DrawingContext dc, GebeCAD.Core.Model.PatternDocument doc, double dpi)
    {
        var sizes = doc.Sizes;
        Inks.SizeNames = sizes.Names;
        var visible = SizesShown().Visible(doc).Append(sizes.BaseIndex).ToHashSet();
        // Abajo a la izquierda: arriba la tapaba la ayuda de la herramienta.
        var legendY = Math.Max(12.0, ActualHeight - 12 - 20 * visible.Count);
        for (var k = 0; k < sizes.Count; k++)
        {
            var isBase = k == sizes.BaseIndex;
            var swatch = isBase ? BaseSizeBrush : Inks.SizeBrush(k, sizes.BaseIndex);
            if (!visible.Contains(k)) continue;
            if (!isBase)
            {
                var pen = Inks.SizePen(k, sizes.BaseIndex);
                var sized = doc.ForSize(k);
                var sizedHidden = sized.UntouchableGeometry().Lines;
                // Piezas apiladas en un punto: sus líneas y su corte, desplazados para que ese punto coincida.
                var shifts = new Dictionary<int, Affine2>();
                foreach (var piece in sized.PiecesInUse)
                    if (SizeView.StackPoint(doc, piece, StackPointOf(piece.Id)) is int stack)
                        foreach (var line in piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId))) shifts[line] = SizeView.StackMap(doc, piece, stack, k);
                IReadOnlyList<Vec2> Moved(IReadOnlyList<Vec2> points, Affine2 by) => by == Affine2.Identity ? points : [.. points.Select(by.Apply)];
                // Las plegadas, plegadas también en cada talla.
                var folded = sized.PiecesInUse.Select(p => (Piece: p, Seen: GebeCAD.Core.Construction.FoldedView.Of(sized, p))).Where(f => f.Seen is not null).ToDictionary(f => f.Piece.Id, f => f.Seen!);
                var foldedLines = LinesOf(sized.PiecesInUse.Where(p => folded.ContainsKey(p.Id)));
                foreach (var l in sized.Lines.Where(l => !sizedHidden.Contains(l.Id) && !foldedLines.Contains(l.Id))) Preview.Polyline(dc, View, Moved(sized.LinePolyline(l), shifts.GetValueOrDefault(l.Id, Affine2.Identity)), pen);
                foreach (var piece in sized.PiecesInUse)
                {
                    var by = SizeView.StackPoint(doc, piece, StackPointOf(piece.Id)) is int fixedAt ? SizeView.StackMap(doc, piece, fixedAt, k) : Affine2.Identity;
                    if (folded.TryGetValue(piece.Id, out var seen))
                    {
                        foreach (var line in seen.Lines.Where(x => x.Part is not (GebeCAD.Core.Construction.FoldedPart.Notch or GebeCAD.Core.Construction.FoldedPart.Grain)))
                            Preview.Polyline(dc, View, Moved(line.Points, by), pen);
                        continue;
                    }
                    try
                    {
                        var cut = sized.PieceCutLine(piece);
                        Preview.Polyline(dc, View, Moved([.. cut, cut[0]], by), pen);
                        foreach (var hole in sized.WholeHolesOf(piece).Where(h => !ReferenceEquals(h.Cut, h.Sew))) Preview.Polyline(dc, View, Moved([.. hole.Cut, hole.Cut[0]], by), pen);
                        if (sized.MirrorMap(piece) is { } map)
                        {
                            Preview.Polyline(dc, View, Moved([.. cut.Select(map.Apply), map.Apply(cut[0])], by), pen);
                            foreach (var l in piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId).Except(piece.Style.OneSide)))
                                if (sized.FindLine(l) is { } line) Preview.Polyline(dc, View, Moved([.. sized.LinePolyline(line).Select(map.Apply)], by), pen);
                        }
                        foreach (var drill in piece.Drills.Where(x => x.Grade is not null)) DrawDrill(dc, View, by.Apply(drill.Position), drill.DiameterMm, pen);
                    }
                    catch (ArgumentException)
                    {
                    }
                }
            }

            var left = ShowRulers ? RulerPx + 10 : 12;
            dc.DrawRoundedRectangle(swatch, null, new Rect(left, legendY + 3, 12, 12), 3, 3);
            var text = texts.Get(isBase ? $"{sizes.Names[k]} (base)" : sizes.Names[k], 12, swatch, dpi);
            TextShapes.Draw(dc, text, new Point(left + 18, legendY));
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
    private void DrawDartPress(DrawingContext dc, Vec2 apex, Vec2 mouthCenter, Vec2 pressedMouth)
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

    private void DrawGrain(DrawingContext dc, Vec2 a, Vec2 b, double dpi, string text = "HILO")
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
        // «HILO» a lo largo de la línea, al lado, leyéndose de abajo arriba.
        if (len < 50) return;
        var label = texts.Get(text, 11, GrainBrush, dpi);
        var angle = Math.Atan2(d.Y, d.X) * 180 / Math.PI;
        if (angle > 90) angle -= 180;
        else if (angle < -90) angle += 180;
        var mid = (a + b) * 0.5;
        var side = GebeCAD.Core.View.PieceLabel.GrainTextSide(a, b);
        var at = mid + side * 12;
        dc.PushTransform(new RotateTransform(angle, at.X, at.Y));
        TextShapes.Draw(dc, label, new Point(at.X - label.Width / 2, at.Y - label.Height / 2));
        dc.Pop();
    }

    /// <summary>
    /// Pieza elegida: rótulo «Margen: 1,00 cm» con su flecha en el tramo de más a la derecha (rediseño 0.25).
    /// </summary>
    private void DrawSeamCallout(DrawingContext dc, GebeCAD.Core.Model.PieceEntity piece, IReadOnlyList<Vec2> sew, double dpi)
    {
        var doc = Editor!.Document;
        IReadOnlyList<IReadOnlyList<Vec2>> polys;
        try
        {
            polys = doc.PieceEdgePolylines(piece);
        }
        catch (ArgumentException)
        {
            return;
        }
        var best = -1;
        var bestX = double.MinValue;
        for (var i = 0; i < polys.Count; i++)
        {
            if (piece.SeamMm[i] <= 0 || polys[i].Count < 2) continue;
            var m = Polyline.AtDistance(polys[i], Polyline.Length(polys[i]) / 2).Point;
            if (m.X > bestX)
            {
                bestX = m.X;
                best = i;
            }
        }
        if (best < 0) return;
        var (mid, tangent) = Polyline.AtDistance(polys[best], Polyline.Length(polys[best]) / 2);
        var t = tangent.Normalized();
        var normal = new Vec2(-t.Y, t.X);
        if (normal.Dot(mid - Polygon.Centroid(sew)) < 0) normal = normal * -1;
        var inner = View.WorldToScreen(mid);
        var outer = View.WorldToScreen(mid + normal * doc.SeamAt(piece, best, 0.5));
        var dir = outer - inner;
        if (dir.Length < 0.5) return;
        var u = dir * (1 / dir.Length);
        var labelAt = outer + u * 26;
        // Flecha del rótulo al corte y la medida entre costura y corte.
        dc.DrawLine(DimensionPen, P(labelAt), P(outer));
        var nn = new Vec2(-u.Y, u.X);
        dc.DrawLine(DimensionPen, P(outer), P(outer + u * 5 + nn * 3));
        dc.DrawLine(DimensionPen, P(outer), P(outer + u * 5 - nn * 3));
        var text = texts.Get($"Margen: {Units.Format(doc.SeamAt(piece, best, 0.5))} {Units.Symbol}", 12, DimensionBrush, dpi);
        var x = u.X >= 0 ? labelAt.X + 4 : labelAt.X - text.Width - 4;
        x = Math.Clamp(x, 4, Math.Max(4, ActualWidth - text.Width - 8)); // que no se salga del lienzo
        var y = labelAt.Y - text.Height / 2;
        dc.DrawRoundedRectangle(LabelBackBrush, null, new Rect(x - 3, y - 1, text.Width + 6, text.Height + 2), 3, 3);
        TextShapes.Draw(dc, text, new Point(x, y));
    }

    private void DrawGrid(DrawingContext dc, double w, double h)
    {
        var min = View.ScreenToWorld(new Vec2(0, h));
        var max = View.ScreenToWorld(new Vec2(w, 0));
        DrawGridLevel(dc, GridStepMm, MinorPen, min, max, w, h);
        DrawGridLevel(dc, GridStepMm * 10, MajorPen, min, max, w, h);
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

    /// <summary>Clic derecho en el lienzo: abrir su menú (0.28).</summary>
    public event Action<Vec2, Vec2>? MenuRequested;

    /// <summary>
    /// Cambia el sitio de un clic antes de dárselo a la herramienta (punto medio, cruce…), o se lo queda (null).
    /// </summary>
    public Func<Vec2, Vec2, (Vec2 Screen, Vec2 World)?>? ClickFilter { get; set; }

    /// <summary>Lo mismo para el movimiento, para que la vista previa salga donde irá el clic.</summary>
    public Func<Vec2, Vec2, (Vec2 Screen, Vec2 World)>? MoveFilter { get; set; }

    /// <summary>Dibujo por encima de todo (flechas de la caja de datos, marcas para situar un punto).</summary>
    public Action<DrawingContext>? Overlay { get; set; }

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
        if (e.ChangedButton == MouseButton.Left)
        {
            pressedAt = e.Timestamp;
            LeftPressed(V(pos), e.ClickCount);
        }
        else if (e.ChangedButton == MouseButton.Right) Dispatch(chord.RightDown(V(pos)));
        else return;
        if (!chord.IsIdle) CaptureMouse();
        e.Handled = true;
    }

    /// <summary>Cuándo se pulsó el izquierdo, según Windows: vale aunque la ventana vaya con retraso.</summary>
    private int pressedAt;

    private Vec2 pressScreen;

    /// <summary>La herramienta y su paso en el último clic suelto.</summary>
    private (ITool? Tool, string Hint) lastClick;

    private void LeftPressed(Vec2 s, int clickCount)
    {
        pressScreen = s;
        Dispatch(chord.LeftDown(s, Clicks(clickCount)));
    }

    /// <summary>
    /// Un doble clic solo es «terminar» donde hay algo que terminar. Si cada clic hace una cosa entera (ocultar una línea, poner un punto) o
    /// sirve para arrastrar, el segundo es otro clic (0.52.2). Si la herramienta se ha quedado a medias, el segundo no cuenta: es el pulso.
    /// </summary>
    private int Clicks(int count)
    {
        var tool = Tool!;
        if (count >= 2 && !tool.UsesFinish && (tool.ActsOnPress || lastClick == (tool, tool.Hint))) return 1;
        if (count < 2) lastClick = (tool, tool.Hint);
        return count;
    }

    /// <param name="heldMs">Lo que se ha tenido pulsado.</param>
    private void LeftReleased(Vec2 s, int heldMs)
    {
        var events = chord.LeftUp(s, heldMs);
        if (pressActive && events.Count == 0)
        {
            // Herramientas de arrastre: reciben el soltar como siempre.
            pressActive = false;
            if (heldMs < MouseChord.QuickPressMs)
            {
                // Clic y salir corriendo: se ha elegido lo que había donde se pulsó, sin arrastrarlo.
                s = pressScreen;
                Tool!.OnMouseMove(s, View.ScreenToWorld(s));
            }
            Tool!.OnMouseUp(s, View.ScreenToWorld(s));
            ToolStateChanged?.Invoke();
            InvalidateVisual();
        }
        Dispatch(events);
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
        MoveTo(V(pos));
    }

    /// <summary>El ratón está en ese sitio: lo que tiene debajo, la herramienta y las coordenadas.</summary>
    private void MoveTo(Vec2 s)
    {
        var world = View.ScreenToWorld(s);
        mouseAt = s;
        if (Editor is not null)
        {
            hoverPointId = Editor.HitPoint(s, View)?.Id;
            hoverLineId = hoverPointId is null ? Editor.HitLine(s, View)?.Id : null;
        }
        ToolMove(s, world);
        CursorMoved?.Invoke(world);
        InvalidateMouseLayer();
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
        if (MoveFilter is { } filter) (screenPx, world) = filter(screenPx, world);
        Tool.OnMouseMove(screenPx, world);
    }

    /// <summary>Prueba de humo: simula que el ratón se mueve hasta ahí.</summary>
    internal void SimulateMove(Vec2 screenPx)
    {
        MoveTo(screenPx);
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
            LeftReleased(s, unchecked(e.Timestamp - pressedAt));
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
                    var at = ClickFilter is { } filter ? filter(ev.Position, world) : (ev.Position, world);
                    if (at is not { } place) break;
                    Tool.OnMouseDown(place.Screen, place.World);
                    Tool.OnMouseUp(place.Screen, place.World);
                    break;
                case MouseAction.DoubleClick:
                    if (Tool.UsesFinish) Tool.Finish();
                    break;
                case MouseAction.Finish:
                    MenuRequested?.Invoke(ev.Position, world);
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
    internal void Simulate(MouseButton button, bool down, Vec2 screenPx, int clickCount = 1, int heldMs = 1000)
    {
        if (Tool is null) return;
        chord.ActsOnPress = Tool.ActsOnPress;
        chord.DragAsTwoClicks = Tool.DragAsTwoClicks;
        switch (button, down)
        {
            case (MouseButton.Left, true): LeftPressed(screenPx, clickCount); break;
            case (MouseButton.Left, false): LeftReleased(screenPx, heldMs); break;
            case (_, true): Dispatch(chord.RightDown(screenPx)); break;
            default: Dispatch(chord.RightUp(screenPx)); break;
        }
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

    private static Pen FrozenPen(Color c, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(c), thickness);
        pen.Freeze();
        return pen;
    }
}
