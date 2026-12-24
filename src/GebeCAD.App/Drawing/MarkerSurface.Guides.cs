using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using MouseChord = GebeCAD.Core.Input.MouseChord;

namespace GebeCAD.App.Drawing;

/// <summary>Qué se lee en cada pieza de la marcada en la pantalla (0.51).</summary>
internal enum MarkerLabels { Basic, AsPaper, None }

/// <summary>Líneas de guía, medir, dar la vuelta y los rótulos de la marcada (0.51).</summary>
internal sealed partial class MarkerSurface
{
    private static readonly Color GuideColor = Color.FromRgb(0x2E, 0x72, 0xC9);
    private static readonly Pen GuidePen = FrozenPen(GuideColor, 1.6);
    private static readonly Pen GuideChosenPen = FrozenPen(GuideColor, 3);
    private static readonly Pen GuideGhostPen = DashedPen(GuideColor, 1.6);
    private static readonly Pen SpacePen = DottedPen(Color.FromRgb(0x5B, 0x66, 0x73), 1.4);
    private static readonly Pen MeasurePen = FrozenPen(Color.FromRgb(0xC2, 0x3B, 0x6B), 1.8);
    private static readonly Brush GuideBrush = Frozen(new SolidColorBrush(GuideColor));
    private static readonly Brush MeasureBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xC2, 0x3B, 0x6B)));

    /// <summary>A cuántos puntos de la pantalla se engancha o se coge una línea.</summary>
    private const double NearPx = 8;

    private static Pen DottedPen(Color c, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(c), thickness) { DashStyle = new DashStyle([1, 2.5], 0), DashCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    public MarkerLabels Labels { get; set; }

    /// <summary>Cómo se saca en papel, para leer lo mismo en la pantalla.</summary>
    public MarkerPlot Paper { get; set; } = MarkerPlot.Default;

    private (PatternDocument Doc, int Version, MarkerPlot Plot, Dictionary<MarkerInstance, string> Texts)? written;

    /// <summary>Lo que se escribirá en esa pieza en el papel. Se guarda hasta que cambia algo: mover la vista no lo rehace.</summary>
    private string OnPaper(PatternDocument doc, Placement p)
    {
        if (written is not { } w || w.Doc != doc || w.Version != doc.Version || !ReferenceEquals(w.Plot, Paper)) written = w = (doc, doc.Version, Paper, []);
        if (!w.Texts.TryGetValue(p.Instance, out var text)) w.Texts[p.Instance] = text = string.Join("\n", MarkerPlotting.LinesOf(doc, Marker, p, Paper).Select(l => l.Text));
        return text;
    }

    /// <summary>La línea de guía que se está poniendo, o null.</summary>
    public GuideKind? PlacingGuide { get; private set; }

    /// <summary>El texto que llevará.</summary>
    public string GuideText { get; set; } = "";

    /// <summary>Línea de guía elegida, o null.</summary>
    public int? SelectedGuide { get; private set; }

    public bool Measuring { get; private set; }

    /// <summary>Lo último que se ha medido.</summary>
    public (Vec2 From, Vec2 To)? Measured { get; private set; }

    /// <summary>El primer punto, al medir o al poner una línea entre dos puntos, y dónde se pulsó si aún no se ha soltado.</summary>
    private Vec2? firstPoint;
    private Point? firstPress;

    /// <summary>Línea que se está arrastrando: cómo estaba y dónde se cogió.</summary>
    private (MarkerGuide Was, Vec2 Grab)? dragged;

    private void LeaveModes()
    {
        (PlacingGuide, Measuring, Measured, firstPoint, firstPress, dragged) = (null, false, null, null, null, null);
    }

    private double NearMm => NearPx / View.PixelsPerMm;

    private Vec2 Snapped(Vec2 world) => MarkerGeometry.SnapPoint(Editor!.Document, Marker, world, NearMm);

    // ── Líneas de guía ───────────────────────────────────────────────────

    /// <summary>Empieza a poner una línea: con un clic en la tela o escribiendo la medida en el panel.</summary>
    public void StartGuide(GuideKind kind)
    {
        // Pulsar otra vez la misma orden, que está marcada, la deja.
        if (PlacingGuide == kind)
        {
            CancelHold();
            return;
        }
        chosen.Clear();
        (SelectedFlaw, SelectedGuide) = (null, null);
        CancelHold();
        (PlacingGuide, GuideText) = (kind, "");
        Changed();
    }

    /// <summary>Pone la línea. Las piezas que cruza van a la bandeja.</summary>
    public bool AddGuide(MarkerGuide guide) => PutGuide(guide, Marker, "Línea de guía");

    /// <summary>Cambia una línea de sitio o de texto.</summary>
    public bool ChangeGuide(int index, MarkerGuide guide) => PutGuide(guide, Marker with { Guides = [.. Marker.Guides.Where((_, i) => i != index)] }, "Mover línea de guía");

    private bool PutGuide(MarkerGuide guide, Marker without, string what)
    {
        try
        {
            var (now, gone) = MarkerGeometry.WithGuide(Editor!.Document, without, guide);
            chosen.Clear();
            SelectedGuide = null;
            CancelHold();
            if (!Commit(now, what)) return false;
            SelectedGuide = Marker.Guides.Count - 1;
            if (gone > 0) Done?.Invoke($"{(gone == 1 ? "1 pieza que la cruzaba ha vuelto" : $"{gone} piezas que la cruzaban han vuelto")} a la bandeja. Ponlas a un lado de la línea y arrímalas.");
            Changed();
            return true;
        }
        catch (ArgumentException e)
        {
            Report?.Invoke(e.Message);
            return false;
        }
    }

    private int? HitGuide(Vec2 at)
    {
        var length = Math.Max(MarkerGeometry.Length(Editor!.Document, Marker), 1);
        for (var i = Marker.Guides.Count - 1; i >= 0; i--)
        {
            var (a, b) = Marker.Guides[i].Ends(Marker.LayWidthMm, length);
            if (Polyline.Closest([a, b], at).Distance < NearMm) return i;
        }
        return null;
    }

    private MarkerGuide Shifted(MarkerGuide was, Vec2 by) => was.Kind switch
    {
        GuideKind.Across => was with { From = new Vec2(Math.Max(0, was.From.X + by.X), 0) },
        GuideKind.Along => was with { From = new Vec2(0, Math.Clamp(was.From.Y + by.Y, 1, Marker.LayWidthMm - 1)) },
        _ => was with { From = was.From + by, To = was.To + by },
    };

    private bool DragGuide(Point pos)
    {
        if (SelectedGuide is not int i || pressed is not { Band: false } p || i >= Marker.Guides.Count) return false;
        if (dragged is null && (pos - p.At).Length <= 4) return true;
        if (dragged is null)
        {
            dragged = (Marker.Guides[i], View.ScreenToWorld(new Vec2(p.At.X, p.At.Y)));
            // Deja de estar en lo quieto.
            InvalidateVisual();
        }
        InvalidateHand();
        return true;
    }

    private bool ReleaseGuide()
    {
        if (dragged is not { } d || SelectedGuide is not int i) return false;
        (dragged, pressed) = (null, null);
        InvalidateVisual();
        ChangeGuide(i, Shifted(d.Was, cursorWorld - d.Grab));
        return true;
    }

    private void DrawGuides(DrawingContext dc, Marker marker, double length, double dpi)
    {
        for (var i = 0; i < marker.Guides.Count; i++)
        {
            var guide = marker.Guides[i];
            var on = i == SelectedGuide;
            if (on && dragged is not null) continue;
            DrawGuide(dc, marker, guide, length, on ? GuideChosenPen : GuidePen, on ? Where(marker, guide) : null, dpi);
        }
    }

    /// <summary>La que se está arrastrando, donde va el ratón.</summary>
    private void DrawDraggedGuide(DrawingContext dc, Marker marker, double length, double dpi)
    {
        if (dragged is not { } d) return;
        var guide = Shifted(d.Was, cursorWorld - d.Grab);
        DrawGuide(dc, marker, guide, length, GuideChosenPen, Where(marker, guide), dpi);
    }

    /// <summary>Dónde está, en palabras.</summary>
    private static string Where(Marker marker, MarkerGuide g) => g.Kind switch
    {
        GuideKind.Across => $"a {Units.Format(g.From.X)} {Units.Symbol} del principio",
        GuideKind.Along => $"a {Units.Format(g.From.Y)} {Units.Symbol} de abajo y {Units.Format(marker.LayWidthMm - g.From.Y)} de arriba",
        _ => $"{Units.Format(g.From.DistanceTo(g.To))} {Units.Symbol}",
    };

    private void DrawGuide(DrawingContext dc, Marker marker, MarkerGuide guide, double length, Pen pen, string? where, double dpi)
    {
        var (a, b) = guide.Ends(marker.LayWidthMm, Math.Max(length, View.ScreenToWorld(new Vec2(ActualWidth, 0)).X));
        var (p, q) = (P(View.WorldToScreen(a)), P(View.WorldToScreen(b)));
        dc.DrawLine(pen, p, q);
        var words = string.Join(" · ", new[] { guide.Text, where }.Where(t => !string.IsNullOrEmpty(t)));
        if (words.Length == 0) return;
        var text = new FormattedText(words, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, Brushes.White, dpi);
        // La de orillo a orillo, debajo de la tela (encima se lee el largo); la que va a lo largo, sobre su principio; la otra, en medio.
        var at = guide.Kind switch
        {
            GuideKind.Across => new Point(p.X - text.Width / 2, p.Y + 8),
            GuideKind.Along => new Point(Math.Max(p.X, 0) + 12, p.Y - text.Height / 2),
            _ => new Point((p.X + q.X - text.Width) / 2, (p.Y + q.Y - text.Height) / 2),
        };
        Plate(dc, text, at, GuideBrush);
    }

    /// <summary>Un texto en su etiqueta de color, para que se lea encima de cualquier cosa.</summary>
    private static void Plate(DrawingContext dc, FormattedText text, Point at, Brush back)
    {
        dc.DrawRoundedRectangle(back, null, new Rect(at.X - 7, at.Y - 2, text.Width + 14, text.Height + 4), 4, 4);
        dc.DrawText(text, at);
    }

    // ── Medir y poner puntos ─────────────────────────────────────────────

    public void ToggleMeasure()
    {
        var on = !Measuring;
        chosen.Clear();
        (SelectedFlaw, SelectedGuide) = (null, null);
        CancelHold();
        Measuring = on;
        Changed();
    }

    /// <summary>Mide entre dos sitios de la tela, enganchándose a lo que haya cerca. La usan el ratón y la prueba de humo.</summary>
    public void MeasureBetween(Vec2 from, Vec2 to)
    {
        Measured = (Snapped(from), Snapped(to));
        firstPoint = null;
        Changed();
    }

    /// <summary>Un clic al medir o al poner una línea. Devuelve si hay que seguir al ratón.</summary>
    private bool PressPoint(Point pos, Vec2 world)
    {
        var at = Snapped(world);
        if (PlacingGuide is GuideKind.Across or GuideKind.Along)
        {
            AddGuide(new MarkerGuide(PlacingGuide.Value, at, default, GuideText));
            return false;
        }
        if (firstPoint is { } from)
        {
            Finish(from, at);
            return false;
        }
        (firstPoint, firstPress, Measured) = (at, pos, null);
        Changed();
        return true;
    }

    private void Finish(Vec2 from, Vec2 to)
    {
        (firstPoint, firstPress) = (null, null);
        if (from.DistanceTo(to) < 0.5) Changed();
        else if (PlacingGuide == GuideKind.Free) AddGuide(new MarkerGuide(GuideKind.Free, from, to, GuideText));
        else
        {
            Measured = (from, to);
            Changed();
        }
    }

    /// <summary>También vale arrastrar de un punto al otro.</summary>
    private bool ReleasePoint(int heldMs)
    {
        if (firstPress is not { } at || firstPoint is not { } from) return false;
        firstPress = null;
        if (heldMs >= MouseChord.QuickClickMs && (mouse - at).Length > 6) Finish(from, Snapped(cursorWorld));
        return true;
    }

    /// <summary>Lo que se está poniendo o midiendo, donde está el ratón.</summary>
    private void DrawModes(DrawingContext dc, PatternDocument doc, Marker marker, double dpi)
    {
        if (PlacingGuide is null && !Measuring) return;
        var at = Snapped(cursorWorld);
        var (brush, pen) = Measuring ? (MeasureBrush, MeasurePen) : (GuideBrush, GuideGhostPen);
        void Dot(Vec2 v) => dc.DrawEllipse(Brushes.White, new Pen(brush, 2), P(View.WorldToScreen(v)), 4, 4);
        if (PlacingGuide is GuideKind.Across or GuideKind.Along)
        {
            var ghost = new MarkerGuide(PlacingGuide.Value, at, default, "");
            if (ghost.Validate(marker.LayWidthMm) is null) DrawGuide(dc, marker, ghost, LengthNow(doc), GuideGhostPen, Where(marker, ghost), dpi);
            return;
        }
        var ends = firstPoint is { } from ? (from, at) : Measuring ? Measured : null;
        if (ends is { } line)
        {
            var (p, q) = (P(View.WorldToScreen(line.Item1)), P(View.WorldToScreen(line.Item2)));
            dc.DrawLine(pen, p, q);
            Dot(line.Item1);
            Dot(line.Item2);
            var text = new FormattedText($"{Units.Format(line.Item1.DistanceTo(line.Item2))} {Units.Symbol}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 13, Brushes.White, dpi);
            Plate(dc, text, new Point((p.X + q.X - text.Width) / 2, (p.Y + q.Y) / 2 - text.Height - 8), brush);
        }
        if (IsMouseOver) Dot(at);
    }

    // ── La marcada entera ────────────────────────────────────────────────

    /// <summary>Da la vuelta a toda la marcada, si la tela lo permite.</summary>
    public void TurnOver(bool ends, bool sides)
    {
        if (Marker.Placements.Count == 0)
        {
            Report?.Invoke("No hay ninguna pieza en la tela.");
            return;
        }
        held = null;
        try
        {
            var now = MarkerGeometry.Mirrored(Editor!.Document, Marker, ends, sides);
            if (Refused(Marker.Placements, now.Placements)) return;
            if (Commit(now, "Dar la vuelta a la marcada")) FitToFabric();
        }
        catch (ArgumentException e)
        {
            Report?.Invoke(e.Message);
        }
    }

    /// <summary>Hace un arreglo solo a las piezas elegidas.</summary>
    public string? Retouch(IReadOnlyDictionary<string, double> amounts)
    {
        try
        {
            var (now, all) = (Marker, Selected);
            foreach (var (name, amount) in amounts) now = MarkerGeometry.Retouched(Editor!.Document, now, all, name, amount);
            var kept = chosen.ToArray();
            if (Editor!.TryExecute(new GebeCAD.Core.Commands.SetMarkerCommand(now, "Retocar pieza")) is { } error) return error;
            Choose(kept, add: false);
            return null;
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
    }
}
