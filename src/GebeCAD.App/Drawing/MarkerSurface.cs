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
using MouseChord = GebeCAD.Core.Input.MouseChord;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>
/// Área de la marcada: la tela, las piezas colocadas, las zonas malas y lo que se lleva en la mano. Clic en la bandeja para coger una pieza y clic en la
/// tela para dejarla; las colocadas se eligen con un clic y se mueven arrastrando (0.42), y con un rectángulo se eligen varias.
/// </summary>
internal sealed partial class MarkerSurface : FrameworkElement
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
    private static readonly Pen PatternPen = FrozenPen(Color.FromArgb(0xA0, 0xC4, 0x7F, 0xA8), 1);
    private static readonly Pen FaintPen = FrozenPen(Color.FromRgb(0xA9, 0xB3, 0xB8), 1);
    private static readonly Pen MatchPen = FrozenPen(Color.FromRgb(0x7A, 0x3F, 0xB5), 2.4);
    private static readonly Pen BandPen = DashedPen(Color.FromRgb(0x1F, 0xA3, 0x9A), 1.2);
    private static readonly Pen GroupPen = DashedPen(Color.FromRgb(0x7A, 0x86, 0x94), 1);
    private static readonly Pen FlawPen = FrozenPen(Color.FromRgb(0xC2, 0x7C, 0x0E), 1);
    private static readonly Brush BandFill = Frozen(new SolidColorBrush(Color.FromArgb(0x22, 0x1F, 0xA3, 0x9A)));
    private static readonly Brush FlawFill = Frozen(new SolidColorBrush(Color.FromArgb(0x2E, 0xC2, 0x7C, 0x0E)));
    private static readonly Brush HeldFill = Frozen(new SolidColorBrush(Color.FromArgb(0x90, 0x1F, 0xA3, 0x9A)));
    private static readonly Brush ProblemFill = Frozen(new SolidColorBrush(Color.FromArgb(0xB0, 0xE5, 0x48, 0x4D)));
    private static readonly Brush LabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x17, 0x2C, 0x45)));
    private static readonly Brush LabelBack = Frozen(new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF)));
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

    /// <summary>
    /// Lo que se lleva en la mano: cómo estaba, si sale de la bandeja (entonces va centrado en el ratón) y por dónde se cogió. Con <c>Dragging</c>, se
    /// suelta al soltar el botón; si no, con otro clic.
    /// </summary>
    private sealed record Held(Placement[] Block, bool FromTray, Vec2 Grab, bool Dragging);

    /// <summary>Al cogerla o dejarla se repinta todo: deja de estar entre lo quieto, o vuelve.</summary>
    private Held? held
    {
        get => inHand;
        set
        {
            if (ReferenceEquals(inHand, value)) return;
            inHand = value;
            InvalidateVisual();
        }
    }

    private Held? inHand;

    /// <summary>Piezas elegidas. Se guardan por pieza y no por su número, que cambia al deshacer.</summary>
    private readonly HashSet<MarkerInstance> chosen = [];

    /// <summary>La primera que se eligió: con ella se alinean las demás.</summary>
    private MarkerInstance? leader;

    /// <summary>Pulsado y sin soltar: dónde, para saber si es un clic o se arrastra, y si se está marcando un rectángulo.</summary>
    private (Point At, bool Band)? pressed;

    /// <summary>Pieza en la que se ha pulsado cuando ya había varias elegidas: si no se arrastra, se queda ella sola.</summary>
    private MarkerInstance? only;

    private Point mouse;

    public MarkerSurface()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Cursor = Cursors.Arrow;
        AddVisualChild(clothLayer);
        AddVisualChild(handLayer);
    }

    public ViewTransform View { get; } = new();
    public Editor? Editor { get; set; }

    /// <summary>Arrimar la pieza a la izquierda al dejarla.</summary>
    public bool AutoBump { get; set; } = true;

    /// <summary>Girar, voltear o inclinar aunque los ajustes digan que no.</summary>
    public bool Override { get; set; }

    /// <summary>Solo las líneas de casado (0.54): las piezas quedan en un contorno fino, sin color, líneas ni letras, para encontrar la que no casa.</summary>
    public bool OnlyMarks { get; set; }

    /// <summary>Lo que mueve cada flecha del teclado (mm).</summary>
    public double StepMm { get; set; } = 5;

    /// <summary>Lo que se deja al arrimar con las flechas de la barra o del teclado numérico (mm); negativo, lo que se montan.</summary>
    public double LeaveMm { get; set; }

    /// <summary>Lo que gira «Inclinar» (grados).</summary>
    public double TiltDeg { get; set; } = 5;

    /// <summary>Marcando una zona mala con el ratón.</summary>
    public bool DrawingFlaw { get; private set; }

    /// <summary>Zona mala elegida, o null.</summary>
    public int? SelectedFlaw { get; private set; }

    /// <summary>Números (en la marcada) de las piezas elegidas, con las que van unidas.</summary>
    public IReadOnlyList<int> Selected => Editor is null ? [] : MarkerGeometry.WithGroups(Marker, Marker.Placements.Select((p, i) => (p, i)).Where(x => chosen.Contains(x.p.Instance)).Select(x => x.i));

    /// <summary>La primera pieza elegida, o null.</summary>
    public int? SelectedIndex => Selected is [var first, ..] ? first : null;

    public bool IsHolding => held is not null;

    /// <summary>Algo que no se puede hacer, o que falta.</summary>
    public event Action<string>? Report;

    /// <summary>Cómo ha quedado lo que se ha hecho.</summary>
    public event Action<string>? Done;
    public event Action? StateChanged;
    public event Action<Vec2>? CursorMoved;

    private Marker Marker => Editor!.Document.Marker;

    public string Hint => PlacingGuide is GuideKind.Free ? "Clic donde empieza la línea y clic donde acaba · Esc: dejarlo"
        : PlacingGuide is not null ? "Clic por donde quieres la línea, o escribe la medida a la derecha · Esc: dejarlo"
        : Measuring ? firstPoint is null ? "Clic en el primer punto: se engancha a las esquinas y a los bordes · Esc: dejar de medir" : "Clic en el otro punto · Esc: dejar de medir"
        : SelectedGuide is not null ? "Línea de guía elegida: arrástrala, cambia su medida a la derecha o quítala con Supr"
        : DrawingFlaw ? "Arrastra un rectángulo sobre el trozo de tela que no se puede usar · Esc: dejarlo"
        : held is { FromTray: true } ? "Clic en la tela para dejar la pieza · R media vuelta · F voltear · Esc o clic derecho: cancelar"
        : held is not null ? "Suelta la pieza donde quieras · R media vuelta · F voltear · Esc: cancelar"
        : SelectedFlaw is not null ? "Zona mala elegida: cambia sus medidas a la derecha o quítala con Supr"
        : Editor is not null && Selected.Count > 0 ? "Teclado numérico: arrimar hacia ese lado (5, centrar) · Flechas: mover poco a poco · R media vuelta · F voltear · Supr: a la bandeja"
        : "Elige una pieza de la bandeja, a la derecha, y haz clic en la tela. Las colocadas se mueven arrastrándolas; con un rectángulo se eligen varias.";

    // ── Acciones ─────────────────────────────────────────────────────────

    /// <summary>Coge una pieza de la bandeja.</summary>
    public void Hold(MarkerInstance instance)
    {
        // La segunda pieza de un par sale ya volteada.
        // Y la prenda que va al revés, con su media vuelta.
        held = new Held([new Placement(instance, Vec2.Zero, Editor is not null && MarkerGeometry.StartsRotated(Editor.Document, Marker, instance),
            Editor is not null && MarkerGeometry.StartsFlipped(Editor.Document, Marker, instance))], true, Vec2.Zero, false);
        chosen.Clear();
        (SelectedFlaw, DrawingFlaw) = (null, false);
        LeaveModes();
        Focus();
        Changed();
    }

    public void CancelHold()
    {
        held = null;
        pressed = null;
        DrawingFlaw = false;
        LeaveModes();
        Changed();
    }

    /// <summary>Al abrir otro proyecto o ver otra marcada: nada elegido ni en la mano.</summary>
    public void ResetSelection()
    {
        chosen.Clear();
        (SelectedFlaw, SelectedGuide) = (null, null);
        CancelHold();
    }

    public void SelectAll()
    {
        held = null;
        (SelectedFlaw, SelectedGuide) = (null, null);
        Choose(Marker.Placements.Select(p => p.Instance), add: false);
    }

    /// <summary>Elige esas piezas; con <paramref name="add"/>, además de las que ya lo estaban.</summary>
    public void Choose(IEnumerable<MarkerInstance> pieces, bool add)
    {
        if (!add) chosen.Clear();
        if (chosen.Count == 0 || leader is not { } first || !chosen.Contains(first)) leader = pieces.Select(p => (MarkerInstance?)p).FirstOrDefault();
        chosen.UnionWith(pieces);
        // Las unidas van siempre juntas.
        chosen.UnionWith(Selected.Select(i => Marker.Placements[i].Instance).ToArray());
        Changed();
    }

    public void RotateSelectedOrHeld() => Turn(180);

    /// <summary>Gira lo elegido o lo que se lleva en la mano (positivo = a la izquierda).</summary>
    public void Turn(double degrees) =>
        Transform(degrees == 180 ? "Media vuelta" : "Girar pieza", (doc, m, block) => MarkerGeometry.Turned(doc, m, block, degrees), (doc, m, all) => MarkerGeometry.Turned(doc, m, all, degrees));

    public void FlipSelectedOrHeld() => Transform("Voltear pieza", MarkerGeometry.Flipped, MarkerGeometry.Flipped);

    public void Straighten() => Transform("Enderezar pieza", (_, _, block) => [.. block.Select(p => p with { TiltDeg = 0 })], MarkerGeometry.Straightened);

    public void BumpSelected() => Slide(-1, 0);

    /// <summary>Arrima lo elegido hacia ese lado; con (0, 0), lo centra en su hueco.</summary>
    public void Slide(int dx, int dy)
    {
        if (!AnyChosen()) return;
        var before = Marker;
        var after = dx == 0 && dy == 0 ? MarkerGeometry.Centered(Editor!.Document, before, Selected) : MarkerGeometry.Slide(Editor!.Document, before, Selected, dx, dy, LeaveMm);
        if (Same(before, after)) Report?.Invoke(dx == 0 && dy == 0 ? "Ya está en el centro de su hueco, o está encima de otra pieza." : "Hacia ese lado ya no se puede arrimar más.");
        else Commit(after, dx == 0 && dy == 0 ? "Centrar en el hueco" : "Arrimar pieza");
    }

    private static bool Same(Marker a, Marker b)
    {
        for (var i = 0; i < a.Placements.Count; i++)
            if (a.Placements[i].Offset.DistanceTo(b.Placements[i].Offset) > 0.005) return false;
        return true;
    }

    /// <summary>Mueve lo elegido con las flechas del teclado.</summary>
    public void Nudge(int dx, int dy, bool more)
    {
        if (!AnyChosen()) return;
        var after = MarkerGeometry.Moved(Editor!.Document, Marker, Selected, new Vec2(dx, dy) * (StepMm * (more ? 10 : 1)));
        if (!Same(Marker, after)) Commit(after, "Mover pieza");
    }

    public void GroupSelected()
    {
        if (!AnyChosen()) return;
        if (Selected.Count < 2) Report?.Invoke("Elige dos piezas o más para unirlas: con un rectángulo, o con Mayús y clic.");
        else Commit(MarkerGeometry.Grouped(Marker, Selected), "Unir piezas");
    }

    /// <summary>Alinea lo elegido con la primera pieza que se eligió.</summary>
    public void Align(int dx, int dy)
    {
        if (!AnyChosen()) return;
        var all = Selected;
        Do("Alinear piezas", m => MarkerGeometry.Aligned(Editor!.Document, m, [.. all.OrderBy(i => m.Placements[i].Instance == leader ? 0 : 1)], dx, dy));
    }

    /// <summary>Elige las que quedan a la derecha de la pieza elegida.</summary>
    public void ChooseRightOf()
    {
        if (!AnyChosen()) return;
        var right = MarkerGeometry.RightOf(Editor!.Document, Marker, Selected[^1]);
        if (right.Count == 0) Report?.Invoke("A la derecha de esa pieza no hay ninguna.");
        else Choose(right.Select(i => Marker.Placements[i].Instance).ToArray(), add: false);
    }

    /// <summary>Arrima hacia el principio lo elegido o, sin nada elegido, todo, mientras la marcada se acorte.</summary>
    public void Compact()
    {
        if (Marker.Placements.Count == 0)
        {
            Report?.Invoke("No hay ninguna pieza en la tela.");
            return;
        }
        var (doc, before) = (Editor!.Document, MarkerGeometry.Length(Editor!.Document, Marker));
        var kept = chosen.ToArray();
        var which = Selected.Count > 0 ? Selected : [.. Enumerable.Range(0, Marker.Placements.Count)];
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var tight = MarkerGeometry.Compacted(doc, Marker, which);
            if (tight == Marker || !Do("Compactar", _ => tight)) Report?.Invoke("Ya no se puede apretar más sin cambiar las piezas de sitio.");
            else
            {
                Choose(kept, add: false);
                Done?.Invoke($"La marcada mide {Units.Format(MarkerGeometry.Length(doc, Marker))} {Units.Symbol}, {Units.Format(before - MarkerGeometry.Length(doc, Marker))} menos.");
            }
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    public void Repeat()
    {
        if (Do("Repetir la marcada", m => MarkerGeometry.Repeated(Editor!.Document, m))) FitToFabric();
    }

    /// <summary>Pone lo elegido en el doblez de la tela, o lo abre si ya lo estaba.</summary>
    public void FoldSelected()
    {
        if (AnyChosen()) Do("Poner en el doblez", m => MarkerGeometry.Folded(Editor!.Document, m, Selected));
    }

    public bool SplitSelected(bool across, double atMm, double seamMm)
    {
        if (SelectedIndex is not int i) return false;
        var whole = Marker.Placements[i].Instance;
        if (!Do("Partir pieza", m => MarkerGeometry.SplitPiece(Editor!.Document, m, i, across, atMm, seamMm))) return false;
        Choose(Marker.Placements.Select(p => p.Instance).Where(x => x.Part is not null && x.Whole == whole).ToArray(), add: false);
        Done?.Invoke(seamMm > 0 ? "Pieza partida. Con su costura, las dos partes ocupan más que antes: mueve la que haga falta." : "Pieza partida en dos.");
        return true;
    }

    public void JoinSelected()
    {
        if (!AnyChosen()) return;
        var whole = Marker.Placements[Selected[0]].Instance.Whole;
        if (Do("Juntar partes", m => MarkerGeometry.JoinPiece(Editor!.Document, m, Selected[0]))) Choose([whole], add: false);
    }

    /// <summary>Cambia la marcada; si no se puede, dice por qué.</summary>
    private bool Do(string what, Func<Marker, Marker> change)
    {
        held = null;
        try
        {
            return Commit(change(Marker), what);
        }
        catch (ArgumentException e)
        {
            Report?.Invoke(e.Message);
            return false;
        }
    }

    public void UngroupSelected()
    {
        if (!AnyChosen()) return;
        if (Selected.All(i => Marker.Placements[i].Group == 0)) Report?.Invoke("Lo elegido no está unido a nada.");
        else Commit(MarkerGeometry.Ungrouped(Marker, Selected), "Separar piezas");
    }

    /// <summary>Quita lo elegido: las piezas vuelven a la bandeja y la zona mala se borra.</summary>
    public void ReturnSelectedToTray()
    {
        held = null;
        if (SelectedFlaw is int f && f < Marker.Flaws.Count)
        {
            SelectedFlaw = null;
            Commit(Marker with { Flaws = [.. Marker.Flaws.Where((_, i) => i != f)] }, "Quitar zona mala");
            return;
        }
        if (SelectedGuide is int g && g < Marker.Guides.Count)
        {
            SelectedGuide = null;
            Commit(Marker with { Guides = [.. Marker.Guides.Where((_, i) => i != g)] }, "Quitar línea de guía");
            return;
        }
        var gone = Selected;
        if (gone.Count == 0) return;
        chosen.Clear();
        Commit(Marker with { Placements = [.. Marker.Placements.Where((_, i) => !gone.Contains(i))] }, "Devolver a la bandeja");
    }

    /// <summary>Baja piezas de la bandeja a la tela, detrás de lo que hay, y las deja elegidas.</summary>
    public void LayDown(IReadOnlyList<MarkerInstance> pieces)
    {
        if (pieces.Count == 0)
        {
            Report?.Invoke("No queda nada en la bandeja.");
            return;
        }
        held = null;
        if (!Commit(MarkerGeometry.LaidOut(Editor!.Document, Marker, pieces), pieces.Count == 1 ? "Bajar pieza" : "Bajar piezas")) return;
        Choose(pieces, add: false);
        FitToFabric();
    }

    public void ToggleFlaw()
    {
        var on = !DrawingFlaw;
        chosen.Clear();
        SelectedGuide = null;
        CancelHold();
        DrawingFlaw = on;
        Changed();
    }

    /// <summary>Añade una zona mala entre dos esquinas (mm), recortada a la tela. La usan el ratón y la prueba de humo.</summary>
    public bool AddFlaw(Vec2 a, Vec2 b)
    {
        var flaw = new FabricFlaw(new Vec2(Math.Max(0, Math.Min(a.X, b.X)), Math.Max(0, Math.Min(a.Y, b.Y))), new Vec2(Math.Max(a.X, b.X), Math.Min(Marker.LayWidthMm, Math.Max(a.Y, b.Y))));
        DrawingFlaw = false;
        if (flaw.Max.X - flaw.Min.X < 1 || flaw.Max.Y - flaw.Min.Y < 1)
        {
            Changed();
            return false;
        }
        chosen.Clear();
        SelectedFlaw = Marker.Flaws.Count;
        if (Commit(Marker with { Flaws = [.. Marker.Flaws, flaw] }, "Zona mala")) return true;
        SelectedFlaw = null;
        return false;
    }

    /// <summary>Deja lo que se lleva en la mano en una posición (en mm); se usa con el ratón y en la prueba de humo.</summary>
    public bool DropAt(Vec2 world)
    {
        if (held is not { } h || Editor is null) return false;
        var block = Candidate(h, world);
        var others = Others(h);
        block = AutoBump ? MarkerGeometry.SlideBlock(Editor.Document, Marker, block, others, -1, 0) : MarkerGeometry.Snapped(Editor.Document, Marker, block, others);
        var now = block.ToDictionary(p => p.Instance);
        Placement[] all = [.. Marker.Placements.Select(p => now.Remove(p.Instance, out var moved) ? moved : p), .. now.Values];
        held = null;
        if (!Commit(Marker with { Placements = all }, h.FromTray ? "Colocar pieza" : "Mover pieza")) return false;
        Choose(block.Select(p => p.Instance), add: false);
        return true;
    }

    public void FitToFabric()
    {
        if (Editor is null || ActualWidth <= 0) return;
        var length = Math.Max(MarkerGeometry.Length(Editor.Document, Marker), Marker.LayWidthMm * 0.8);
        foreach (var g in Marker.Guides.Where(g => g.Kind != GuideKind.Along)) length = Math.Max(length, Math.Max(g.From.X, g.To.X));
        // Por arriba, sitio para la tarjeta de ayuda.
        const double help = 62;
        View.FitTo(new Vec2(0, 0), new Vec2(length + 100, Marker.LayWidthMm), ActualWidth, Math.Max(ActualHeight - help, 60), 48);
        View.OffsetPx += new Vec2(0, help);
        InvalidateVisual();
    }

    private bool AnyChosen()
    {
        held = null;
        if (Selected.Count > 0) return true;
        Report?.Invoke("Elige antes una pieza: haz clic en ella, o arrastra un rectángulo para elegir varias.");
        return false;
    }

    private void Transform(string what, Func<PatternDocument, Marker, Placement[], IReadOnlyList<Placement>> hold, Func<PatternDocument, Marker, IEnumerable<int>, Marker> placed)
    {
        if (Editor is null) return;
        var doc = Editor.Document;
        if (held is { } h)
        {
            var turned = hold(doc, Marker, h.Block);
            if (Refused(h.Block, turned)) return;
            held = h with { Block = [.. turned] };
            Changed();
            return;
        }
        if (!AnyChosen()) return;
        var after = placed(doc, Marker, Selected);
        if (!Refused(Marker.Placements, after.Placements)) Commit(after, what);
    }

    /// <summary>Lo que la tela no permite no se hace, y se dice dónde cambiarlo. Se puede saltar con «Saltar los límites».</summary>
    private bool Refused(IReadOnlyList<Placement> before, IReadOnlyList<Placement> after)
    {
        if (Override) return false;
        var why = "";
        for (var i = 0; i < after.Count && why.Length == 0; i++)
        {
            var (a, b) = (before[i], after[i]);
            var permits = MarkerGeometry.PermitsOf(Marker, b.Instance.PieceId);
            var own = Marker.Limits.ContainsKey(b.Instance.PieceId) ? "Esta pieza" : "En esta tela la pieza";
            var way = MarkerGeometry.StartsRotated(Editor!.Document, Marker, b.Instance);
            if (b.Folded && b.TiltDeg != 0) why = "Una pieza puesta en el doblez no se puede inclinar.";
            else if (Math.Abs(b.TiltDeg) > permits.MaxTiltDeg + 1e-6 && Math.Abs(b.TiltDeg) > Math.Abs(a.TiltDeg) + 1e-6)
                why = permits.MaxTiltDeg == 0 ? $"{own} no se inclina, para que el hilo vaya a lo largo." : $"{own} se inclina {MarkerGeometry.Degrees(permits.MaxTiltDeg)} como mucho.";
            else if (b.Rotated180 != way && a.Rotated180 == way && !permits.HalfTurn) why = Marker.Limits.ContainsKey(b.Instance.PieceId) ? "Esta pieza no puede dar media vuelta." : "Esta tela va en un sentido: con media vuelta el hilo queda al revés.";
            else if (b.Flipped && !a.Flipped && !b.Folded && !permits.Flip) why = $"{own} no se puede voltear.";
        }
        if (why.Length == 0) return false;
        Report?.Invoke(why + " Se cambia en «Tela y permisos», o enciende «Saltar los límites».");
        return true;
    }

    private bool Commit(Marker marker, string description)
    {
        if (Editor!.TryExecute(new SetMarkerCommand(marker, description)) is { } error)
        {
            Report?.Invoke(error);
            return false;
        }
        Changed();
        return true;
    }

    private Placement[] Others(Held h) => [.. Marker.Placements.Where(p => IsValid(p) && h.Block.All(b => b.Instance != p.Instance))];

    private bool IsValid(Placement p) => Editor!.Document.ForMarkers.Exists(p.Instance);

    /// <summary>Lo que se lleva en la mano, donde caería ahora: sin salirse de la tela.</summary>
    private IReadOnlyList<Placement> Candidate(Held h, Vec2 at) => h.FromTray
        ? MarkerGeometry.CenteredAt(Editor!.Document, Marker, h.Block, at)
        : MarkerGeometry.Fitted(Editor!.Document, Marker, [.. h.Block.Select(p => p with { Offset = p.Offset + (at - h.Grab) })]);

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

    // En dos capas (0.52.1), como el lienzo de dibujar: con muchas piezas, repintarlas todas con cada movimiento del ratón daba tirones.

    /// <summary>Lo que está quieto: la tela y las piezas. Se guarda ya pintado.</summary>
    private readonly DrawingVisual clothLayer = new();

    /// <summary>Lo que sigue al ratón: la pieza que se lleva, el rectángulo de elegir, medir y poner líneas.</summary>
    private readonly DrawingVisual handLayer = new();

    private bool handPending;

    /// <summary>Largo de la marcada, guardado hasta que cambie algo.</summary>
    private (PatternDocument Doc, int Version, double Mm)? measuredLength;

    protected override int VisualChildrenCount => 2;

    protected override Visual GetVisualChild(int index) => index switch
    {
        0 => clothLayer,
        1 => handLayer,
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    /// <summary>Repinta solo lo que sigue al ratón.</summary>
    private void InvalidateHand()
    {
        if (handPending) return;
        handPending = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
        {
            if (handPending) DrawHand();
        });
    }

    /// <summary>Todo: la tela y lo que sigue al ratón.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        EnsurePalette();
        var all = new Rect(0, 0, ActualWidth, ActualHeight);
        // El fondo, para que reciba el ratón en todas partes.
        dc.DrawRectangle(Background, null, all);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (clothLayer.CacheMode is not BitmapCache { } cache || cache.RenderAtScale != dpi)
            clothLayer.CacheMode = new BitmapCache(dpi) { EnableClearType = true, SnapsToDevicePixels = true };
        using (var layer = clothLayer.RenderOpen())
        {
            // Recortado a lo que se ve: de cerca, la marcada entera sería una imagen enorme.
            layer.PushClip(new RectangleGeometry(all));
            layer.DrawRectangle(Background, null, all);
            if (Editor is not null) DrawCloth(layer, dpi);
            layer.Pop();
        }
        DrawHand();
    }

    private double LengthNow(PatternDocument doc)
    {
        if (measuredLength is { } known && known.Doc == doc && known.Version == doc.Version) return known.Mm;
        var mm = MarkerGeometry.Length(doc, Marker);
        measuredLength = (doc, doc.Version, mm);
        return mm;
    }

    private void DrawCloth(DrawingContext dc, double dpi)
    {
        var doc = Editor!.Document;
        var marker = Marker;
        var length = LengthNow(doc);
        var fabricEnd = Math.Max(length + 200, Math.Max(View.ScreenToWorld(new Vec2(ActualWidth, 0)).X, 1000));

        var a = View.WorldToScreen(new Vec2(0, marker.LayWidthMm));
        var b = View.WorldToScreen(new Vec2(fabricEnd, 0));
        dc.DrawRectangle(FabricBrush, null, new Rect(P(a), P(b)));
        dc.DrawLine(SelvedgePen, P(View.WorldToScreen(new Vec2(0, 0))), P(View.WorldToScreen(new Vec2(fabricEnd, 0))));
        dc.DrawLine(SelvedgePen, P(View.WorldToScreen(new Vec2(0, marker.LayWidthMm))), P(View.WorldToScreen(new Vec2(fabricEnd, marker.LayWidthMm))));
        dc.DrawLine(SelvedgePen, P(View.WorldToScreen(new Vec2(0, 0))), P(View.WorldToScreen(new Vec2(0, marker.LayWidthMm))));
        // Resguardo del orillo (discontinuo) o, en tubular, los dobleces.
        foreach (var (y, guard) in new[] { (marker.Options.LowSelvedgeMm, marker.Options.LowSelvedgeMm), (marker.LayWidthMm - marker.Options.HighSelvedgeMm, marker.Options.HighSelvedgeMm) })
            if (guard > 0)
                dc.DrawLine(GuardPen, P(View.WorldToScreen(new Vec2(0, y))), P(View.WorldToScreen(new Vec2(fabricEnd, y))));
        foreach (var y in new[] { 0.0, marker.LayWidthMm })
        {
            var edgeName = marker.Options.Spread == FabricSpread.Tubular || (y == 0 && marker.Options.Spread == FabricSpread.Folded) ? "Doblez"
                : marker.Options.Spread == FabricSpread.Folded ? "Orillos" : "Orillo";
            var t = new FormattedText(edgeName, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11, SelvedgePen.Brush, dpi);
            var at0 = View.WorldToScreen(new Vec2(0, y));
            dc.DrawText(t, new Point(at0.X - t.Width - 6, at0.Y - t.Height / 2));
        }

        DrawPattern(dc, marker, fabricEnd);
        for (var i = 0; i < marker.Flaws.Count; i++) DrawFlaw(dc, marker.Flaws[i], i == SelectedFlaw);

        var (shapes, issues) = Shapes(doc);
        var selected = Selected.ToHashSet();
        for (var i = 0; i < marker.Placements.Count; i++)
        {
            if (shapes[i] is not { } shape || InHand(marker.Placements[i])) continue;
            var p = marker.Placements[i];
            DrawShape(dc, shape, OnlyMarks ? null : issues.ContainsKey(i) ? ProblemFill : SizeBrush(MarkerBook.ColorOf(p.Instance)), selected.Contains(i) ? SelectedPen : OnlyMarks ? FaintPen : PiecePen, MarkerGeometry.PlacedHoles(doc, marker, p));
        }
        foreach (var (i, space) in known!.Value.Spaces)
            if (!InHand(marker.Placements[i])) DrawShape(dc, space, null, SpacePen);

        if (!OnlyMarks) DrawInside(dc, Inside(doc));
        foreach (var mark in known!.Value.Marks.Where(x => !InHand(marker.Placements[x.Index])).Select(x => x.Mark)) DrawMark(dc, mark);
        for (var i = 0; i < marker.Placements.Count && !OnlyMarks; i++)
            if (shapes[i] is { } shape && !InHand(marker.Placements[i])) DrawLabel(dc, doc, marker.Placements[i], shape, dpi);
        DrawGroups(dc, shapes, selected);
        DrawGuides(dc, marker, length, dpi);

        if (length > 0)
        {
            dc.DrawLine(LengthPen, P(View.WorldToScreen(new Vec2(length, -40))), P(View.WorldToScreen(new Vec2(length, marker.LayWidthMm + 40))));
            var label = new FormattedText($"Largo {Units.Format(length)} {Units.Symbol}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, SelvedgePen.Brush, dpi);
            var at = View.WorldToScreen(new Vec2(length, marker.LayWidthMm + 40));
            dc.DrawText(label, new Point(at.X + 6, at.Y - label.Height));
        }
    }

    private void DrawHand()
    {
        handPending = false;
        EnsurePalette();
        using var dc = handLayer.RenderOpen();
        if (Editor is null) return;
        var (doc, marker, dpi) = (Editor.Document, Marker, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        DrawDraggedGuide(dc, marker, LengthNow(doc), dpi);
        if (held is { } h)
        {
            var (shapes, _) = Shapes(doc);
            var block = Candidate(h, cursorWorld);
            (Vec2[] Shape, Placement? Of)[] others = [.. shapes.Select((x, i) => (Shape: x!, Of: (Placement?)marker.Placements[i])).Where(x => x.Shape is not null && !InHand(x.Of!.Value)), .. marker.Flaws.Select(f => (f.Outline.ToArray(), (Placement?)null))];
            foreach (var p in block)
            {
                var shape = MarkerGeometry.PlacedShape(doc, marker, p);
                if (MarkerGeometry.SpaceOf(doc, marker, p) is { } space) DrawShape(dc, space, null, SpacePen);
                DrawShape(dc, shape, others.Any(o => MarkerGeometry.Overlaps(shape, o.Shape) && !(o.Of is { } other && MarkerGeometry.OneInsideTheOther(doc, marker, (p, shape), (other, o.Shape)))) ? ProblemFill : HeldFill,
                    SelectedPen, MarkerGeometry.PlacedHoles(doc, marker, p));
            }
            DrawInside(dc, Split([.. block.SelectMany(p => InsideOf(doc, marker, p))]));
            foreach (var mark in block.SelectMany(p => MarkerGeometry.MarksOf(doc, marker, p))) DrawMark(dc, mark);
        }
        DrawModes(dc, doc, marker, dpi);
        if (pressed is { Band: true } from)
        {
            var band = new Rect(from.At, mouse);
            dc.DrawRectangle(DrawingFlaw ? FlawFill : BandFill, DrawingFlaw ? FlawPen : BandPen, band);
            if (DrawingFlaw)
            {
                var (p, q) = (View.ScreenToWorld(new Vec2(band.Left, band.Top)), View.ScreenToWorld(new Vec2(band.Right, band.Bottom)));
                var size = new FormattedText($"{Units.Format(q.X - p.X)} × {Units.Format(p.Y - q.Y)} {Units.Symbol}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, SelvedgePen.Brush, dpi);
                dc.DrawText(size, new Point(band.Left, band.Top - size.Height - 3));
            }
        }
    }

    private bool InHand(Placement p) => held is { FromTray: false } h && h.Block.Any(b => b.Instance == p.Instance);

    private (PatternDocument Doc, int Version, Vec2[]?[] Shapes, IReadOnlyDictionary<int, string> Issues, (int Index, MarkerGeometry.MatchMark Mark)[] Marks, (int Index, IReadOnlyList<Vec2> Shape)[] Spaces)? known;

    /// <summary>Contorno de cada pieza colocada (null si ya no existe) y lo que le pasa. Se guarda hasta que cambia algo: mover la vista no lo rehace.</summary>
    internal (Vec2[]?[] Shapes, IReadOnlyDictionary<int, string> Issues) Shapes(PatternDocument doc)
    {
        if (known is { } k && k.Doc == doc && k.Version == doc.Version) return (k.Shapes, k.Issues);
        Vec2[]?[] shapes = [.. Marker.Placements.Select(p => IsValid(p) ? MarkerGeometry.PlacedShape(doc, Marker, p).ToArray() : null)];
        var issues = MarkerGeometry.Issues(doc, Marker);
        var marks = Marker.Placements.SelectMany((p, i) => IsValid(p) ? MarkerGeometry.MarksOf(doc, Marker, p).Select(x => (i, x)) : []).ToArray();
        var spaces = Marker.Limits.Count == 0 ? [] : Marker.Placements.Select((p, i) => (i, Space: IsValid(p) ? MarkerGeometry.SpaceOf(doc, Marker, p) : null)).Where(x => x.Space is not null).Select(x => (x.i, x.Space!)).ToArray();
        known = (doc, doc.Version, shapes, issues, marks, spaces);
        return (shapes, issues);
    }

    /// <summary>Las rayas de la tela, para ver dónde cae cada pieza. Si de lejos se juntan demasiado, no se dibujan.</summary>
    private void DrawPattern(DrawingContext dc, Marker marker, double end)
    {
        var p = marker.Options.Pattern;
        var top = marker.LayWidthMm;
        if (p.PlaidMm * View.PixelsPerMm > 4)
            foreach (var x in MarkerGeometry.Lines(p.PlaidMm, p.PlaidOffsetMm, end)) dc.DrawLine(PatternPen, P(View.WorldToScreen(new Vec2(x, 0))), P(View.WorldToScreen(new Vec2(x, top))));
        if (p.StripeMm * View.PixelsPerMm > 4)
            foreach (var y in MarkerGeometry.Lines(p.StripeMm, p.StripeOffsetMm, top)) dc.DrawLine(PatternPen, P(View.WorldToScreen(new Vec2(0, y))), P(View.WorldToScreen(new Vec2(end, y))));
    }

    private void DrawMark(DrawingContext dc, MarkerGeometry.MatchMark mark) => dc.DrawLine(MatchPen, P(View.WorldToScreen(mark.From)), P(View.WorldToScreen(mark.To)));

    /// <summary>Zona mala: rayada, para que se vea que ahí no va nada.</summary>
    private void DrawFlaw(DrawingContext dc, FabricFlaw flaw, bool on)
    {
        var rect = new Rect(P(View.WorldToScreen(new Vec2(flaw.Min.X, flaw.Max.Y))), P(View.WorldToScreen(new Vec2(flaw.Max.X, flaw.Min.Y))));
        dc.DrawRectangle(FlawFill, on ? SelectedPen : FlawPen, rect);
        dc.PushClip(new RectangleGeometry(rect));
        for (var x = rect.Left - rect.Height; x < rect.Right; x += 9) dc.DrawLine(FlawPen, new Point(x, rect.Bottom), new Point(x + rect.Height, rect.Top));
        dc.Pop();
    }

    /// <summary>Las unidas, dentro de un recuadro de trazos.</summary>
    private void DrawGroups(DrawingContext dc, Vec2[]?[] shapes, HashSet<int> selected)
    {
        foreach (var group in Marker.Placements.Select((p, i) => (p, i)).Where(x => x.p.Group > 0 && shapes[x.i] is not null && !InHand(x.p)).GroupBy(x => x.p.Group))
        {
            var points = group.SelectMany(x => shapes[x.i]!).Select(v => P(View.WorldToScreen(v))).ToArray();
            var box = new Rect(new Point(points.Min(v => v.X), points.Min(v => v.Y)), new Point(points.Max(v => v.X), points.Max(v => v.Y)));
            box.Inflate(4, 4);
            dc.DrawRoundedRectangle(null, group.Any(x => selected.Contains(x.i)) ? BandPen : GroupPen, box, 4, 4);
        }
    }

    // ── Lo de dentro de cada pieza (0.41): hilo, líneas, piquetes y taladros ──

    private (PatternDocument Doc, int Version, Held? Moving, Geometry Thin, Geometry Ink)? inside;

    /// <summary>De todas las piezas colocadas, en mm. Se guarda hasta que cambia algo: mover la vista o una pieza en la mano no lo rehace.</summary>
    private (Geometry Thin, Geometry Ink) Inside(PatternDocument doc)
    {
        if (inside is { } last && last.Doc == doc && last.Version == doc.Version && ReferenceEquals(last.Moving, held)) return (last.Thin, last.Ink);
        var made = Split([.. Marker.Placements.Where(p => IsValid(p) && !InHand(p)).SelectMany(p => InsideOf(doc, Marker, p))]);
        inside = (doc, doc.Version, held, made.Thin, made.Ink);
        return made;
    }

    private static IEnumerable<PlotPath> InsideOf(PatternDocument doc, Marker m, Placement p) => MarkerGeometry.PlacedPaths(doc, m, p).Where(d => d.Kind != PlotKind.Sew);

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

    private void DrawShape(DrawingContext dc, IReadOnlyList<Vec2> shape, Brush? fill, Pen pen, IReadOnlyList<Vec2[]>? holes = null)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            // Los huecos de dentro, sin rellenar: por ellos se ve la tela.
            foreach (var ring in (IReadOnlyList<Vec2>[])[shape, .. holes ?? []])
            {
                var path = GebeCAD.Core.View.ScreenPath.Of(ring, View);
                ctx.BeginFigure(P(path[0]), true, true);
                for (var i = 1; i < path.Count; i++) ctx.LineTo(P(path[i]), true, false);
            }
        }
        g.Freeze();
        dc.DrawGeometry(fill, pen, g);
    }

    /// <summary>
    /// Nombre y talla sobre la pieza: en una línea, en dos si no cabe o, si es muy pequeña, solo la talla. Si se ha elegido, lo mismo que se escribirá en
    /// el papel; o nada.
    /// </summary>
    private void DrawLabel(DrawingContext dc, PatternDocument doc, Placement p, IReadOnlyList<Vec2> shape, double dpi)
    {
        if (Labels == MarkerLabels.None) return;
        var (name, size) = (doc.ForMarkers.PieceOf(p.Instance.PieceId).Name + MarkerGeometry.PartName(p), doc.ForMarkers.SizeName(p.Instance));
        List<(string Text, double Font)> ways = [($"{name} {size}", 11), ($"{name}\n{size}", 11), (size, 11)];
        if (Labels == MarkerLabels.AsPaper) ways.InsertRange(0, new[] { 11.0, 9.5, 8 }.Select(font => (OnPaper(doc, p), font)));
        var (w, h) = ((shape.Max(v => v.X) - shape.Min(v => v.X)) * View.PixelsPerMm - 8, (shape.Max(v => v.Y) - shape.Min(v => v.Y)) * View.PixelsPerMm - 4);
        foreach (var (text, font) in ways)
        {
            if (text.Length == 0) return; // en el papel no se escribe nada en ella
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, font, LabelBrush, dpi) { TextAlignment = TextAlignment.Center };
            // Varias líneas no llenan la pieza: tiene que verse lo que lleva dentro.
            if (ft.Width > w || ft.Height > (text.Contains('\n') ? 0.85 * h : h)) continue;
            var c = View.WorldToScreen(Polygon.Centroid(shape));
            dc.DrawRoundedRectangle(LabelBack, null, new Rect(c.X - ft.Width / 2 - 4, c.Y - ft.Height / 2 - 1, ft.Width + 8, ft.Height + 2), 4, 4);
            dc.DrawText(ft, new Point(c.X, c.Y - ft.Height / 2));
            return;
        }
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
            if (held is not null || DrawingFlaw || PlacingGuide is not null || Measuring) CancelHold();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton != MouseButton.Left || Editor is null) return;
        e.Handled = true;
        pressedAt = e.Timestamp;
        if (Press(pos, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || Keyboard.Modifiers.HasFlag(ModifierKeys.Control))) CaptureMouse();
    }

    /// <summary>Cuándo se pulsó el izquierdo, según Windows.</summary>
    private int pressedAt;

    /// <summary>Botón izquierdo pulsado ahí. Devuelve si hay que seguir al ratón hasta que se suelte. (Aparte del ratón, para probarlo.)</summary>
    internal bool Press(Point pos, bool add)
    {
        var world = View.ScreenToWorld(new Vec2(pos.X, pos.Y));
        (mouse, cursorWorld) = (pos, world);
        if (held is not null)
        {
            DropAt(world);
            return false;
        }
        if (DrawingFlaw)
        {
            pressed = (pos, true);
            return true;
        }
        if (PlacingGuide is not null || Measuring) return PressPoint(pos, world);
        var hit = HitPlacement(world);
        SelectedGuide = hit is null ? HitGuide(world) : null;
        SelectedFlaw = hit is null && SelectedGuide is null ? Hit(Marker.Flaws, world) : null;
        pressed = (pos, hit is null && SelectedFlaw is null && SelectedGuide is null);
        if (hit is int i)
        {
            var instance = Marker.Placements[i].Instance;
            if (add && chosen.Contains(instance))
            {
                foreach (var k in MarkerGeometry.WithGroups(Marker, [i])) chosen.Remove(Marker.Placements[k].Instance);
                pressed = null;
                Changed();
            }
            else if (!chosen.Contains(instance)) Choose([instance], add);
            else
            {
                only = instance;
                Changed();
            }
            return true;
        }
        if (!add) chosen.Clear();
        Changed();
        return true;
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
        Drag(pos);
        CursorMoved?.Invoke(cursorWorld);
    }

    /// <summary>El ratón pasa por ahí.</summary>
    internal void Drag(Point pos)
    {
        (mouse, cursorWorld) = (pos, View.ScreenToWorld(new Vec2(pos.X, pos.Y)));
        if (DragGuide(pos)) return;
        // Arrastrar una pieza elegida: se lleva con todo lo elegido.
        if (pressed is { Band: false } p && held is null && (pos - p.At).Length > 4 && Selected is { Count: > 0 } moving)
        {
            held = new Held([.. moving.Where(i => IsValid(Marker.Placements[i])).Select(i => Marker.Placements[i])], false, View.ScreenToWorld(new Vec2(p.At.X, p.At.Y)), true);
            Changed();
        }
        if (held is not null || pressed is { Band: true } || PlacingGuide is not null || Measuring) InvalidateHand();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (panning)
        {
            panning = false;
            ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Release(unchecked(e.Timestamp - pressedAt));
    }

    /// <summary>Botón izquierdo suelto: se deja lo que se arrastraba, o se cierra el rectángulo.</summary>
    /// <param name="heldMs">Lo que se ha tenido pulsado: si es muy poco, es un clic aunque el ratón ya vaya lejos (0.52.2).</param>
    internal void Release(int heldMs = int.MaxValue)
    {
        var alone = only;
        only = null;
        if (heldMs < MouseChord.QuickPressMs && (dragged is not null || held is { Dragging: true }))
        {
            // Se queda elegida y donde estaba.
            (dragged, held, pressed) = (null, null, null);
            Changed();
            return;
        }
        if (ReleasePoint(heldMs) || ReleaseGuide()) return;
        if (pressed is not { } p) return;
        pressed = null;
        if (held is { Dragging: true })
        {
            DropAt(cursorWorld);
            return;
        }
        if (!p.Band)
        {
            if (alone is { } one) Choose([one], add: false);
            return;
        }
        var (a, b) = (View.ScreenToWorld(new Vec2(p.At.X, p.At.Y)), cursorWorld);
        if (DrawingFlaw)
        {
            AddFlaw(a, b);
            return;
        }
        ChooseInside(a, b);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var p = e.GetPosition(this);
        View.ZoomAt(new Vec2(p.X, p.Y), e.Delta > 0 ? 1.2 : 1 / 1.2);
        InvalidateVisual();
        e.Handled = true;
    }

    /// <summary>Elige las piezas que caen enteras dentro del rectángulo, además de las que ya lo estén.</summary>
    public void ChooseInside(Vec2 a, Vec2 b)
    {
        var (min, max) = (new Vec2(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Vec2(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
        var (shapes, _) = Shapes(Editor!.Document);
        Choose(Marker.Placements.Where((_, i) => shapes[i] is { } s && s.All(v => v.X >= min.X && v.X <= max.X && v.Y >= min.Y && v.Y <= max.Y)).Select(p => p.Instance).ToArray(), add: true);
    }

    /// <summary>Teclas de la marcada. Las del teclado numérico, como en AccuMark: arrimar, centrar y girar.</summary>
    public bool PressKey(Key key, ModifierKeys modifiers)
    {
        var shift = modifiers == ModifierKeys.Shift;
        switch (key)
        {
            case Key.Escape:
                if (held is not null || DrawingFlaw || PlacingGuide is not null || Measuring || pressed is not null) CancelHold();
                else ResetSelection();
                break;
            case Key.R: RotateSelectedOrHeld(); break;
            case Key.F: FlipSelectedOrHeld(); break;
            case Key.B: BumpSelected(); break;
            case Key.U when shift: UngroupSelected(); break;
            case Key.U: GroupSelected(); break;
            case Key.D: FoldSelected(); break;
            case Key.Z: ToggleFlaw(); break;
            case Key.M: ToggleMeasure(); break;
            case Key.L: StartGuide(GuideKind.Across); break;
            case Key.Left: Nudge(-1, 0, shift); break;
            case Key.Right: Nudge(1, 0, shift); break;
            case Key.Up: Nudge(0, 1, shift); break;
            case Key.Down: Nudge(0, -1, shift); break;
            case >= Key.NumPad1 and <= Key.NumPad9:
                var slide = GebeCAD.Core.Ui.MarkerCatalog.Slides.First(x => x.Key == key - Key.NumPad0);
                Slide(slide.Dx, slide.Dy);
                break;
            // Con el bloqueo numérico apagado, las mismas teclas.
            case Key.Home: Slide(-1, 1); break;
            case Key.PageUp: Slide(1, 1); break;
            case Key.End: Slide(-1, -1); break;
            case Key.PageDown: Slide(1, -1); break;
            case Key.Clear: Slide(0, 0); break;
            case Key.NumPad0: Turn(90); break;
            case Key.Decimal: Turn(-90); break;
            case Key.Subtract: Turn(TiltDeg); break;
            case Key.Add: Turn(-TiltDeg); break;
            case Key.Multiply: FlipSelectedOrHeld(); break;
            default: return false;
        }
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Space) return;
        spaceDown = true;
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) spaceDown = false;
    }

    private int? HitPlacement(Vec2 world)
    {
        var (shapes, _) = Shapes(Editor!.Document);
        for (var i = shapes.Length - 1; i >= 0; i--)
            if (shapes[i] is { } shape && Polygon.Contains(shape, world)) return i;
        return null;
    }

    private static int? Hit(IReadOnlyList<FabricFlaw> flaws, Vec2 at)
    {
        for (var i = flaws.Count - 1; i >= 0; i--)
            if (at.X >= flaws[i].Min.X && at.X <= flaws[i].Max.X && at.Y >= flaws[i].Min.Y && at.Y <= flaws[i].Max.Y) return i;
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
