using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using Microsoft.Win32;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// «Digitalizar foto» (0.50): arriba, las fotos y cómo se sabe el tamaño; en medio, las piezas sobre un tapete de corte, tal como se van a crear; a la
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
    private PhotoFile? first, second;
    private PhotoSession? session;
    private Pick pick;
    private readonly List<Vec2> points = [];

    // Lo elegido de «Tamaño real».
    private int way;
    private PaperSize paper = PaperSize.A4;
    private IReadOnlyList<Vec2>? sheetByHand;
    private (Vec2 A, Vec2 B)? known;
    private string knownText = "", dpiText = "";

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
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) _ = Take(files);
        };

        create = PrimaryBtn("Crear las piezas", Create);
        create.Padding = new Thickness(18, 6, 18, 6);
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(16, 6, 16, 6) };
        hintBar = new Border { Background = CuttingMat.Solid(0xF5E8590C), CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(20, 26, 20, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed, Child = hint };
        busy = Busy();
        welcome = Welcome();
        zoom = ZoomPill();
        legend = Legend();
        fix = FixPill();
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
            sheetByHand = c;
            _ = Read(fit: false);
        };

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

    private bool HasPhoto => first is not null;

    // ---------- Para la prueba de humo ----------

    internal PhotoSession? Session => session;
    internal string Says => message.Visibility == Visibility.Visible ? message.Text : "";
    internal PhotoCanvas Canvas => canvas;

    /// <summary>Abre esas fotos sin esperar en otro hilo.</summary>
    internal void Use(params PhotoFile[] photos)
    {
        (first, second, sheetByHand) = (photos[0], photos.Length > 1 ? photos[1] : null, null);
        session = NewSession();
        (session.Second, session.Scale) = (second?.Image, ScaleNow());
        session.Read();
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

    // ---------- Fotos ----------

    private void ChoosePhotos()
    {
        var dialog = new OpenFileDialog { Filter = PhotoFile.Filter, Multiselect = true, CheckFileExists = true, Title = "Elige la foto, o dos fotos de las mismas piezas" };
        if (dialog.ShowDialog(this) == true) _ = Take(dialog.FileNames);
    }

    private void AddPhoto()
    {
        var dialog = new OpenFileDialog { Filter = PhotoFile.Filter, CheckFileExists = true, Title = "Otra foto de las mismas piezas" };
        if (dialog.ShowDialog(this) == true) _ = Take([dialog.FileName], asSecond: true);
    }

    private async Task Take(string[] files, bool asSecond = false)
    {
        if (files.Length > 2)
        {
            Note(message, "Elige una foto, o dos de las mismas piezas. Otras piezas van en otra tanda.", error: true);
            return;
        }
        PhotoFile[]? opened = null;
        busy.Visibility = Visibility.Visible;
        try
        {
            opened = await Task.Run(() => files.Select(PhotoFile.Open).ToArray());
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
        finally
        {
            busy.Visibility = Visibility.Collapsed;
        }
        if (opened is null) return;
        if (asSecond) second = opened[0];
        else
        {
            (first, second) = (opened[0], opened.Length > 1 ? opened[1] : null);
            (known, sheetByHand) = (null, null);
            (way, dpiText) = first.Dpi is { } dpi ? (2, $"{dpi:0}") : (0, dpiText);
        }
        session = null;
        await Read(fit: true);
    }

    private PhotoSession NewSession() => new(first!.Image, first.Camera);

    private async Task Read(bool fit)
    {
        if (!HasPhoto) return;
        StopPicking();
        var reading = session ??= NewSession();
        // Cambiar el tamaño vuelve a leer la pieza: los nombres y el hilo se conservan si salen las mismas.
        busy.Visibility = Visibility.Visible;
        strip.IsEnabled = options.IsEnabled = create.IsEnabled = false;
        var other = second;
        var scale = ScaleNow();
        await Task.Run(() =>
        {
            (reading.Second, reading.Scale) = (other?.Image, scale);
            reading.Read();
        });
        busy.Visibility = Visibility.Collapsed;
        strip.IsEnabled = options.IsEnabled = true;
        AfterReading(fit);
    }

    private void AfterReading(bool fit)
    {
        var used = doc.Pieces.Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var number = 0;
        foreach (var piece in session!.Pieces)
        {
            do number++;
            while (used.Contains($"Pieza {number}"));
            piece.Name = $"Pieza {number}";
        }
        (canvas.Selected, canvas.Grabbed) = (session.Pieces.Count > 0 ? (0, Longest(session.Pieces[0])) : null, null);
        Straighten(fit);
        if (session.Problem is { } problem) Note(message, problem, error: true);
        else if (session.Pieces.Count == 0) Note(message, "No encuentro ninguna pieza de papel. Puedes dejar la foto de fondo y calcarla a mano.", error: true);
        else Note(message, "");
        Refresh();
    }

    private static int Longest(DigitizedPiece piece) => Enumerable.Range(0, piece.Sides.Count).MaxBy(i => piece.Sides[i].LengthMm);

    /// <summary>Vuelve a enderezar la foto para enseñarla.</summary>
    private void Straighten(bool fit)
    {
        var (min, max) = PhotoWarp.Extent(first!.Width, first.Height, session!.Plane);
        canvas.Show(session, first.Straight(session, min, max, 2200 / Math.Max(max.X - min.X, max.Y - min.Y)), fit);
    }

    private PhotoScale? ScaleNow() => way switch
    {
        0 => new PhotoScale.Sheet(paper, sheetByHand),
        1 => known is { } k && Units.TryParse(knownText, out var mm) ? new PhotoScale.Known(k.A, k.B, mm) : null,
        _ => double.TryParse(dpiText, out var dpi) ? new PhotoScale.Scan(dpi) : null,
    };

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
        (hintBar.Visibility, fix.Visibility) = (Visibility.Collapsed, session?.Pieces.Count > 0 ? Visibility.Visible : Visibility.Collapsed);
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
                sheetByHand = [.. points.Select(session!.ToPixel)];
                _ = Read(fit: false);
                break;
            case Pick.Known when points.Count == 2:
                known = (session!.ToPixel(points[0]), session.ToPixel(points[1]));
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
        if (session is null || pick != Pick.None) return;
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
        if (session is null) return false;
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

    private void Create()
    {
        if (session is not { HasScale: true } || first is null) return;
        var requests = session.Requests();
        if (requests.Count == 0)
        {
            // Solo la foto, a la derecha de lo que ya hay.
            var (min, max) = PhotoWarp.Extent(first.Width, first.Height, session.Plane);
            var right = doc.Bounds() is { } b ? b.Max.X + 50 : 0;
            Backdrops = [first.Straight(session, min, max, 4) with { Move = Affine2.Translation(new Vec2(right - min.X, -min.Y)) }];
            Done = "La foto está de fondo a su tamaño real: calca encima con las herramientas de dibujar. Se esconde en Ver › Mostrar › Foto de fondo.";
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
            Backdrops = [.. requests.Select((r, i) =>
            {
                var points = r.Sides.SelectMany(s => s.Points).ToArray();
                var air = new Vec2(12, 12);
                return first.Straight(session, new Vec2(points.Min(p => p.X), points.Min(p => p.Y)) - air, new Vec2(points.Max(p => p.X), points.Max(p => p.Y)) + air, 4) with { Move = moves[i] };
            })];
        Done = (requests.Count == 1 ? $"«{requests[0].Name}» ya está en el patrón" : $"Hay {requests.Count} piezas nuevas en el patrón")
            + (Backdrops.Count > 0 ? ". La foto queda debajo para calcar las pinzas y las marcas (se esconde en Ver › Mostrar › Foto de fondo)." : ".");
        Close();
    }
}
