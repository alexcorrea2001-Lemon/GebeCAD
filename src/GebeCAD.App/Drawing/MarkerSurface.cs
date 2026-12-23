using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>
/// Área de la marcada: la tela, las piezas colocadas y la pieza que se lleva en la mano.
/// Clic en la bandeja para coger una pieza y clic en la tela para dejarla; clic en una pieza
/// colocada para moverla. R gira 180°, F voltea, B arrima a la izquierda, Supr devuelve a la bandeja.
/// </summary>
internal sealed class MarkerSurface : FrameworkElement
{
    // Fondo, tela y orillo: claros u oscuros según el modo (0.25). Las piezas siguen con sus colores suaves.
    private int paletteVersion = -1;
    private Brush Background = null!, FabricBrush = null!;
    private Pen SelvedgePen = null!;

    private void EnsurePalette()
    {
        if (paletteVersion == GebeCAD.App.Chrome.ThemeManager.Version) return;
        paletteVersion = GebeCAD.App.Chrome.ThemeManager.Version;
        var dark = GebeCAD.App.Chrome.ThemeManager.IsDark;
        var c = GebeCAD.App.Chrome.ThemeManager.Canvas;
        Background = GebeCAD.App.Chrome.ThemeManager.Brush(dark ? c.Background : 0xFFEEF1F4);
        FabricBrush = GebeCAD.App.Chrome.ThemeManager.Brush(dark ? 0xFF1A2740u : 0xFFFDFCF8u);
        SelvedgePen = GebeCAD.App.Chrome.ThemeManager.Pen(c.PieceLabel, 2);
    }

    private static readonly Pen GuardPen = DashedPen(Color.FromRgb(0xC2, 0x7C, 0x0E), 1.2);
    private static readonly Pen LengthPen = DashedPen(Color.FromRgb(0x1F, 0xA3, 0x9A), 1.5);
    private static readonly Pen PiecePen = FrozenPen(Color.FromRgb(0x2B, 0x33, 0x3D), 1.2);
    private static readonly Pen SelectedPen = FrozenPen(Color.FromRgb(0x1F, 0xA3, 0x9A), 2.6);
    private static readonly Brush ProblemFill = Frozen(new SolidColorBrush(Color.FromArgb(0xB0, 0xE5, 0x48, 0x4D)));
    private static readonly Brush LabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x17, 0x2C, 0x45)));
    private static readonly Typeface Font = new("Segoe UI");
    private static readonly Color[] SizeColors =
    [
        Color.FromRgb(0xBF, 0xE3, 0xDF), Color.FromRgb(0xC9, 0xDD, 0xF5), Color.FromRgb(0xE1, 0xD4, 0xF5),
        Color.FromRgb(0xF7, 0xE3, 0xB8), Color.FromRgb(0xF5, 0xCF, 0xE2), Color.FromRgb(0xD2, 0xEC, 0xC9),
    ];

    private bool initialized;
    private bool panning;
    private bool spaceDown;
    private Point lastPan;
    private Vec2 cursorWorld;

    /// <summary>Pieza en la mano: instancia, giro, volteo y, si se está moviendo, su índice en la marcada.</summary>
    private (MarkerInstance Instance, bool Rotated, bool Flipped, int? FromIndex)? held;

    public MarkerSurface()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Cursor = Cursors.Cross;
    }

    public ViewTransform View { get; } = new();
    public Editor? Editor { get; set; }

    /// <summary>Arrimar la pieza a la izquierda al dejarla.</summary>
    public bool AutoBump { get; set; } = true;

    /// <summary>Índice (en la marcada) de la pieza seleccionada, o null.</summary>
    public int? SelectedIndex { get; private set; }

    public bool IsHolding => held is not null;

    public event Action<string>? Report;
    public event Action? StateChanged;
    public event Action<Vec2>? CursorMoved;

    private Marker Marker => Editor!.Document.Marker;

    public string Hint => held is not null
        ? "Clic en la tela para dejar la pieza · R girar 180° · F voltear · Esc o clic derecho: cancelar"
        : "Elige una pieza en la bandeja (a la derecha) o haz clic en una pieza colocada para moverla. Rueda: zoom · Espacio + arrastrar: mover la vista";

    // ── Acciones ─────────────────────────────────────────────────────────

    /// <summary>Coge una pieza de la bandeja.</summary>
    public void Hold(MarkerInstance instance)
    {
        // La segunda pieza de un par sale ya volteada.
        held = (instance, false, Editor is not null && MarkerGeometry.StartsFlipped(Editor.Document, Marker, instance), null);
        SelectedIndex = null;
        Focus();
        Changed();
    }

    public void CancelHold()
    {
        held = null;
        Changed();
    }

    public void RotateSelectedOrHeld() => Transform(rotate: true);

    public void FlipSelectedOrHeld() => Transform(rotate: false);

    public void BumpSelected()
    {
        held = null;
        if (SelectedIndex is not int i || i >= Marker.Placements.Count) return;
        var bumped = MarkerGeometry.BumpLeft(Editor!.Document, Marker, Marker.Placements[i]);
        Replace(i, bumped, "Arrimar pieza");
    }

    public void ReturnSelectedToTray()
    {
        held = null;
        if (SelectedIndex is not int i || i >= Marker.Placements.Count) return;
        var list = Marker.Placements.ToList();
        list.RemoveAt(i);
        Run(new SetMarkerCommand(Marker with { Placements = list }, "Devolver a la bandeja"));
        SelectedIndex = null;
        Changed();
    }

    /// <summary>Deja la pieza en la mano en una posición (en mm); se usa con el ratón y en la prueba de humo.</summary>
    public bool DropAt(Vec2 worldCenter)
    {
        if (held is not { } h || Editor is null) return false;
        var placement = Candidate(h, worldCenter);
        if (AutoBump) placement = MarkerGeometry.BumpLeft(Editor.Document, MarkerWithout(h.FromIndex), placement);
        var list = MarkerWithout(h.FromIndex).Placements.ToList();
        list.Add(placement);
        if (!Run(new SetMarkerCommand(Marker with { Placements = list }, h.FromIndex is null ? "Colocar pieza" : "Mover pieza"))) return false;
        held = null;
        SelectedIndex = list.Count - 1;
        Changed();
        return true;
    }

    public void FitToFabric()
    {
        if (Editor is null || ActualWidth <= 0) return;
        var length = Math.Max(MarkerGeometry.Length(Editor.Document, Marker), Marker.FabricWidthMm * 0.8);
        View.FitTo(new Vec2(0, 0), new Vec2(length + 100, Marker.FabricWidthMm), ActualWidth, ActualHeight, 40);
        InvalidateVisual();
    }

    private void Transform(bool rotate)
    {
        // Lo que la tela no permite no se hace (se avisa de dónde cambiarlo).
        var o = Marker.Options;
        var turningOn = held is { } hh ? (rotate ? !hh.Rotated : !hh.Flipped)
            : SelectedIndex is int si && si < Marker.Placements.Count && (rotate ? !Marker.Placements[si].Rotated180 : !Marker.Placements[si].Flipped);
        if (turningOn && rotate && !o.Rotate180Allowed)
        {
            Report?.Invoke("Esta tela va en un sentido: girarla 180° deja el hilo al revés. Si tiene dos sentidos, márcalo en «Ajustes de la marcada».");
            return;
        }
        if (turningOn && !rotate && !o.FlipAllowed)
        {
            Report?.Invoke("Esta tela no se puede voltear. Si es igual por las dos caras, márcalo en «Ajustes de la marcada».");
            return;
        }
        if (held is { } h)
        {
            held = rotate ? h with { Rotated = !h.Rotated } : h with { Flipped = !h.Flipped };
            Changed();
            return;
        }
        if (SelectedIndex is not int i || i >= Marker.Placements.Count) return;
        var p = Marker.Placements[i];
        Replace(i, rotate ? p with { Rotated180 = !p.Rotated180 } : p with { Flipped = !p.Flipped }, rotate ? "Girar pieza" : "Voltear pieza");
    }

    private void Replace(int index, Placement placement, string description)
    {
        var list = Marker.Placements.ToList();
        list[index] = placement;
        Run(new SetMarkerCommand(Marker with { Placements = list }, description));
        Changed();
    }

    private bool Run(GebeCAD.Core.Commands.ICommand command)
    {
        if (Editor!.TryExecute(command) is { } error)
        {
            Report?.Invoke(error);
            return false;
        }
        return true;
    }

    private Marker MarkerWithout(int? index)
    {
        if (index is not int i || i >= Marker.Placements.Count) return Marker;
        var list = Marker.Placements.ToList();
        list.RemoveAt(i);
        return Marker with { Placements = list };
    }

    private Placement Candidate((MarkerInstance Instance, bool Rotated, bool Flipped, int? FromIndex) h, Vec2 center)
    {
        var shape = MarkerGeometry.InstanceShape(Editor!.Document, h.Instance);
        var size = new Vec2(shape.Max(v => v.X), shape.Max(v => v.Y));
        var offset = center - size * 0.5;
        // Que no se salga por los bordes de la tela al dejarla.
        var y = Math.Clamp(offset.Y, 0, Math.Max(0, Marker.FabricWidthMm - size.Y));
        return new Placement(h.Instance, new Vec2(Math.Max(0, offset.X), y), h.Rotated, h.Flipped);
    }

    private void Changed()
    {
        StateChanged?.Invoke();
        InvalidateVisual();
    }

    // ── Dibujo ───────────────────────────────────────────────────────────

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (!initialized && ActualWidth > 0 && ActualHeight > 0 && Editor is not null)
        {
            initialized = true;
            FitToFabric();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        EnsurePalette();
        dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Editor is null) return;
        var doc = Editor.Document;
        var marker = Marker;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var length = MarkerGeometry.Length(doc, marker);
        var fabricEnd = Math.Max(length + 200, Math.Max(View.ScreenToWorld(new Vec2(ActualWidth, 0)).X, 1000));

        var a = View.WorldToScreen(new Vec2(0, marker.FabricWidthMm));
        var b = View.WorldToScreen(new Vec2(fabricEnd, 0));
        dc.DrawRectangle(FabricBrush, null, new Rect(P(a), P(b)));
        dc.DrawLine(SelvedgePen, P(View.WorldToScreen(new Vec2(0, 0))), P(View.WorldToScreen(new Vec2(fabricEnd, 0))));
        dc.DrawLine(SelvedgePen, P(View.WorldToScreen(new Vec2(0, marker.FabricWidthMm))), P(View.WorldToScreen(new Vec2(fabricEnd, marker.FabricWidthMm))));
        dc.DrawLine(SelvedgePen, P(View.WorldToScreen(new Vec2(0, 0))), P(View.WorldToScreen(new Vec2(0, marker.FabricWidthMm))));
        // Resguardo del orillo (discontinuo) o, en tubular, los dobleces.
        var guard = marker.Options.EffectiveSelvedgeMm;
        if (guard > 0)
            foreach (var y in new[] { guard, marker.FabricWidthMm - guard })
                dc.DrawLine(GuardPen, P(View.WorldToScreen(new Vec2(0, y))), P(View.WorldToScreen(new Vec2(fabricEnd, y))));
        var edgeName = marker.Options.Tubular ? "Doblez" : "Orillo";
        foreach (var y in new[] { 0.0, marker.FabricWidthMm })
        {
            var t = new FormattedText(edgeName, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11, LabelBrush, dpi);
            var at0 = View.WorldToScreen(new Vec2(0, y));
            dc.DrawText(t, new Point(at0.X - t.Width - 6, at0.Y - t.Height / 2));
        }

        var problems = MarkerGeometry.Problems(doc, marker).ToHashSet();
        for (var i = 0; i < marker.Placements.Count; i++)
        {
            if (held is { FromIndex: int moving } && moving == i) continue;
            var p = marker.Placements[i];
            if (doc.FindPiece(p.Instance.PieceId) is not { } piece || p.Instance.SizeIndex >= doc.Sizes.Count) continue;
            var shape = MarkerGeometry.PlacedShape(doc, p);
            var fill = problems.Contains(i) ? ProblemFill : SizeBrush(p.Instance.SizeIndex);
            DrawShape(dc, shape, fill, i == SelectedIndex ? SelectedPen : PiecePen);
            DrawLabel(dc, shape, $"{piece.Name} · {doc.Sizes.Names[p.Instance.SizeIndex]}", dpi);
        }

        DrawInside(dc, Inside(doc, held?.FromIndex));

        if (length > 0)
        {
            dc.DrawLine(LengthPen, P(View.WorldToScreen(new Vec2(length, -40))), P(View.WorldToScreen(new Vec2(length, marker.FabricWidthMm + 40))));
            var label = new FormattedText($"Largo {Units.Format(length)} {Units.Symbol}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, LabelBrush, dpi);
            var at = View.WorldToScreen(new Vec2(length, marker.FabricWidthMm + 40));
            dc.DrawText(label, new Point(at.X + 6, at.Y - label.Height));
        }

        if (held is { } h)
        {
            var candidate = Candidate(h, cursorWorld);
            var shape = MarkerGeometry.PlacedShape(doc, candidate);
            var others = MarkerWithout(h.FromIndex).Placements;
            var collides = others.Any(o => doc.FindPiece(o.Instance.PieceId) is not null && o.Instance.SizeIndex < doc.Sizes.Count
                && MarkerGeometry.Overlaps(shape, MarkerGeometry.PlacedShape(doc, o)));
            DrawShape(dc, shape, collides ? ProblemFill : new SolidColorBrush(Color.FromArgb(0x90, 0x1F, 0xA3, 0x9A)), SelectedPen);
            DrawInside(dc, Split([.. InsideOf(doc, candidate)]));
        }
    }

    // ── Lo de dentro de cada pieza (0.41): hilo, líneas, piquetes y taladros ──

    private (PatternDocument Doc, int Version, int? Moving, Geometry Thin, Geometry Ink)? inside;

    /// <summary>De todas las piezas colocadas, en mm. Se guarda hasta que cambia algo: mover la vista o una pieza en la mano no lo rehace.</summary>
    private (Geometry Thin, Geometry Ink) Inside(PatternDocument doc, int? moving)
    {
        if (inside is { } known && known.Doc == doc && known.Version == doc.Version && known.Moving == moving) return (known.Thin, known.Ink);
        var paths = Marker.Placements.Where((p, i) => i != moving && doc.FindPiece(p.Instance.PieceId) is not null && p.Instance.SizeIndex < doc.Sizes.Count).SelectMany(p => InsideOf(doc, p)).ToArray();
        var made = Split(paths);
        inside = (doc, doc.Version, moving, made.Thin, made.Ink);
        return made;
    }

    private static IEnumerable<PlotPath> InsideOf(PatternDocument doc, Placement p)
    {
        var map = MarkerGeometry.PlacedMap(doc, p);
        var sized = doc.ForSize(p.Instance.SizeIndex);
        return PlotDrawing.Details(sized, sized.FindPiece(p.Instance.PieceId)!).Where(d => d.Kind != PlotKind.Sew).Select(d => d with { Points = d.Points.Select(map.Apply).ToArray() });
    }

    private static (Geometry Thin, Geometry Ink) Split(IReadOnlyList<PlotPath> paths) =>
        (PlotInk.Lines(paths.Where(d => d.Kind is PlotKind.Grain or PlotKind.Internal)), PlotInk.Lines(paths.Where(d => d.Kind is not (PlotKind.Grain or PlotKind.Internal))));

    private void DrawInside(DrawingContext dc, (Geometry Thin, Geometry Ink) lines)
    {
        var scale = View.PixelsPerMm;
        dc.PushTransform(PlotInk.Map(P(View.WorldToScreen(Vec2.Zero)), scale));
        dc.DrawGeometry(null, FrozenPen(Color.FromArgb(0x90, 0x2B, 0x33, 0x3D), 0.8 / scale), lines.Thin);
        dc.DrawGeometry(null, FrozenPen(Color.FromRgb(0x2B, 0x33, 0x3D), 1.4 / scale), lines.Ink);
        dc.Pop();
    }

    private void DrawShape(DrawingContext dc, IReadOnlyList<Vec2> shape, Brush fill, Pen pen)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(View.WorldToScreen(shape[0])), true, true);
            for (var i = 1; i < shape.Count; i++) ctx.LineTo(P(View.WorldToScreen(shape[i])), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(fill, pen, g);
    }

    private void DrawLabel(DrawingContext dc, IReadOnlyList<Vec2> shape, string text, double dpi)
    {
        var c = View.WorldToScreen(Polygon.Centroid(shape));
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11, LabelBrush, dpi);
        var w = (shape.Max(v => v.X) - shape.Min(v => v.X)) * View.PixelsPerMm;
        if (ft.Width > w - 4) return;
        dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2));
    }

    /// <summary>Color de cada talla: el mismo en la marcada y en «Imprimir y plotter».</summary>
    internal static Brush SizeBrush(int sizeIndex)
    {
        var b = new SolidColorBrush(SizeColors[sizeIndex % SizeColors.Length]);
        b.Freeze();
        return b;
    }

    // ── Ratón y teclado ──────────────────────────────────────────────────

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var pos = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && spaceDown))
        {
            panning = true;
            lastPan = pos;
            CaptureMouse();
            Cursor = Cursors.SizeAll;
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.Right)
        {
            CancelHold();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton != MouseButton.Left || Editor is null) return;
        var world = View.ScreenToWorld(new Vec2(pos.X, pos.Y));
        if (held is not null)
        {
            DropAt(world);
        }
        else
        {
            SelectedIndex = HitPlacement(world);
            if (SelectedIndex is int i)
            {
                var p = Marker.Placements[i];
                held = (p.Instance, p.Rotated180, p.Flipped, i);
                cursorWorld = world;
            }
            Changed();
        }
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
            InvalidateVisual();
            return;
        }
        cursorWorld = View.ScreenToWorld(new Vec2(pos.X, pos.Y));
        CursorMoved?.Invoke(cursorWorld);
        if (held is not null) InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (panning)
        {
            panning = false;
            ReleaseMouseCapture();
            Cursor = Cursors.Cross;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var p = e.GetPosition(this);
        View.ZoomAt(new Vec2(p.X, p.Y), e.Delta > 0 ? 1.2 : 1 / 1.2);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Space: spaceDown = true; break;
            case Key.Escape: CancelHold(); break;
            case Key.R: RotateSelectedOrHeld(); break;
            case Key.F: FlipSelectedOrHeld(); break;
            case Key.B: BumpSelected(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) spaceDown = false;
    }

    private int? HitPlacement(Vec2 world)
    {
        var doc = Editor!.Document;
        for (var i = Marker.Placements.Count - 1; i >= 0; i--)
        {
            var p = Marker.Placements[i];
            if (doc.FindPiece(p.Instance.PieceId) is null || p.Instance.SizeIndex >= doc.Sizes.Count) continue;
            if (Polygon.Contains(MarkerGeometry.PlacedShape(doc, p), world)) return i;
        }
        return null;
    }

    private static Point P(Vec2 v) => new(v.X, v.Y);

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

    private static Pen DashedPen(Color c, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(c), thickness) { DashStyle = new DashStyle([6, 4], 0) };
        pen.Freeze();
        return pen;
    }
}
