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
/// «Digitalizar foto» (0.50): a la izquierda lo que se elige y a la derecha la foto enderezada con las piezas encontradas encima. Las piezas entran en
/// el patrón que está abierto y la foto se queda debajo, para calcar las pinzas y lo que haya dibujado dentro.
/// </summary>
internal sealed class DigitizeWindow : Window
{
    /// <summary>Qué se está marcando con clics en la foto.</summary>
    private enum Pick
    {
        None,
        Sheet,
        Known,
        Grain,
        Corner,
    }

    private readonly PatternDocument doc;
    private readonly Func<ICommand, string?> run;
    private readonly PhotoCanvas canvas = new();
    private readonly StackPanel options = new();
    private readonly ScrollViewer scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock message = Message();
    private readonly TextBlock hint = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
    private readonly Border hintBar, busy, welcome, zoom;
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
        hintBar = new Border { Background = Solid(0xF0E8590C), CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(20, 14, 20, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed, Child = hint };
        busy = new Border
        {
            Background = Solid(0x66000000), Visibility = Visibility.Collapsed,
            Child = new Border
            {
                Background = Res("CardBrush"), CornerRadius = new CornerRadius(9), Padding = new Thickness(26, 18, 26, 20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Width = 270, Children = { new TextBlock { Text = "Buscando el papel en la foto…", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) }, new ProgressBar { IsIndeterminate = true, Height = 5 } } },
            },
        };
        welcome = Welcome();
        zoom = ZoomPill();
        canvas.SideClicked += Choose;
        canvas.Picked += PointPicked;
        canvas.SheetMoved += c =>
        {
            sheetByHand = c;
            _ = Read(fit: false);
        };

        scroller.Content = new Border { Padding = new Thickness(18, 16, 12, 8), Child = options };
        var left = new Border
        {
            Width = 366, Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0),
            Child = scroller,
        };
        DockPanel.SetDock(left, Dock.Left);
        var row = new DockPanel { LastChildFill = false };
        foreach (var b in new[] { cancel, create })
        {
            b.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        row.Children.Add(keepPhoto);
        var foot = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 10, 18, 12), Child = new StackPanel { Children = { message, row } } };
        DockPanel.SetDock(foot, Dock.Bottom);
        Content = new DockPanel { Children = { foot, left, new Grid { Children = { canvas, zoom, hintBar, welcome, busy } } } };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || pick == Pick.None) return;
            StopPicking();
            e.Handled = true;
        };
        Refresh();
    }

    private static Brush Solid(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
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

    internal bool Press(string button) => Find<Button>(options, b => b.Tag as string == button) is { } found && Clicked(found);

    internal TextBox? BoxOf(string name) => Find<TextBox>(options, b => b.Tag as string == name);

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

    internal void ScrollDown() => scroller.ScrollToEnd();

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
        options.IsEnabled = create.IsEnabled = false;
        var other = second;
        var scale = ScaleNow();
        await Task.Run(() =>
        {
            (reading.Second, reading.Scale) = (other?.Image, scale);
            reading.Read();
        });
        busy.Visibility = Visibility.Collapsed;
        options.IsEnabled = true;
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
        canvas.Selected = session.Pieces.Count > 0 ? (0, Longest(session.Pieces[0])) : null;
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
        canvas.Show(session, first.Straight(session.Plane, min, max, 2200 / Math.Max(max.X - min.X, max.Y - min.Y)), fit);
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
        hintBar.Visibility = Visibility.Visible;
        (canvas.Picking, canvas.Points) = (true, []);
        canvas.InvalidateVisual();
        canvas.Focus();
    }

    private void StopPicking()
    {
        pick = Pick.None;
        points.Clear();
        hintBar.Visibility = Visibility.Collapsed;
        (canvas.Picking, canvas.Points) = (false, []);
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
                sheetByHand = [.. points.Select(session!.Plane.ToPixel)];
                _ = Read(fit: false);
                break;
            case Pick.Known when points.Count == 2:
                known = (session!.Plane.ToPixel(points[0]), session.Plane.ToPixel(points[1]));
                StopPicking();
                Refresh();
                BoxOf("known")?.Focus();
                break;
            case Pick.Grain when points.Count == 2:
                if (piece is not null) piece.Grain = (points[0], points[1]);
                StopPicking();
                Refresh();
                break;
            case Pick.Corner:
                Try(() => piece!.Split(canvas.Selected!.Value.Side, mm));
                StopPicking();
                Refresh();
                break;
        }
    }

    private void Choose(int piece, int side)
    {
        canvas.Selected = (piece, side);
        canvas.InvalidateVisual();
        Refresh();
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

    // ---------- Panel de la izquierda ----------

    private void Refresh()
    {
        options.Children.Clear();
        welcome.Visibility = HasPhoto ? Visibility.Collapsed : Visibility.Visible;
        zoom.Visibility = keepPhoto.Visibility = HasPhoto ? Visibility.Visible : Visibility.Collapsed;
        canvas.SheetVisible = way == 0;
        var ready = session?.HasScale == true;
        var chosen = session?.Pieces.Count(p => p.Included) ?? 0;
        create.IsEnabled = ready;
        create.Content = chosen > 1 ? $"Crear las {chosen} piezas" : chosen == 1 ? "Crear la pieza" : "Poner la foto de fondo";
        if (!HasPhoto)
        {
            options.Children.Add(Section("Cómo funciona", Words("Haz una foto del patrón de papel con un folio al lado. La app endereza la foto, encuentra las piezas y las pone a su tamaño real, con sus curvas, sus esquinas y el margen de costura.")));
            options.Children.Add(Section("Con dos fotos mide mejor", Words("Haz dos fotos de las mismas piezas, moviendo el folio y girando un poco la pieza entre una y otra. En nuestras pruebas, el error baja de unos 5 mm a menos de 2 en una pieza de medio metro.")));
            return;
        }
        options.Children.Add(PhotoSection());
        options.Children.Add(ScaleSection());
        if (session is null || session.Pieces.Count == 0) return;
        options.Children.Add(PiecesSection());
        if (canvas.Selected is { } s && session.Pieces[s.Piece] is { Included: true } piece)
        {
            options.Children.Add(SideSection(piece, s.Side));
            options.Children.Add(GrainSection(piece));
        }
    }

    private static StackPanel Section(string title, params UIElement[] items)
    {
        var part = new StackPanel { Margin = new Thickness(0, 0, 6, 18), Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) } } };
        foreach (var i in items) part.Children.Add(i);
        return part;
    }

    private static TextBlock Words(string text) => new() { Text = text, FontSize = 12.5, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, LineHeight = 18, Margin = new Thickness(0, 0, 0, 6) };

    private static Button Small(string text, Action action, string? tag = null, string? tip = null)
    {
        var b = Btn(text, action, tip);
        (b.Padding, b.Tag, b.Margin) = (new Thickness(10, 4, 10, 4), tag, new Thickness(0, 0, 6, 6));
        return b;
    }

    private static WrapPanel Row(params UIElement[] items)
    {
        var row = new WrapPanel();
        foreach (var i in items) row.Children.Add(i);
        return row;
    }

    private StackPanel PhotoSection()
    {
        UIElement Line(PhotoFile file, string what, Button action)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(action, Dock.Right);
            action.Margin = new Thickness(8, 0, 0, 0);
            line.Children.Add(action);
            var icon = PlotWindow.Glyph("IconShowPhoto", 20);
            icon.Margin = new Thickness(0, 0, 9, 0);
            line.Children.Add(icon);
            line.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children = { new TextBlock { Text = file.Name, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = file.Name }, new TextBlock { Text = what, FontSize = 11, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap } },
            });
            return line;
        }
        var part = Section(second is null ? "Foto" : "Fotos", Line(first!, second is null ? "Se ve enderezada, como desde arriba" : "La que se ve, enderezada", Small("Cambiar…", ChoosePhotos)));
        if (second is not null)
            part.Children.Add(Line(second, session?.UsesBoth == true ? "Las medidas salen de las dos" : "No se está usando", Small("Quitar", () =>
            {
                second = null;
                _ = Read(fit: false);
            })));
        else if (way == 0)
        {
            part.Children.Add(Row(Small("Añadir otra foto de lo mismo…", AddPhoto, "second")));
            part.Children.Add(Words("Con otra foto de las mismas piezas y el folio en otro sitio, mide mejor."));
        }
        return part;
    }

    private StackPanel ScaleSection()
    {
        RadioButton Option(string text, string icon, int value)
        {
            var o = PlotWindow.Picked(text, icon, null);
            (o.Padding, o.IsChecked) = (new Thickness(4, 7, 4, 7), way == value);
            o.Checked += (_, _) =>
            {
                way = value;
                if (ScaleNow() is not null) _ = Read(fit: true);
                else
                {
                    StopPicking();
                    Refresh();
                    create.IsEnabled = false;
                }
            };
            return o;
        }
        var part = Section("Tamaño real", new UniformGrid { Rows = 1, Children = { Option("Folio", "IconSheetBeside", 0), Option("Medida", "IconKnownLength", 1), Option("Escaneo", "IconScan", 2) } });
        switch (way)
        {
            case 0:
                var sizes = new ComboBox { Width = 96, Margin = new Thickness(0, 0, 8, 6), VerticalAlignment = VerticalAlignment.Top };
                foreach (var s in PaperSize.All) sizes.Items.Add(s.Name);
                sizes.SelectedItem = paper.Name;
                sizes.SelectionChanged += (_, _) =>
                {
                    paper = PaperSize.All[sizes.SelectedIndex];
                    _ = Read(fit: false);
                };
                part.Children.Add(Row(sizes, Small("Marcar sus esquinas", () => StartPicking(Pick.Sheet, "Pulsa las cuatro esquinas del folio, una detrás de otra."), "sheet", "Si no lo encuentra solo, o lo ha confundido con otra cosa")));
                if (session?.HasScale == true) part.Children.Add(Words("Si una esquina verde no cae en la del folio, arrástrala."));
                break;
            case 1:
                part.Children.Add(Words("La foto tiene que estar hecha recta, desde arriba. Marca dos puntos y escribe cuánto hay entre ellos."));
                part.Children.Add(Row(Small(known is null ? "Marcar los dos puntos" : "Marcarlos otra vez", () => StartPicking(Pick.Known, "Pulsa los dos puntos de los que sabes la medida."), "mark")));
                if (known is not null) part.Children.Add(Written("known", $"Entre los dos hay ({Units.Symbol})", knownText, t => knownText = t));
                break;
            default:
                part.Children.Add(Written("dpi", "Resolución del escaneo (puntos por pulgada)", dpiText, t => dpiText = t));
                part.Children.Add(Words("Es la que se eligió al escanear: 150, 200, 300… Si el papel es blanco sobre blanco no se encuentra el borde, pero la foto queda a su tamaño para calcarla."));
                break;
        }
        return part;

        StackPanel Written(string tag, string caption, string text, Action<string> set)
        {
            var box = Box(text, 110);
            box.Tag = tag;
            void Apply()
            {
                set(box.Text.Trim());
                if (ScaleNow() is null) Note(message, tag == "dpi" ? "Escribe la resolución con un número, por ejemplo 200." : $"Escribe la medida en {Units.Symbol}.", error: true);
                else _ = Read(fit: true);
            }
            box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Apply();
            };
            var button = Small("Aplicar", Apply, tag + "Apply");
            button.Margin = new Thickness(8, 0, 0, 0);
            return new StackPanel { Margin = new Thickness(0, 2, 0, 8), Children = { Caption(caption), new StackPanel { Orientation = Orientation.Horizontal, Children = { box, button } } } };
        }
    }

    private StackPanel PiecesSection()
    {
        var part = Section(session!.Pieces.Count == 1 ? "Pieza" : $"Piezas ({session.Pieces.Count})");
        for (var i = 0; i < session.Pieces.Count; i++)
        {
            var (index, piece) = (i, session.Pieces[i]);
            var name = Box(piece.Name);
            name.Tag = "name" + i;
            name.TextChanged += (_, _) =>
            {
                piece.Name = name.Text;
                canvas.InvalidateVisual();
            };
            name.GotKeyboardFocus += (_, _) =>
            {
                if (canvas.Selected?.Piece == index) return;
                canvas.Selected = (index, Longest(piece));
                canvas.InvalidateVisual();
            };
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (session.Pieces.Count > 1)
            {
                var on = new CheckBox { IsChecked = piece.Included, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), MinWidth = 0, ToolTip = "Crear esta pieza" };
                on.Click += (_, _) =>
                {
                    piece.Included = on.IsChecked == true;
                    canvas.InvalidateVisual();
                    Refresh();
                };
                line.Children.Add(on);
            }
            line.Children.Add(name);
            part.Children.Add(line);
            if (piece.CutOff) part.Children.Add(Warn("Esta pieza se sale de la foto."));
        }
        var bumps = session.Pieces.Where(p => p.Included).Sum(p => p.Smoothed.Count);
        if (bumps > 0) part.Children.Add(Words(bumps == 1 ? "Círculo naranja: ahí el borde tenía un bulto (un reflejo o un trozo de celo) y lo he quitado. Míralo." : "Círculos naranjas: ahí el borde tenía un bulto (un reflejo o un trozo de celo) y lo he quitado. Míralos."));
        var notches = session.Pieces.Where(p => p.Included).Sum(p => p.Notches.Count);
        if (notches > 0) part.Children.Add(Words(notches == 1 ? "Punto naranja: un piquete cortado en el papel." : "Puntos naranjas: piquetes cortados en el papel."));
        return part;
    }

    private static TextBlock Warn(string text) => new() { Text = text, FontSize = 12, Foreground = Res("WarnBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };

    private StackPanel SideSection(DigitizedPiece piece, int side)
    {
        var part = Section("Lado elegido");
        var line = piece.Sides[side];
        part.Children.Add(new TextBlock { Text = $"{Units.Format(line.LengthMm)} {Units.Symbol}", FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, -4, 0, 2) });
        part.Children.Add(Words(session!.Pieces.Count == 1 && piece.Sides.Count > 1 ? "Pulsa otro lado en la foto para elegirlo." : "Pulsa cualquier lado en la foto para elegirlo."));

        TextBox Value(string tag, double? mm, Action<double> set, string button, string caption, Panel into, Button? more = null)
        {
            var box = Box(mm is { } v ? Units.Format(v) : "", 82);
            box.Tag = tag;
            void Apply()
            {
                if (!Units.TryParse(box.Text, out var value)) Note(message, $"Escribe la medida en {Units.Symbol}.", error: true);
                else if (Try(() => set(value))) Refresh();
            }
            box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Apply();
            };
            var press = Small(button, Apply, tag + "Apply");
            press.Margin = new Thickness(8, 0, 6, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, press } };
            if (more is not null)
            {
                more.Margin = new Thickness(0, 0, 6, 0);
                row.Children.Add(more);
            }
            into.Children.Add(new StackPanel { Margin = new Thickness(0, 2, 0, 9), Children = { Caption(caption), row } });
            return box;
        }

        TextBox margin = null!;
        margin = Value("margin", piece.Margins[side], mm => piece.SetMargin(side, mm, false), "Solo aquí", $"Margen de costura que ya lleva ({Units.Symbol})", part, Small("En todos", () =>
        {
            if (!Units.TryParse(margin.Text, out var mm)) Note(message, $"Escribe el margen en {Units.Symbol}.", error: true);
            else if (Try(() => piece.SetMargin(side, mm, true))) Refresh();
        }, "marginAll"));
        part.Children.Add(Words(piece.MarginSeen ? "Medido por la raya de lápiz. El borde del papel es la línea de corte." : "No veo la raya de la costura. Si el papel lleva margen, escríbelo: su borde es la línea de corte."));

        var straight = new CheckBox { Content = "Es recto", IsChecked = line.IsStraight, Margin = new Thickness(0, 0, 0, 2) };
        straight.Click += (_, _) =>
        {
            piece.SetStraight(side, straight.IsChecked == true);
            canvas.InvalidateVisual();
            Refresh();
        };
        var fold = new CheckBox { Content = "Va al doblez de la tela (es media pieza)", IsChecked = piece.FoldSide == side, IsEnabled = line.IsStraight, Margin = new Thickness(0, 0, 0, 6), ToolTip = "La otra mitad se hace sola, como con «Pieza simétrica»" };
        fold.Click += (_, _) =>
        {
            piece.FoldSide = fold.IsChecked == true ? side : null;
            canvas.InvalidateVisual();
        };
        part.Children.Add(straight);
        part.Children.Add(fold);
        part.Children.Add(Row(
            Small("Quitar una esquina", () =>
            {
                // De las dos esquinas del lado, se quita la que menos gira.
                var join = Turn(piece, side) <= Turn(piece, (side + piece.Sides.Count - 1) % piece.Sides.Count) ? side : (side + piece.Sides.Count - 1) % piece.Sides.Count;
                if (Try(() => canvas.Selected = (canvas.Selected!.Value.Piece, piece.Join(join)))) Refresh();
            }, "join", "Junta este lado con el de al lado por la esquina que menos gira"),
            Small("Poner una esquina", () => StartPicking(Pick.Corner, "Pulsa en el lado elegido, donde va la esquina."), "split")));

        Value("real", null, mm =>
        {
            session.Adjust(piece, side, mm);
            Straighten(fit: false);
        }, "Ajustar", $"¿Lo has medido con la cinta? ({Units.Symbol})", part);
        part.Children.Add(Words("Escribe lo que mide de verdad y toda la foto se ajusta a esa medida."));
        return part;
    }

    /// <summary>Cuánto gira el borde entre ese lado y el siguiente (grados).</summary>
    private static double Turn(DigitizedPiece piece, int side)
    {
        var (a, b) = (piece.Sides[side].Points, piece.Sides[(side + 1) % piece.Sides.Count].Points);
        var (u, v) = (a[^1] - a[^2], b[1] - b[0]);
        return Math.Abs(Math.Atan2(u.Cross(v), u.Dot(v))) * 180 / Math.PI;
    }

    private StackPanel GrainSection(DigitizedPiece piece)
    {
        var row = Row(Small(piece.Grain is null ? "Marcar la flecha" : "Marcarla otra vez", () => StartPicking(Pick.Grain, "Pulsa donde empieza la flecha del hilo y luego en su punta."), "grain"));
        if (piece.Grain is not null)
            row.Children.Add(Small("Quitar", () =>
            {
                piece.Grain = null;
                canvas.InvalidateVisual();
                Refresh();
            }));
        return Section("Hilo", row, Words(piece.Grain is null ? "Sin marcarla, el hilo queda horizontal tal como está la foto." : "La pieza se girará para que el hilo quede horizontal."));
    }

    private Border ZoomPill()
    {
        Button One(string text, Action action, string tip)
        {
            var b = new Button { Content = new TextBlock { Text = text, FontSize = 13, TextAlignment = TextAlignment.Center, MinWidth = 12 }, Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => action();
            return b;
        }
        return new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(2), Margin = new Thickness(0, 0, 14, 10),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { One("−", () => canvas.Zoom(1 / 1.3), "Alejar"), One("+", () => canvas.Zoom(1.3), "Acercar"), One("Verla entera", canvas.Fit, "También con doble clic en la foto") } },
        };
    }

    /// <summary>Lo que se ve antes de elegir la foto: cómo hacerla.</summary>
    private Border Welcome()
    {
        UIElement Tip(string number, string title, string text) => new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Res("AccentSoftBrush"), Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top, Child = new TextBlock { Text = number, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } },
                new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14 }, new TextBlock { Text = text, FontSize = 12.5, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap } } },
            },
        };
        var icon = PlotWindow.Glyph("IconDigitize", 54, 1.6);
        icon.Margin = new Thickness(0, 0, 0, 12);
        var open = PrimaryBtn("Elegir la foto…", ChoosePhotos);
        (open.HorizontalAlignment, open.Padding, open.IsDefault, open.Margin) = (HorizontalAlignment.Left, new Thickness(20, 7, 20, 7), false, new Thickness(40, 4, 0, 0));
        return new Border
        {
            Background = Res("SegmentBackBrush"),
            Child = new Border
            {
                Width = 500, Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(32, 26, 32, 28), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Children =
                    {
                        icon,
                        new TextBlock { Text = "Del patrón de papel a la pantalla", FontSize = 21, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 18) },
                        Tip("1", "Pon un folio A4 al lado", "Entero, separado de las piezas y sin nada encima."),
                        Tip("2", "Deja el papel bien plano", "Pon algo de peso en las puntas y en los dobleces, sin tapar el borde."),
                        Tip("3", "Haz la foto desde arriba", "Con el móvil lo más plano posible, en un suelo o una mesa más oscuros que el papel y sin reflejos."),
                        open,
                    },
                },
            },
        };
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
            Backdrops = [first.Straight(session.Plane, min, max, 4) with { Move = Affine2.Translation(new Vec2(right - min.X, -min.Y)) }];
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
                return first.Straight(session.Plane, new Vec2(points.Min(p => p.X), points.Min(p => p.Y)) - air, new Vec2(points.Max(p => p.X), points.Max(p => p.Y)) + air, 4) with { Move = moves[i] };
            })];
        Done = (requests.Count == 1 ? $"«{requests[0].Name}» ya está en el patrón" : $"Hay {requests.Count} piezas nuevas en el patrón")
            + (Backdrops.Count > 0 ? ". La foto queda debajo para calcar las pinzas y las marcas (se esconde en Ver › Mostrar › Foto de fondo)." : ".");
        Close();
    }
}
