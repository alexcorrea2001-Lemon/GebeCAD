using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GebeCAD.App.Chrome;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using Microsoft.Win32;
using static GebeCAD.App.DialogParts;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace GebeCAD.App;

/// <summary>Las fotos (1.1.1): todas las que se quieran, en fila arriba. Con un clic se ve cada una, con sus piezas.</summary>
internal sealed partial class DigitizeWindow
{
    /// <summary>Una foto abierta: su archivo, lo leído de ella y cómo se sabe su tamaño.</summary>
    private sealed class Shot(string path, PhotoFile file, PhotoEntry entry)
    {
        public string FullPath { get; } = path;
        public PhotoFile File { get; } = file;
        public PhotoEntry Entry { get; } = entry;

        /// <summary>0, el folio; 1, una medida; 2, la resolución del escaneo.</summary>
        public int Way { get; set; }
        public PaperSize Paper { get; set; } = PaperSize.A4;
        public IReadOnlyList<Vec2>? SheetByHand { get; set; }
        public (Vec2 A, Vec2 B)? Known { get; set; }
        public string KnownText { get; set; } = "";
        public string DpiText { get; set; } = "";

        /// <summary>El lado que estaba elegido en ella.</summary>
        public (int Piece, int Side)? Selected { get; set; }

        private PhotoBackdrop? straight;
        private PhotoPlane? straightOn;

        public PhotoSession Session => Entry.Session;

        public PhotoScale? Scale => Way switch
        {
            0 => new PhotoScale.Sheet(Paper, SheetByHand),
            1 => Known is { } k && Units.TryParse(KnownText, out var mm) ? new PhotoScale.Known(k.A, k.B, mm) : null,
            _ => double.TryParse(DpiText, out var dpi) ? new PhotoScale.Scan(dpi) : null,
        };

        /// <summary>Se sabe el tamaño pero no ha salido ninguna pieza, o ni siquiera se sabe el tamaño.</summary>
        public bool Fails => !Session.HasScale || Session.Pieces.Count == 0;

        /// <summary>La foto enderezada para enseñarla. Se guarda: al volver a ella sale al momento.</summary>
        public PhotoBackdrop Straight()
        {
            if (straight is { } ready && ReferenceEquals(straightOn, Session.Plane)) return ready;
            var (min, max) = PhotoWarp.Extent(File.Width, File.Height, Session.Plane);
            straightOn = Session.Plane;
            return straight = File.Straight(Session, min, max, 2200 / Math.Max(max.X - min.X, max.Y - min.Y));
        }
    }

    private const double CardWidth = 140;

    private readonly PhotoBatch batch = new();
    private readonly List<Shot> shots = [];
    private readonly StackPanel cards = new() { Orientation = Orientation.Horizontal }, wayRow = new();
    private readonly ScrollViewer cardsScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBlock busyTitle = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) };
    private readonly TextBlock summary = new() { FontSize = 12.5, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly List<string> waiting = [];
    private Shot? now;
    private int opened;
    private bool reading;

    private PhotoSession? session => now?.Session;

    /// <summary>Esta foto solo ayuda a medir otra: se mira, pero las piezas se retocan en aquella.</summary>
    private bool Helping => now?.Entry.Helps is not null;

    // ---------- Para la prueba de humo ----------

    internal int PhotoCount => shots.Count;
    internal int Showing => now is null ? -1 : shots.IndexOf(now);
    internal bool Reading => reading;
    internal string StatusOf(int photo) => Status(shots[photo]).Text;
    internal string Summary => summary.Text;

    /// <summary>Pulsa esa foto de la fila.</summary>
    internal void ShowPhotoAt(int photo) => Look(shots[photo]);

    // ---------- Abrir ----------

    private void ChoosePhotos()
    {
        var dialog = new OpenFileDialog { Filter = PhotoFile.Filter, Multiselect = true, CheckFileExists = true, Title = "Elige las fotos: todas las que quieras" };
        if (dialog.ShowDialog(this) == true) Go(Take(dialog.FileNames));
    }

    /// <summary>Se han soltado archivos en la ventana. Si estaba abierta la de elegir, ya no hace falta.</summary>
    internal void Dropped(string[] files)
    {
        ClosePicker();
        Go(Take(files));
    }

    /// <summary>
    /// Cierra la ventana de Windows de elegir archivos, si está abierta: se puede arrastrar desde ella misma y se quedaba encima. Se le manda el mensaje y se
    /// cierra cuando acabe de soltar.
    /// </summary>
    private void ClosePicker()
    {
        var mine = new WindowInteropHelper(this).Handle;
        EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            var kind = new StringBuilder(16);
            GetClassName(window, kind, kind.Capacity);
            if (kind.ToString() == "#32770" && IsWindowVisible(window) && GetWindow(window, GwOwner) == mine) PostMessage(window, WmClose, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
    }

    private const uint GwOwner = 4, WmClose = 0x0010;

    private delegate bool WindowSeen(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint thread, WindowSeen seen, IntPtr data);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int most);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint which);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

    /// <summary>Añade esas fotos a las que ya hay. De una carpeta se cogen las que tenga dentro.</summary>
    private async Task Take(IReadOnlyList<string> files)
    {
        if (reading)
        {
            waiting.AddRange(files);
            return;
        }
        string[] kinds = [.. PhotoFile.Filter.Split('|')[1].Split(';').Select(k => k[1..])];
        string[] wanted;
        try
        {
            wanted = [.. files.SelectMany(f => Directory.Exists(f) ? Directory.EnumerateFiles(f).Where(i => kinds.Contains(Path.GetExtension(i), StringComparer.OrdinalIgnoreCase)).Order(StringComparer.CurrentCultureIgnoreCase) : (IEnumerable<string>)[f])
                .Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !shots.Any(s => s.FullPath.Equals(f, StringComparison.OrdinalIgnoreCase)))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note(message, $"No se puede abrir la carpeta: {e.Message}", error: true);
            return;
        }
        if (wanted.Length == 0)
        {
            Note(message, files.Count == 1 && !Directory.Exists(files[0]) ? "Esa foto ya está." : "Ahí no hay ninguna foto que no esté ya.", error: true);
            return;
        }
        Work(wanted.Length == 1 ? "Abriendo la foto…" : $"Abriendo {wanted.Length} fotos…");
        var got = new (PhotoFile? File, string Wrong)[wanted.Length];
        await Task.Run(() => Parallel.For(0, wanted.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            try
            {
                var file = PhotoFile.Open(wanted[i]);
                // Se preparan aquí para que la ventana no se pare al enseñarla.
                _ = (file.Image, file.Thumb);
                got[i] = (file, "");
            }
            catch (ArgumentException e)
            {
                got[i] = (null, e.Message);
            }
            catch (OutOfMemoryException)
            {
                got[i] = (null, $"«{Path.GetFileName(wanted[i])}» ya no cabe en la memoria: crea primero las piezas de las que tienes.");
            }
        }));
        Rest();
        Shot[] added = [.. wanted.Zip(got).Where(x => x.Second.File is not null).Select(x => NewShot(x.First, x.Second.File!))];
        string[] wrong = [.. got.Where(g => g.File is null).Select(g => g.Wrong)];
        if (added.Length > 0)
        {
            now = added[0];
            await Read(added, fit: true);
        }
        if (wrong.Length > 0) Note(message, wrong.Length == 1 ? wrong[0] : $"{wrong.Length} archivos no se han podido abrir. {wrong[0]}", error: true);
        if (waiting.Count == 0) return;
        string[] more = [.. waiting];
        waiting.Clear();
        await Take(more);
    }

    private Shot NewShot(string path, PhotoFile file)
    {
        opened++;
        // El nombre del archivo, si dice algo: los de WhatsApp empiezan todos igual.
        var name = Path.GetFileNameWithoutExtension(file.Name).Trim();
        if (name.Length is 0 or > 16) name = $"Foto {opened}";
        var before = now ?? shots.LastOrDefault();
        var shot = new Shot(path, file, batch.Add(name, file.Image, file.Camera, null)) { Paper = before?.Paper ?? PaperSize.A4 };
        if (file.Dpi is { } dpi) (shot.Way, shot.DpiText) = (2, $"{dpi:0}");
        shots.Add(shot);
        return shot;
    }

    private void Remove(Shot shot)
    {
        if (shot.Session.CanUndo && !Helped(shot) && IsVisible && AppDialog.Ask(this, DialogKind.Question, $"¿Quitar «{shot.Entry.Name}»?", "Se pierde lo que has arreglado en sus piezas.", ["Quitar la foto", "Cancelar"], 0, 1) != 0) return;
        StopPicking();
        var at = shots.IndexOf(shot);
        shots.Remove(shot);
        var touched = batch.Remove(shot.Entry).ToHashSet();
        if (now == shot) now = shots.Count == 0 ? null : shots[Math.Min(at, shots.Count - 1)];
        if (now is null)
        {
            Note(message, "");
            Refresh();
            return;
        }
        if (touched.Count > 0) Go(Read([.. shots.Where(s => touched.Contains(s.Entry))], fit: true));
        else Look(now);

        static bool Helped(Shot s) => s.Entry.Helps is not null;
    }

    // ---------- Leer ----------

    /// <summary>Lo pone en marcha sin esperar. Si algo falla de verdad, sale el aviso de siempre: no se pierde callado.</summary>
    private static async void Go(Task work) => await work;

    private void Work(string title)
    {
        reading = true;
        busyTitle.Text = title;
        busy.Visibility = Visibility.Visible;
        top.IsEnabled = options.IsEnabled = create.IsEnabled = false;
    }

    private void Rest()
    {
        reading = false;
        busy.Visibility = Visibility.Collapsed;
        top.IsEnabled = options.IsEnabled = true;
    }

    /// <summary>Vuelve a leer la foto que se ve.</summary>
    private Task Read(bool fit) => now is null ? Task.CompletedTask : Read([now], fit);

    private HashSet<string> Taken => doc.Pieces.Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);

    private async Task Read(IReadOnlyList<Shot> which, bool fit)
    {
        if (which.Count == 0) return;
        var entries = Ready(which);
        await Working(which.Count == 1 ? "Leyendo la foto…" : $"Leyendo {which.Count} fotos…", taken => batch.Read(entries, taken, n =>
        {
            if (which.Count > 1 && n < which.Count) Dispatcher.BeginInvoke(() => busyTitle.Text = $"Leyendo las fotos: {n} de {which.Count}");
        }));
        AfterReading(fit);
    }

    private static PhotoEntry[] Ready(IReadOnlyList<Shot> which)
    {
        foreach (var s in which) s.Entry.Scale = s.Scale;
        return [.. which.Select(s => s.Entry)];
    }

    /// <summary>Hace eso en otro hilo, con el aviso puesto, y deja las fotos listas para enseñarlas.</summary>
    private async Task Working(string title, Action<HashSet<string>> work)
    {
        StopPicking();
        var taken = Taken;
        Shot[] all = [.. shots];
        Work(title);
        try
        {
            await Task.Run(() =>
            {
                work(taken);
                Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = 4 }, s => s.Straight());
            });
        }
        finally
        {
            Rest();
        }
    }

    private void AfterReading(bool fit)
    {
        foreach (var s in shots) if (s.Selected is { } at && (at.Piece >= s.Session.Pieces.Count || at.Side >= s.Session.Pieces[at.Piece].Sides.Count || !s.Session.CanUndo)) s.Selected = null;
        // Mejor empezar por una con piezas que por la que solo ayuda.
        if (now?.Entry.Helps is { } main && fit) now = shots.First(s => s.Entry == main);
        if (now is not null) Look(now, fit);
    }

    /// <summary>Enseña esa foto.</summary>
    private void Look(Shot shot, bool fit = true)
    {
        if (pick != Pick.None) StopPicking();
        if (now is { } before && before != shot) before.Selected = canvas.Selected;
        now = shot;
        shot.Entry.TakeNames();
        var pieces = shot.Session.Pieces;
        var first = Math.Max(0, Enumerable.Range(0, pieces.Count).FirstOrDefault(i => pieces[i].Included));
        (canvas.Selected, canvas.Grabbed) = (shot.Selected ?? (pieces.Count > 0 ? (first, Longest(pieces[first])) : null), null);
        Straighten(fit);
        if (shot.Session.Problem is { } problem) Note(message, shots.Count > 1 ? $"{shot.Entry.Name}: {char.ToLowerInvariant(problem[0])}{problem[1..]}" : problem, error: true);
        else if (shot.Session.HasScale && pieces.Count == 0) Note(message, "No encuentro ninguna pieza de papel. Puedes dejar la foto de fondo y calcarla a mano.", error: true);
        else Note(message, "");
        Refresh();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => (cards.Children.OfType<FrameworkElement>().ElementAtOrDefault(shots.IndexOf(shot)))?.BringIntoView());
    }

    // ---------- Juntar y separar ----------

    /// <summary>Son otras piezas: cada foto pone las suyas.</summary>
    private async Task Separate(Shot shot)
    {
        await Working("Leyendo la foto…", taken => batch.Separate(shot.Entry, taken));
        AfterReading(fit: false);
    }

    private async Task Join(Shot main, Shot helper)
    {
        string? wrong = null;
        await Working("Juntando las dos fotos…", taken => wrong = batch.Join(main.Entry, helper.Entry, taken));
        AfterReading(fit: false);
        if (wrong is not null) Note(message, wrong, error: true);
    }

    // ---------- La fila ----------

    private DockPanel PhotoRow()
    {
        var add = AddCard();
        cardsScroll.Content = cards;
        cardsScroll.PreviewMouseWheel += (_, e) =>
        {
            if (cardsScroll.ScrollableWidth < 1) return;
            cardsScroll.ScrollToHorizontalOffset(cardsScroll.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        // Con muchas, la barra de desplazamiento va por debajo de las tarjetas, no encima.
        cardsScroll.ScrollChanged += (_, _) => cards.Margin = new Thickness(0, 0, 0, cardsScroll.ScrollableWidth > 1 ? 10 : 0);
        DockPanel.SetDock(cardsScroll, Dock.Left);
        DockPanel.SetDock(add, Dock.Left);
        var row = new DockPanel { LastChildFill = false, Children = { cardsScroll, add } };
        // La de añadir va detrás de la última y no se esconde nunca, por muchas fotos que haya.
        row.SizeChanged += (_, _) => cardsScroll.MaxWidth = Math.Max(CardWidth, row.ActualWidth - 122);
        return row;
    }

    /// <summary>Cómo va esa foto, en dos palabras, y la explicación entera.</summary>
    private static (string Text, string Tip, bool Wrong, bool Linked) Status(Shot shot)
    {
        var (entry, session) = (shot.Entry, shot.Session);
        if (entry.Helps is { } main) return ($"Con {main.Name}", $"Es de las mismas piezas que «{main.Name}»: las medidas salen de las dos", false, true);
        if (!session.HasScale)
            return (shot.Way switch { 1 => "Falta la medida", 2 => "Falta la resolución", _ => session.Problem == PhotoReader.NoSheet ? "Falta el folio" : "No se puede leer" }, session.Problem ?? "Todavía no se sabe a qué tamaño está", true, false);
        if (session.Pieces.Count == 0) return ("Sin piezas", "No se encuentra ninguna pieza de papel", true, false);
        if (entry.Helper is { } helper) return ($"Con {helper.Name}", $"«{helper.Name}» es de las mismas piezas: las medidas salen de las dos", false, true);
        var (on, all) = (session.Pieces.Count(p => p.Included), session.Pieces.Count);
        if (entry.Repeats is { } same && on == 0) return ("Repetida", $"Sus piezas ya están en «{same.Name}»", false, false);
        return (on == all ? all == 1 ? "1 pieza" : $"{all} piezas" : $"{on} de {all} {(all == 1 ? "pieza" : "piezas")}", on == all ? "Se crean todas" : "Las que no están marcadas no se crean", false, false);
    }

    private Border Card(Shot shot)
    {
        var on = shot == now;
        var (text, tip, wrong, linked) = Status(shot);
        var ink = wrong ? Res("WarnBrush") : on ? Res("AccentTextBrush") : Res("MutedTextBrush");
        var glyph = (Style)Application.Current.FindResource("GlyphOnly");
        var remove = new Button
        {
            Style = RowStyle, Focusable = true, Margin = new Thickness(0, -6, -10, -6), ToolTip = "Quitar esta foto", Tag = "remove" + shots.IndexOf(shot),
            Content = new TextBlock { Style = glyph, Text = "\uE711", FontSize = 10, Foreground = Res("MutedTextBrush") },
        };
        AutomationProperties.SetName(remove, "Quitar " + shot.Entry.Name);
        remove.Click += (_, e) =>
        {
            e.Handled = true;
            Remove(shot);
        };
        DockPanel.SetDock(remove, Dock.Right);
        var head = new DockPanel { Children = { remove, new TextBlock { Text = shot.Entry.Name, FontWeight = FontWeights.SemiBold, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = on ? Res("AccentTextBrush") : Res("TextBrush") } } };
        var state = new StackPanel { Orientation = Orientation.Horizontal };
        if (wrong || linked) state.Children.Add(new TextBlock { Style = glyph, Text = wrong ? "\uE7BA" : "\uE71B", FontSize = 11, Foreground = ink, Margin = new Thickness(0, 1, 5, 0) });
        state.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = ink, MaxWidth = 100, TextTrimming = TextTrimming.CharacterEllipsis });
        var press = new Button
        {
            Style = RowStyle, Focusable = true, Tag = on ? "on" : null, ToolTip = $"{shot.File.Name}\n{tip}.",
            Content = new StackPanel
            {
                Children =
                {
                    head,
                    new Border { Height = 46, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 5, 0, 5), Background = new ImageBrush(shot.File.Thumb) { Stretch = Stretch.UniformToFill } },
                    state,
                },
            },
        };
        AutomationProperties.SetName(press, $"{shot.Entry.Name}: {text}");
        press.Click += (_, _) =>
        {
            if (shot != now) Look(shot);
        };
        return new Border
        {
            Width = CardWidth, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(on ? 1.6 : 1), BorderBrush = Res(on ? "AccentBrush" : "CardBorderBrush"), Margin = new Thickness(0, 0, shot == shots[^1] ? 0 : 9, 0), Child = press,
        };
    }

    /// <summary>El hueco para más fotos.</summary>
    private Button AddCard()
    {
        var b = new Button
        {
            Style = RowStyle, Focusable = true, Tag = "add", Width = 104, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(9, 0, 0, 0),
            ToolTip = "Más fotos, de otras piezas o de las mismas. También puedes arrastrarlas aquí.\nCon dos de las mismas piezas (moviendo el folio y girando un poco el papel) se mide el doble de bien.",
            Content = new Grid
            {
                Margin = new Thickness(-9, -5, -9, -5), MinHeight = 102,
                Children =
                {
                    new Rectangle { RadiusX = 6, RadiusY = 6, Stroke = Res("AccentBrush"), StrokeThickness = 1.3, StrokeDashArray = new DoubleCollection { 4, 3 } },
                    new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new TextBlock { Text = "+", FontSize = 22, Foreground = Res("AccentTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -6, 0, 0) },
                            new TextBlock { Text = "Añadir o\nsoltar fotos", FontSize = 12, Foreground = Res("AccentTextBrush"), TextAlignment = TextAlignment.Center },
                        },
                    },
                },
            },
        };
        AutomationProperties.SetName(b, "Añadir fotos");
        b.Click += (_, _) => ChoosePhotos();
        return b;
    }

    /// <summary>Si esta foto va con otra, y cómo cambiarlo. Con una sola foto no hay nada que decir.</summary>
    private StackPanel? Together()
    {
        if (now is not { } shot || shots.Count < 2) return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 40, Margin = new Thickness(8, 0, 0, 8) };
        void Say(string text) => row.Children.Add(new TextBlock { Text = text, FontSize = 12.5, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        void Do(string text, Action action, string tag, string tip)
        {
            var link = Link(text, action, tag);
            (link.Margin, link.VerticalAlignment, link.ToolTip) = (new Thickness(-6, 0, 6, 0), VerticalAlignment.Center, tip);
            row.Children.Add(link);
        }
        if ((shot.Entry.Helps ?? shot.Entry.Helper) is { } pair)
        {
            Say($"Mide junto con «{pair.Name}»");
            Do("Son otras piezas", () => Go(Separate(shot.Entry.Helps is not null ? shot : shots.First(s => s.Entry == pair))), "apart", "Separa las dos fotos: cada una pone sus piezas");
        }
        else if (shot.Entry.Repeats is { } same)
        {
            Say($"Repite piezas de «{same.Name}»");
            Do("Son otras piezas", () => Go(Separate(shot)), "apart", "Marca las piezas de esta foto para crearlas también");
        }
        else if (shot is { Way: 0, Session.HasScale: true })
            Do("Son las mismas piezas que…", () => PickPartner(shot, (UIElement)row.Children[^1]), "same", "Junta esta foto con otra de las mismas piezas, para medir mejor");
        return row.Children.Count == 0 ? null : row;
    }

    private void PickPartner(Shot shot, UIElement under)
    {
        var menu = new ContextMenu { PlacementTarget = under, Placement = PlacementMode.Bottom };
        foreach (var other in shots.Where(s => s != shot && s.Way == 0))
        {
            var item = new MenuItem { Header = other.Entry.Name, Icon = new Image { Source = other.File.Thumb, Width = 28, Height = 20, Stretch = Stretch.UniformToFill } };
            // Manda la que lleva más piezas; si llevan las mismas, la que ya estaba.
            var main = other.Session.Pieces.Count > shot.Session.Pieces.Count || (other.Session.Pieces.Count == shot.Session.Pieces.Count && shots.IndexOf(other) < shots.IndexOf(shot)) ? other : shot;
            item.Click += (_, _) => Go(Join(main, main == shot ? other : shot));
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.IsOpen = true;
    }

    /// <summary>Lo que se lee a la derecha cuando la foto que se ve solo ayuda a otra.</summary>
    private StackPanel HelperPanel(Shot main) => new()
    {
        Children =
        {
            new TextBlock { Text = $"Ayuda a medir «{main.Entry.Name}»", FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) },
            Words("Las dos fotos son de las mismas piezas, y las medidas salen de las dos. Las piezas se repasan y se crean en la otra."),
            Small($"Ver «{main.Entry.Name}»", () => Look(main), "main"),
        },
    };

    /// <summary>Cuántas piezas van a salir de todas las fotos, y si queda alguna por arreglar.</summary>
    private void Summarize(int pieces)
    {
        summary.Visibility = shots.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (shots.Count < 2) return;
        var (used, wrong) = (shots.Count(s => s.Entry.Wanted.Count > 0), shots.Count(s => s.Fails && s.Entry.Helps is null));
        summary.Text = $"{(pieces == 1 ? "1 pieza" : $"{pieces} piezas")} de {(used == 1 ? "1 foto" : $"{used} fotos")}.{(wrong == 0 ? "" : wrong == 1 ? " Falta 1 foto por arreglar." : $" Faltan {wrong} fotos por arreglar.")}";
        summary.Foreground = Res(wrong > 0 ? "WarnBrush" : "MutedTextBrush");
        summary.ToolTip = summary.Text;
    }
}
