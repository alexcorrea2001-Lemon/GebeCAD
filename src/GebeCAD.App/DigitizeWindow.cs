using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GebeCAD.App.Chrome;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// «Digitalizar foto» (0.50): arriba, las fotos (1.1.1: todas las que se quieran) y cómo se sabe el tamaño; en medio, las piezas sobre un tapete de corte, tal como se van a crear; a la
/// derecha, la lista de sus lados con lo que miden. Las piezas entran en el patrón que está abierto y la foto se queda debajo, para calcar las pinzas
/// y lo que haya dibujado dentro.
/// </summary>
internal sealed partial class DigitizeWindow : Window
{
    /// <summary>Qué se está marcando con clics en la foto.</summary>
    private enum Pick
    {
        None,
        Sheet,
        Known,
        Grain,
        Corner,
        Bridge,
        Notch,
    }

    private readonly PatternDocument doc;
    private readonly Func<ICommand, string?> run;
    private readonly PhotoCanvas canvas = new();
    private readonly StackPanel strip = new(), options = new();
    private readonly ScrollViewer scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock message = Message();
    private readonly TextBlock hint = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
    private readonly Border hintBar, busy, top, panel, zoom, legend, fix;
    private Button undoButton = null!, redoButton = null!;
    private readonly Grid welcome;
    private readonly Button create;
    private readonly CheckBox keepPhoto = new() { Content = "Dejar la foto debajo para calcar lo de dentro", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    private Pick pick;
    private readonly List<Vec2> points = [];

    /// <summary>Las fotos que se quedan debajo del patrón, si se ha creado algo.</summary>
    public IReadOnlyList<PhotoBackdrop> Backdrops { get; private set; } = [];

    /// <summary>Qué se ha hecho, para decirlo en la ventana principal.</summary>
    public string? Done { get; private set; }

    public DigitizeWindow(PatternDocument doc, Func<ICommand, string?> run)
    {
        (this.doc, this.run) = (doc, run);
        Setup(this, "Digitalizar foto", Math.Min(1280, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        Height = Math.Min(860, SystemParameters.WorkArea.Height - 40);
        (MinWidth, MinHeight) = (940, 560);
        Foreground = Res("TextBrush");
        FontSize = 13;
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) Dropped(files);
        };

        create = PrimaryBtn("Crear las piezas", () => Go(CreateAll()));
        create.Padding = new Thickness(18, 6, 18, 6);
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(16, 6, 16, 6) };
        hintBar = new Border { Background = CuttingMat.Solid(0xF5E8590C), CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(20, 26, 20, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed, Child = hint };
        busy = Busy();
        welcome = Welcome();
        zoom = ZoomPill();
        legend = Legend();
        fix = FixPill();
        canvas.Covered = () => new[] { fix, zoom, legend }.Where(b => b.IsVisible && b.ActualWidth > 0).Select(b => new Rect(b.TranslatePoint(new Point(0, 0), canvas), b.RenderSize));
        canvas.SideClicked += Choose;
        canvas.Picked += PointPicked;
        canvas.PointMoved += (g, to) =>
        {
            canvas.Selected = (g.Piece, g.Side);
            Change(() => session!.Pieces[g.Piece].MovePoint(g.Side, g.Point, to));
        };
        canvas.NotchClicked += (piece, at) => Change(() => session!.Pieces[piece].ToggleNotch(at, 1));
        canvas.SheetMoved += c =>
        {
            now!.SheetByHand = c;
            Go(Read(fit: false));
        };

        strip.Children.Add(PhotoRow());
        strip.Children.Add(wayRow);
        top = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(16, 10, 8, 4), Child = strip };
        DockPanel.SetDock(top, Dock.Top);
        scroller.Content = new Border { Padding = new Thickness(16, 14, 12, 8), Child = options };
        panel = new Border { Width = 348, Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1, 0, 0, 0), Child = scroller };
        DockPanel.SetDock(panel, Dock.Right);
        var row = new DockPanel { LastChildFill = false };
        foreach (var b in new[] { cancel, create })
        {
            b.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        row.Children.Add(keepPhoto);
        summary.Margin = new Thickness(18, 0, 10, 0);
        row.LastChildFill = true;
        row.Children.Add(summary);
        var foot = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 10, 16, 12), Child = new StackPanel { Children = { message, row } } };
        DockPanel.SetDock(foot, Dock.Bottom);
        var table = new DockPanel { Children = { top, panel, new Grid { Children = { canvas, legend, zoom, fix, hintBar } } } };
        Content = new DockPanel { Children = { foot, new Grid { Children = { table, welcome, busy } } } };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && (canvas.Release() || pick != Pick.None))
            {
                StopPicking();
                e.Handled = true;
            }
            // Escribiendo en una casilla, las teclas son de la casilla.
            else if (Keyboard.FocusedElement is not TextBox && Shortcut(e.Key, Keyboard.Modifiers)) e.Handled = true;
        };
        Refresh();
    }

    private bool HasPhoto => now is not null;

    // ---------- Para la prueba de humo ----------

    internal PhotoSession? Session => session;
    internal string Says => message.Visibility == Visibility.Visible ? message.Text : "";
    internal PhotoCanvas Canvas => canvas;

    /// <summary>Abre esas fotos sin esperar en otro hilo.</summary>
    internal void Use(params PhotoFile[] photos)
    {
        Shot[] added = [.. photos.Select(p => NewShot(p.Name, p))];
        now = added[0];
        batch.Read(Ready(added), Taken);
        AfterReading(fit: true);
    }

    internal bool Press(string button) => (Find<Button>(strip, b => b.Tag as string == button) ?? Find<Button>(options, b => b.Tag as string == button) ?? Find<Button>(fix, b => b.Tag as string == button)) is { } found && Clicked(found);

    internal TextBox? BoxOf(string name) => Find<TextBox>(strip, b => b.Tag as string == name) ?? Find<TextBox>(options, b => b.Tag as string == name);

    private static bool Clicked(Button b)
    {
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        return true;
    }

    private static T? Find<T>(DependencyObject root, Func<T, bool> wanted) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T t && wanted(t)) return t;
            if (Find(child, wanted) is { } deeper) return deeper;
        }
        return null;
    }

    internal void Accept() => Create();

    /// <summary>El ratón pasa por ahí, como al moverlo.</summary>
    internal void Hover(Point p) => canvas.Hover(p);

    /// <summary>¿Tapa la barra de arriba alguna pieza recién encajada? (Prueba de humo.)</summary>
    internal bool CoversPiece()
    {
        UpdateLayout();
        var end = fix.TranslatePoint(new Point(0, fix.ActualHeight), canvas).Y;
        return fix.IsVisible && session!.Pieces.SelectMany(p => p.Sides).SelectMany(s => s.Points).Any(p => canvas.OnScreen(p).Y < end);
    }

    internal void ScrollDown() => scroller.ScrollToEnd();

    /// <summary>Elige ese lado, como al pulsarlo en la lista.</summary>
    internal void ChooseSide(int piece, int side) => Choose(piece, side);

    internal void ShowPhoto(bool on)
    {
        canvas.PhotoVisible = on;
        canvas.InvalidateVisual();
    }

    // ---------- Lo que se ve ----------

    private static int Longest(DigitizedPiece piece) => Enumerable.Range(0, piece.Sides.Count).MaxBy(i => piece.Sides[i].LengthMm);

    /// <summary>Enseña la foto enderezada.</summary>
    private void Straighten(bool fit) => canvas.Show(session!, now!.Straight(), fit);

    // ---------- Marcar en la foto ----------

    private void StartPicking(Pick what, string text)
    {
        pick = what;
        points.Clear();
        hint.Text = text + "  (Esc para dejarlo)";
        (hintBar.Visibility, fix.Visibility) = (Visibility.Visible, Visibility.Collapsed);
        (canvas.Picking, canvas.Points, canvas.WholePhoto) = (true, [], what is Pick.Sheet or Pick.Known);
        if (canvas.WholePhoto) canvas.Fit();
        canvas.InvalidateVisual();
        canvas.Focus();
    }

    private void StopPicking()
    {
        pick = Pick.None;
        points.Clear();
        (hintBar.Visibility, fix.Visibility) = (Visibility.Collapsed, session?.Pieces.Count > 0 && !Helping ? Visibility.Visible : Visibility.Collapsed);
        if (canvas.WholePhoto) canvas.Fit();
        (canvas.Picking, canvas.Points, canvas.WholePhoto) = (false, [], false);
        canvas.InvalidateVisual();
    }

    private void PointPicked(Vec2 mm)
    {
        points.Add(mm);
        canvas.Points = [.. points];
        canvas.InvalidateVisual();
        var piece = canvas.Selected is { } s ? session!.Pieces[s.Piece] : null;
        switch (pick)
        {
            case Pick.Sheet when points.Count == 4:
                now!.SheetByHand = [.. points.Select(session!.ToPixel)];
                Go(Read(fit: false));
                break;
            case Pick.Known when points.Count == 2:
                now!.Known = (session!.ToPixel(points[0]), session.ToPixel(points[1]));
                StopPicking();
                Refresh();
                BoxOf("known")?.Focus();
                break;
            case Pick.Grain when points.Count == 2:
                var (tail, tip) = (points[0], points[1]);
                StopPicking();
                if (piece is not null) Change(() => piece.Grain = (tail, tip));
                break;
            case Pick.Corner:
                StopPicking();
                Change(() => piece!.Split(canvas.Selected!.Value.Side, mm));
                break;
            case Pick.Notch:
                points.Clear();
                canvas.Points = [];
                // Se sigue poniendo hasta pulsar Esc.
                if (OnEdge(mm) is { } edge) Change(() => session!.Pieces[edge.Piece].ToggleNotch(edge.At, canvas.Reach(9)));
                break;
            case Pick.Bridge:
                if (OnEdge(mm) is not { } spot || (points.Count == 2 && spot.Piece != canvas.Selected!.Value.Piece))
                {
                    points.RemoveAt(points.Count - 1);
                    canvas.Points = [.. points];
                    break;
                }
                points[^1] = spot.At;
                canvas.Points = [.. points];
                if (points.Count == 1)
                {
                    canvas.Selected = (spot.Piece, spot.Side);
                    break;
                }
                var (from, to) = ((canvas.Selected!.Value.Side, points[0]), (spot.Side, spot.At));
                StopPicking();
                Change(() => canvas.Selected = (spot.Piece, session!.Pieces[spot.Piece].Bridge(from, to)));
                break;
        }
    }

    private void Choose(int piece, int side)
    {
        canvas.Selected = (piece, side);
        canvas.InvalidateVisual();
        Refresh();
    }

    /// <summary>El sitio del borde de una pieza donde se ha pulsado; si se ha pulsado lejos, lo dice y no devuelve nada.</summary>
    private (int Piece, int Side, Vec2 At)? OnEdge(Vec2 mm)
    {
        var near = session!.Pieces.SelectMany((p, i) => p.Sides.Select((s, k) => (Piece: i, Side: k, p.Included, Hit: Polyline.Closest(s.Points, mm), Sew: p.Preview?.Sides[k].Path is { Count: > 1 } sew ? Polyline.Closest(sew, mm).Distance : double.MaxValue)))
            .Where(x => x.Included).Select(x => (x.Piece, x.Side, x.Hit.Point, Distance: Math.Min(x.Hit.Distance, x.Sew))).DefaultIfEmpty((Piece: -1, Side: 0, Point: mm, Distance: double.MaxValue)).MinBy(x => x.Distance);
        if (near.Distance <= canvas.Reach(18)) return (near.Piece, near.Side, near.Point);
        Note(message, "Pulsa en el borde de la pieza.", error: true);
        return null;
    }

    /// <summary>Hace un cambio en las piezas, que se puede deshacer, y pone al día la ventana.</summary>
    private void Change(Action change)
    {
        var plane = session!.Plane;
        Try(() => session.Do(change));
        AfterChange(plane);
    }

    private void Step(Action step)
    {
        if (session is null || Helping || pick != Pick.None) return;
        var plane = session.Plane;
        step();
        Note(message, "");
        AfterChange(plane);
    }

    private void AfterChange(PhotoPlane before)
    {
        // Al quitar esquinas quedan menos lados.
        if (canvas.Selected is { } s) canvas.Selected = (s.Piece, Math.Min(s.Side, session!.Pieces[s.Piece].Sides.Count - 1));
        if (canvas.Grabbed is { } g && (g.Side >= session!.Pieces[g.Piece].Sides.Count || g.Point >= session.Pieces[g.Piece].PointsOf(g.Side).Count - 1)) canvas.Grabbed = null;
        if (!ReferenceEquals(before, session!.Plane)) Straighten(fit: false);
        Refresh();
        canvas.InvalidateVisual();
    }

    /// <summary>Deshacer, rehacer y el último punto tocado: moverlo con las flechas o quitarlo.</summary>
    internal bool Shortcut(Key key, ModifierKeys held)
    {
        if (session is null || Helping || reading) return false;
        if (held == ModifierKeys.Control && (key == Key.Z || key == Key.Y))
        {
            Step(key == Key.Z ? session.Undo : session.Redo);
            return true;
        }
        if (pick != Pick.None || canvas.Grabbed is not { } g || session.Pieces[g.Piece] is not { Included: true } piece) return false;
        var step = held == ModifierKeys.Shift ? 10 : 1;
        Vec2? by = key switch { Key.Left => new Vec2(-step, 0), Key.Right => new Vec2(step, 0), Key.Up => new Vec2(0, step), Key.Down => new Vec2(0, -step), _ => null };
        if (by is { } move && (held == ModifierKeys.None || held == ModifierKeys.Shift)) Change(() => piece.MovePoint(g.Side, g.Point, piece.PointsOf(g.Side)[g.Point] + move));
        else if (key == Key.Delete && g.Point > 0) Change(() => piece.RemovePoint(g.Side, g.Point));
        else if (key == Key.Delete) Change(() => canvas.Selected = (g.Piece, piece.Join((g.Side + piece.Sides.Count - 1) % piece.Sides.Count)));
        else return false;
        return true;
    }

    private bool Try(Action change)
    {
        try
        {
            change();
            Note(message, "");
            return true;
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
            return false;
        }
        finally
        {
            canvas.InvalidateVisual();
        }
    }

    // ---------- Crear ----------

    /// <summary>Pregunta si queda alguna foto por arreglar, avisa de que está en ello y crea las piezas.</summary>
    private async Task CreateAll()
    {
        Shot[] left = [.. shots.Where(s => s.Fails && s.Entry.Helps is null)];
        var pieces = shots.Sum(s => s.Entry.Wanted.Count);
        if (pieces > 0 && left.Length > 0 && AppDialog.Ask(this, DialogKind.Question, left.Length == 1 ? $"«{left[0].Entry.Name}» se queda fuera" : $"{left.Length} fotos se quedan fuera",
                left.Length == 1 ? $"De esa foto no sale ninguna pieza ({Status(left[0]).Text.ToLowerInvariant()}). ¿Crear las demás sin ella?" : $"De {string.Join(", ", left.SkipLast(1).Select(s => $"«{s.Entry.Name}»"))} y «{left[^1].Entry.Name}» no sale ninguna pieza. ¿Crear las demás sin ellas?",
                [pieces == 1 ? "Crear la pieza" : $"Crear las {pieces} piezas", "Volver"], 0, 1) != 0)
        {
            Look(left[0]);
            return;
        }
        if (pieces > 2)
        {
            Work("Creando las piezas…");
            await Dispatcher.Yield(DispatcherPriority.Background);
            Rest();
        }
        Create();
    }

    private void Create()
    {
        var wanted = batch.Requests();
        PhotoPieceRequest[] requests = [.. wanted.Select(w => w.Request)];
        if (requests.Length == 0)
        {
            // Solo las fotos, a la derecha de lo que ya hay.
            var right = doc.Bounds() is { } b ? b.Max.X + 50 : 0;
            var only = new List<PhotoBackdrop>();
            foreach (var shot in shots.Where(s => s.Session.HasScale && s.Entry.Helps is null))
            {
                var (min, max) = PhotoWarp.Extent(shot.File.Width, shot.File.Height, shot.Session.Plane);
                only.Add(shot.File.Straight(shot.Session, min, max, 4) with { Move = Affine2.Translation(new Vec2(right - min.X, -min.Y)) });
                right += max.X - min.X + 50;
            }
            if (only.Count == 0) return;
            Backdrops = only;
            Done = (only.Count == 1 ? "La foto está de fondo a su tamaño real" : "Las fotos están de fondo a su tamaño real") + ": calca encima con las herramientas de dibujar. Se esconde en Ver › Mostrar › Foto de fondo.";
            Close();
            return;
        }
        IReadOnlyList<Affine2> moves;
        try
        {
            moves = PhotoPattern.Moves(doc, requests);
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
            return;
        }
        if (run(PhotoPattern.Create(requests)) is { } error)
        {
            Note(message, error, error: true);
            return;
        }
        if (keepPhoto.IsChecked == true)
        {
            var from = shots.ToDictionary(s => s.Entry);
            Backdrops = [.. wanted.Select((w, i) =>
            {
                var points = w.Request.Sides.SelectMany(s => s.Points).ToArray();
                var air = new Vec2(12, 12);
                return from[w.Entry].File.Straight(w.Entry.Session, new Vec2(points.Min(p => p.X), points.Min(p => p.Y)) - air, new Vec2(points.Max(p => p.X), points.Max(p => p.Y)) + air, 4) with { Move = moves[i] };
            })];
        }
        Done = (requests.Length == 1 ? $"«{requests[0].Name}» ya está en el patrón" : $"Hay {requests.Length} piezas nuevas en el patrón")
            + (Backdrops.Count > 0 ? ". La foto queda debajo para calcar las pinzas y las marcas (se esconde en Ver › Mostrar › Foto de fondo)." : ".");
        Close();
    }
}
