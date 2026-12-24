using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using Shape = System.Windows.Shapes;

namespace GebeCAD.App;

/// <summary>
/// «Otros modelos» de la marcada (0.51): qué patrones se cortan juntos. Arriba, la tela con las piezas de cada modelo en su color, que cambia mientras se
/// escribe; a la izquierda, los modelos, y a la derecha, el elegido: sus piezas, cuántas prendas de cada talla y con qué tela va cada uno de sus tejidos.
/// </summary>
internal sealed class MarkerModelsWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private const string NotHere = "No se corta aquí";

    /// <summary>El patrón que se está añadiendo y aún no está en la marcada.</summary>
    private const int Draft = -1;

    private readonly Func<PatternDocument> document;
    private readonly Func<string?> pickFile;
    private readonly Func<string, PatternDocument?> open;
    private readonly Func<MarkerSet, string, string?> apply;
    private readonly ModelsCloth cloth = new() { Height = 178 };
    private readonly TextBlock garments = new() { FontSize = 30, FontWeight = FontWeights.SemiBold, LineHeight = 34, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
    private readonly TextBlock together = Muted("", 12.5);
    private readonly StackPanel legend = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly WrapPanel fabricChips = new();
    private readonly StackPanel list = new();
    private readonly ScrollViewer details = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly StackPanel buttons = new() { Orientation = Orientation.Horizontal };
    private readonly ContentControl leftButton = new() { Focusable = false, Margin = new Thickness(0, 0, 14, 0) };
    private readonly TextBlock message = Message();
    private (PatternDocument Doc, string Path)? draft;
    private int chosen;
    private readonly MarkerKey[] cloths;
    private MarkerKey fabric;

    /// <summary>En cuál de sus variantes viene el elegido (0.52).</summary>
    private int variant;
    private readonly ContentControl piecesPart = new() { Focusable = false };

    // Lo que se escribe del modelo elegido.
    private TextBox? name;
    private readonly List<TextBox> quantities = [];
    private readonly List<(string Theirs, ComboBox Here)> fabrics = [];
    private readonly List<(TextBlock Text, string Fabric, int Many)> cutWith = [];
    private readonly TextBlock sum = Muted("", 12.5);
    private ToggleButton? attach;
    private Button? save;
    private bool dirty, filling;

    public MarkerModelsWindow(Func<PatternDocument> document, Func<string?> pickFile, Func<string, PatternDocument?> open, Func<MarkerSet, string, string?> apply)
    {
        (this.document, this.pickFile, this.open, this.apply) = (document, pickFile, open, apply);
        Setup(this, "Modelos que se cortan juntos", 1000);
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (860, 560);
        Height = Math.Min(850, SystemParameters.WorkArea.Height - 40);
        FontSize = 13;
        Foreground = Res("TextBrush");
        // Si las marcadas salen de repartir una orden, lo que se cambia aquí es de la que se ve: las demás llevan lo suyo.
        fabric = document().Marker.Key;
        cloths = document().IsPlanned ? [fabric] : [.. document().MarkerKeys];
        cloth.Picked += model => Choose(model);

        var top = Band();
        DockPanel.SetDock(top, Dock.Top);
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        var side = new Border
        {
            Width = 296, BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(18, 16, 10, 8),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list },
        };
        DockPanel.SetDock(side, Dock.Left);
        Content = new DockPanel { Children = { top, foot, side, details } };
        chosen = document().Guests.LastOrDefault()?.Number ?? 0;
        Rebuild();
    }

    internal string Says => message.Text;
    internal int Listed => list.Children.OfType<RadioButton>().Count();

    /// <summary>Piezas de un modelo que se ven en la tela de arriba (prueba de humo).</summary>
    internal int OnCloth(int model) => cloth.CountOf(model);

    /// <summary>La referencia del modelo o, si no la tiene, el nombre del archivo.</summary>
    private static string TitleOf(PatternDocument model, string path) => model.Model.Reference.Trim() is { Length: > 0 } reference ? reference : Path.GetFileNameWithoutExtension(path);

    private static TextBlock Muted(string text, double size = 12) => new() { Text = text, FontSize = size, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap };

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    /// <summary>El número con el que saldrá el que se está añadiendo.</summary>
    private int NextNumber => document().Guests.Select(g => g.Number).DefaultIfEmpty(0).Max() + 1;

    private int ColorNumber(int model) => model == Draft ? NextNumber : model;

    // ---------- Arriba: la tela ----------

    /// <summary>Cuántas prendas, de qué modelos, y la tela con sus piezas.</summary>
    private Border Band()
    {
        var words = new StackPanel { Width = 232, Margin = new Thickness(0, 0, 20, 0), Children = { Muted("Se cortan juntas", 12.5), garments, together, legend } };
        DockPanel.SetDock(words, Dock.Left);
        fabricChips.Margin = new Thickness(0, 0, 0, 4);
        var picture = new StackPanel { Children = { fabricChips, cloth } };
        foreach (var f in cloths)
        {
            var chip = new RadioButton { Style = (Style)FindResource("PlotChip"), GroupName = "tela", Content = document().NameOf(f), Padding = new Thickness(11, 4, 11, 4), IsChecked = f == fabric, ToolTip = $"Ver la tela de {document().NameOf(f)}" };
            chip.Checked += (_, _) =>
            {
                fabric = f;
                ShowCloth();
            };
            fabricChips.Children.Add(chip);
        }
        fabricChips.Visibility = fabricChips.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        return new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 16, 22, 10), Child = new DockPanel { Children = { words, picture } } };
    }

    /// <summary>Cómo quedaría con lo que hay escrito ahora mismo; si algo no vale, como está.</summary>
    private void ShowCloth()
    {
        var typed = quantities.Select(q => int.TryParse(q.Text.Trim(), NumberStyles.None, Es, out var n) ? n : 0).Sum();
        sum.Text = typed == 0 ? "ninguna todavía" : Count(typed, "prenda", "prendas") + " en total";
        foreach (var (text, theirs, many) in cutWith)
        {
            var here = fabrics.FirstOrDefault(f => f.Theirs == theirs).Here?.SelectedItem as string ?? theirs;
            text.Text = here == NotHere ? "no se corta" : $"×{many} en {here}";
        }
        var doc = document();
        try
        {
            if (Pending() is { } now) doc = MarkerModels.Applied(doc, now);
        }
        catch (ArgumentException)
        {
            // Lo que falta o sobra se dice al guardar: mientras se escribe, no.
            if (chosen == Draft) return;
        }
        var marker = doc.MarkerOf(fabric);
        cloth.Show(doc, fabric, ColorNumber(chosen));
        var models = MarkerGeometry.ModelsIn(doc, marker).Where(m => marker.Quantities(m.Number).Sum() > 0 || m.Number == ColorNumber(chosen)).ToArray();
        var worn = models.Count(m => marker.Quantities(m.Number).Sum() > 0);
        var needed = MarkerGeometry.RequiredInstances(doc, marker).GroupBy(MarkerBook.ModelOf).ToDictionary(g => g.Key, g => g.Count());
        var total = models.Sum(m => marker.Quantities(m.Number).Sum());
        garments.Text = Count(total, "prenda", "prendas");
        together.Text = $"{(worn <= 1 ? "de un solo modelo" : $"de {worn} modelos")}, con {Count(needed.Values.Sum(), "pieza", "piezas")} en {doc.NameOf(fabric)}";
        legend.Children.Clear();
        foreach (var m in models)
            legend.Children.Add(new DockPanel
            {
                Margin = new Thickness(0, 0, 0, 5),
                Children =
                {
                    Dot(m.Number),
                    Right(Muted(Count(marker.Quantities(m.Number).Sum(), "prenda", "prendas"), 12.5)),
                    new TextBlock { Text = m.Name, FontSize = 12.5, FontWeight = m.Number == ColorNumber(chosen) ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 0) },
                },
            });
        if (needed.Values.Sum() > marker.Placements.Count(p => doc.ForMarkers.Exists(p.Instance))) legend.Children.Add(Muted("A trazos, lo que falta por colocar.", 12));
    }

    private static UIElement Right(UIElement e)
    {
        DockPanel.SetDock(e, Dock.Right);
        return e;
    }

    private static Shape.Ellipse Dot(int model, double size = 10) => new() { Width = size, Height = size, Fill = ModelColors.Brush(model), VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Lo que cambiaría si se guardara ahora, o null si no hay nada cambiado.</summary>
    private MarkerSet? Pending()
    {
        if (quantities.Count == 0) return null;
        int[] read = [.. quantities.Select(q => int.TryParse(q.Text.Trim(), NumberStyles.None, Es, out var n) ? n : 0)];
        var doc = document();
        if (chosen == Draft) return MarkerModels.With(doc, draft!.Value.Doc, name!.Text, draft.Value.Path, read, ReadFabrics(), attach?.IsChecked == true, variant);
        return !dirty ? null : Ours ? MarkerModels.Ordered(doc, chosen, read) : MarkerModels.Edited(doc, chosen, name!.Text, ReadFabrics(), SameAs(doc, read) ? null : read, variant);
    }

    /// <summary>¿Es de nuestro patrón el elegido: el de siempre o una de sus variantes?</summary>
    private bool Ours => MarkerBook.IsOurLine(chosen);

    private bool SameAs(PatternDocument doc, int[] read) => read.Select((q, k) => q == doc.Marker.QuantityOf(chosen, k)).All(same => same);

    // ---------- Izquierda: los modelos ----------

    private void Rebuild()
    {
        var doc = document();
        if (chosen == Draft ? draft is null : doc.ForMarkers.Models.All(m => m.Number != chosen)) chosen = 0;
        list.Children.Clear();
        foreach (var model in doc.ForMarkers.Models) list.Children.Add(Row(model.Number, model.Name, model.Doc, model.Number == 0 ? "El patrón abierto" : model.IsOurs ? "Otra variante" : null, model.Variant));
        if (draft is { } d) list.Children.Add(Row(Draft, TitleOf(d.Doc, d.Path), d.Doc, "Sin añadir todavía", variant));
        else list.Children.Add(AddCard());
        foreach (var row in list.Children.OfType<RadioButton>()) row.IsChecked = (int)row.Tag == chosen;
        ShowDetails();
    }

    private RadioButton Row(int number, string title, PatternDocument model, string? state, int version)
    {
        var picture = new PiecesPicture { Width = 74, Height = 58, Pad = 4 };
        picture.Show([.. PiecesPicture.Shapes(model).Where(s => model.Model.Carries(s.Id, version))], []);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        words.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock { Text = state ?? "Modelo añadido", FontSize = 12, Foreground = Res(number == Draft ? "WarnBrush" : "MutedTextBrush"), Margin = new Thickness(0, 1, 0, 0) });
        words.Children.Add(Muted($"{Count(model.PiecesOnTable.Count(p => model.Model.Carries(p.Id, version)), "pieza", "piezas")}, tallas {Cutting.SizesText(model.CutSizes, model.CutSizes.Names)}"));
        // El color con el que sale en la tela, en el canto.
        var band = new Border { Width = 5, CornerRadius = new CornerRadius(2.5), Background = ModelColors.Brush(ColorNumber(number)), Margin = new Thickness(0, 2, 8, 2) };
        DockPanel.SetDock(band, Dock.Left);
        DockPanel.SetDock(picture, Dock.Left);
        var row = new RadioButton
        {
            Style = (Style)FindResource("PlotChip"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(9, 9, 10, 9), Margin = new Thickness(0, 0, 8, 8), Tag = number, GroupName = "modelo",
            Content = new DockPanel { Children = { band, picture, words } },
        };
        AutomationProperties.SetName(row, title);
        row.Checked += (_, _) => Choose(number);
        return row;
    }

    private Button AddCard()
    {
        var hole = new Grid
        {
            Width = 74, Height = 52, Margin = new Thickness(13, 0, 12, 0),
            Children =
            {
                new Shape.Rectangle { RadiusX = 6, RadiusY = 6, Stroke = Res("AccentBrush"), StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 4, 3 } },
                new TextBlock { Text = "+", FontSize = 24, Foreground = Res("AccentTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -4, 0, 0) },
            },
        };
        DockPanel.SetDock(hole, Dock.Left);
        var add = new Button
        {
            Style = (Style)FindResource("PanelRowButton"), Focusable = true, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(0),
            ToolTip = "Elige el archivo de otro patrón. Se guarda una copia dentro de este: el otro no cambia",
            Content = new DockPanel
            {
                Children =
                {
                    hole,
                    new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { new TextBlock { Text = "Añadir otro patrón", FontWeight = FontWeights.SemiBold, Foreground = Res("AccentTextBrush") }, Muted("Se corta con esta tela") },
                    },
                },
            },
        };
        AutomationProperties.SetName(add, "Añadir otro patrón");
        add.Click += (_, _) => Browse();
        return add;
    }

    /// <summary>Pasa a otro modelo. Lo que se hubiera cambiado en el de antes se guarda.</summary>
    private void Choose(int number)
    {
        if (chosen == number || filling) return;
        // Al pinchar en la tela, el que se está añadiendo tiene el número que le tocará.
        if (number > 0 && document().ForMarkers.Models.All(m => m.Number != number)) number = Draft;
        if (chosen == number) return;
        if (dirty && chosen != Draft && !Save())
        {
            Mark();
            return;
        }
        chosen = number;
        Mark();
        Note(message, "");
        ShowDetails();
    }

    private void Mark()
    {
        filling = true;
        foreach (var row in list.Children.OfType<RadioButton>()) row.IsChecked = (int)row.Tag == chosen;
        filling = false;
    }

    // ---------- Derecha: el elegido ----------

    private void ShowDetails()
    {
        filling = true;
        quantities.Clear();
        fabrics.Clear();
        cutWith.Clear();
        (name, attach, dirty) = (null, null, false);
        var doc = document();
        var guest = doc.Guests.FirstOrDefault(g => g.Number == chosen);
        var model = Ours ? doc : guest?.Doc ?? draft!.Value.Doc;
        if (Ours) variant = doc.ForMarkers.Models.First(m => m.Number == chosen).Variant;
        else if (guest is not null) variant = guest.Variant;
        else if (model.Model.VariantOf(variant) is null) variant = 0;
        // Lo que más se cambia, las prendas, lo primero.
        var part = new StackPanel { Children = { NamePart(doc, guest), Garments(doc, model) } };
        if (chosen == Draft && model.Markers.Any(m => m.Placements.Count > 0)) part.Children.Add(Bring(doc, model));
        piecesPart.Content = Pieces(model);
        (piecesPart.Parent as Panel)?.Children.Remove(piecesPart);
        part.Children.Add(piecesPart);
        if (!Ours) part.Children.Add(Fabrics(doc, model, guest));
        details.Content = new Border { Padding = new Thickness(22, 16, 22, 6), Child = part };
        details.ScrollToTop();
        Buttons(guest);
        filling = false;
        ShowCloth();
    }

    /// <summary>Al escribir: se ve en la tela, y se puede guardar.</summary>
    private void Typed()
    {
        if (filling) return;
        dirty = true;
        if (save is not null) save.IsEnabled = true;
        Note(message, "");
        ShowCloth();
    }

    private UIElement NamePart(PatternDocument doc, GuestModel? guest)
    {
        if (Ours)
            return new StackPanel { Margin = new Thickness(0, 0, 0, 14), Children = { new TextBlock { Text = doc.ForMarkers.Models.First(m => m.Number == chosen).Name, FontSize = 18, FontWeight = FontWeights.SemiBold }, Muted("El patrón que tienes abierto", 12.5) } };
        var path = guest?.Path ?? draft!.Value.Path;
        name = Box(guest?.Name ?? TitleOf(draft!.Value.Doc, path), 300);
        (name.FontSize, name.FontWeight) = (15, FontWeights.SemiBold);
        AutomationProperties.SetName(name, "Cómo se llama en la marcada");
        name.TextChanged += (_, _) => Typed();
        var file = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(18, 0, 0, 2) };
        if (path.Length > 0) file.Children.Add(new TextBlock { Text = $"Copia de {Path.GetFileName(path)}", FontSize = 12, Foreground = Res("MutedTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = path });
        if (guest is not null)
        {
            var again = new Button
            {
                Style = (Style)FindResource("PanelRowButton"), Focusable = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-10, 0, 0, -5),
                Content = new TextBlock { Text = "Volver a leer su archivo", FontSize = 12.5, Foreground = Res("AccentTextBrush") }, ToolTip = "Trae los cambios que se hayan hecho en él. Lo que hay colocado se queda en su sitio",
            };
            again.Click += (_, _) => Refresh();
            file.Children.Add(again);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14), Children = { new StackPanel { Children = { Caption("Cómo se llama en la marcada"), name } } } };
        var model = guest?.Doc ?? draft!.Value.Doc;
        if (model.Model.Variants.Count > 1)
        {
            var which = new ComboBox { Width = 170, Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
            foreach (var v in model.Model.Variants) which.Items.Add(v.Name);
            which.SelectedItem = model.Model.VariantOf(variant)?.Name ?? model.Model.Variants[0].Name;
            AutomationProperties.SetName(which, "Variante");
            which.SelectionChanged += (_, _) =>
            {
                if (filling || model.Model.Variants.FirstOrDefault(v => v.Name == which.SelectedItem as string) is not { } picked) return;
                variant = picked.Number;
                cutWith.Clear();
                piecesPart.Content = Pieces(model);
                Typed();
            };
            row.Children.Add(new StackPanel { Margin = new Thickness(14, 0, 0, 0), Children = { Caption("Variante"), which } });
        }
        row.Children.Add(file);
        return row;
    }

    /// <summary>Un apartado: su título, algo a la derecha y lo que lleva.</summary>
    private static Border Section(string title, UIElement? aside, UIElement content)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        if (aside is not null) head.Children.Add(Right(aside));
        head.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold });
        return Card(new StackPanel { Children = { head, content } });
    }

    /// <summary>Sus piezas, dibujadas: cuántas de cada una lleva la prenda y con qué tela se cortan.</summary>
    private Border Pieces(PatternDocument model)
    {
        var tiles = new WrapPanel { Margin = new Thickness(0, 0, -8, -8) };
        var count = 0;
        foreach (var piece in model.PiecesOnTable.Where(p => model.Model.Carries(p.Id, variant)))
        {
            var cut = model.Model.CutOf(piece.Id, variant);
            var many = cut?.Quantity ?? 1;
            count += many;
            var theirs = cut?.Fabric ?? Costing.FabricsOf(model)[0].Name;
            var with = Muted(theirs, 11.5);
            (with.TextAlignment, with.TextWrapping, with.TextTrimming) = (TextAlignment.Center, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            cutWith.Add((with, theirs, many));
            var shape = MarkerGeometry.InstanceShape(model, new Marker(1000, [], new Dictionary<int, int>(), []), new MarkerInstance(piece.Id, model.CutSizes.BaseIndex, 0));
            tiles.Children.Add(new Border
            {
                Width = 118, CornerRadius = new CornerRadius(6), Background = Res("InspectorBackBrush"), Padding = new Thickness(8, 8, 8, 7), Margin = new Thickness(0, 0, 8, 8), ToolTip = $"{piece.Name}: {Count(many, "pieza", "piezas")} en cada prenda",
                Child = new StackPanel
                {
                    Children =
                    {
                        new ModelPiecePicture(shape, ColorNumber(chosen)) { Height = 58 },
                        new TextBlock { Text = piece.Name, FontSize = 12, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0) },
                        with,
                    },
                },
            });
        }
        return Section("Sus piezas", Muted($"{Count(count, "pieza", "piezas")} en cada prenda", 12.5), tiles);
    }

    private Border Garments(PatternDocument doc, PatternDocument model)
    {
        var sizes = new WrapPanel { Margin = new Thickness(0, 0, -14, -8) };
        for (var k = 0; k < model.CutSizes.Count; k++)
        {
            var now = chosen == Draft ? k == model.CutSizes.BaseIndex ? 1 : 0 : doc.Marker.QuantityOf(chosen, k);
            var box = Box(now.ToString(Es), 46);
            (box.TextAlignment, box.MaxLength) = (TextAlignment.Center, 4);
            box.TextChanged += (_, _) => Typed();
            box.GotKeyboardFocus += (_, _) => box.SelectAll();
            AutomationProperties.SetName(box, $"Prendas de la talla {model.CutSizes.Names[k]}");
            quantities.Add(box);
            RepeatButton Key(string text, int by)
            {
                var key = new RepeatButton { Content = text, Width = 28, Padding = new Thickness(0, 0, 0, 4), Delay = 400, Interval = 90, Focusable = false, VerticalAlignment = VerticalAlignment.Stretch };
                AutomationProperties.SetName(key, $"{(by > 0 ? "Una prenda más" : "Una prenda menos")} de la talla {box.Tag}");
                key.Click += (_, _) => box.Text = Math.Clamp((int.TryParse(box.Text.Trim(), NumberStyles.None, Es, out var n) ? n : 0) + by, 0, Marker.MaxQuantity).ToString(Es);
                return key;
            }
            box.Tag = model.CutSizes.Names[k];
            sizes.Children.Add(new StackPanel
            {
                Margin = new Thickness(0, 0, 14, 8),
                Children =
                {
                    new TextBlock { Text = model.CutSizes.Names[k], TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 4), FontWeight = k == model.CutSizes.BaseIndex ? FontWeights.Bold : FontWeights.Normal, Foreground = Res(k == model.CutSizes.BaseIndex ? "TextBrush" : "MutedTextBrush") },
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { Key("−", -1), new Border { Width = 3 }, box, new Border { Width = 3 }, Key("+", 1) } },
                },
            });
        }
        garmentsPart = sizes;
        var part = new StackPanel { Children = { sizes } };
        if (doc.IsPlanned || doc.MarkerFabrics.Count > 1)
        {
            var hint = Hint(doc.IsPlanned ? $"Las marcadas salen de la orden: lo que cambies aquí vale solo para {doc.NameOf(doc.Marker.Key)}." : "Valen para todas las telas. Si en una quieres otra cantidad, cámbiala en el panel de esa marcada.");
            hint.Margin = new Thickness(0, 12, 0, 0);
            part.Children.Add(hint);
        }
        return Section("Prendas de cada talla", sum.Parent is DockPanel old ? Released(old) : sum, part);
    }

    private WrapPanel? garmentsPart;

    private TextBlock Released(DockPanel old)
    {
        old.Children.Remove(sum);
        return sum;
    }

    /// <summary>Cada tela suya, con cuál de las nuestras se corta.</summary>
    private Border Fabrics(PatternDocument doc, PatternDocument model, GuestModel? guest)
    {
        var ours = doc.MarkerFabrics;
        var matched = guest?.Fabrics ?? MarkerModels.MatchFabrics(doc, model);
        var table = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } } };
        void Put(UIElement e, int row, int column)
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            table.Children.Add(e);
        }
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Put(Caption("La tela de este modelo"), 0, 0);
        Put(Caption("Se corta con la nuestra"), 0, 2);
        foreach (var theirs in Costing.FabricsOf(model).Select(f => f.Name))
        {
            var row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var pieces = model.PiecesOnTable.Count(p => (model.Model.CutOf(p.Id, variant)?.Fabric ?? Costing.FabricsOf(model)[0].Name) == theirs && model.Model.Carries(p.Id, variant));
            var count = Muted(Count(pieces, "pieza", "piezas"), 12.5);
            count.VerticalAlignment = VerticalAlignment.Center;
            Put(new Border
            {
                Background = Res("InspectorBackBrush"), CornerRadius = new CornerRadius(5), Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 0, 8), Height = 32,
                Child = new DockPanel { Children = { Right(count), new TextBlock { Text = theirs, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } },
            }, row, 0);
            Put(new Shape.Path { Data = Geometry.Parse("M0,5 L22,5 M17.5,1 L22,5 L17.5,9"), Stroke = Res("MutedTextBrush"), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 8) }, row, 1);
            var here = new ComboBox { Margin = new Thickness(0, 0, 0, 8), Height = 32, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
            foreach (var o in ours) here.Items.Add(o);
            here.Items.Add(NotHere);
            here.SelectedItem = matched.GetValueOrDefault(theirs) is { Length: > 0 } to && ours.Contains(to) ? to : NotHere;
            AutomationProperties.SetName(here, $"Con qué tela va {theirs}");
            here.SelectionChanged += (_, _) => Typed();
            fabrics.Add((theirs, here));
            Put(here, row, 2);
        }
        var section = Section("Con qué tela va", null, table);
        section.Padding = new Thickness(14, 14, 14, 6);
        return section;
    }

    /// <summary>Su marcada ya hecha, para traerla tal cual.</summary>
    private ToggleButton Bring(PatternDocument doc, PatternDocument model)
    {
        var can = MarkerModels.CanAttach(doc, model, out var why);
        var made = model.Markers.First(m => m.Placements.Count > 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        words.Children.Add(new TextBlock { Text = "Traer su marcada ya hecha", FontSize = 14, FontWeight = FontWeights.SemiBold });
        var says = Muted(can ? $"Viene colocada detrás de la nuestra, con {Count(made.SizeQuantities.Sum(), "prenda", "prendas")} y {(MarkerGeometry.Length(model, made) / 1000).ToString("0.00", Es)} m de largo." : why, 12.5);
        says.Margin = new Thickness(0, 2, 0, 0);
        words.Children.Add(says);
        var picture = new Border { Width = 118, Height = 64, Child = new MarkerPicture(model, made) };
        DockPanel.SetDock(picture, Dock.Left);
        var bring = new ToggleButton
        {
            Style = (Style)FindResource("PlotChip"), IsEnabled = can, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 0, 0, 12),
            Content = new DockPanel { Children = { picture, words } },
        };
        AutomationProperties.SetName(bring, "Traer su marcada ya hecha");
        // Entonces las prendas las pone su marcada.
        void Switched()
        {
            garmentsPart!.IsEnabled = bring.IsChecked != true;
            garmentsPart.Opacity = garmentsPart.IsEnabled ? 1 : 0.5;
            Typed();
        }
        bring.Checked += (_, _) => Switched();
        bring.Unchecked += (_, _) => Switched();
        return attach = bring;
    }

    // ---------- Abajo ----------

    private Border Foot()
    {
        message.Margin = new Thickness(0, 0, 14, 0);
        message.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(leftButton, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        return new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 10, 20, 12), Child = new DockPanel { Children = { buttons, leftButton, message } } };
    }

    private void Buttons(GuestModel? guest)
    {
        buttons.Children.Clear();
        leftButton.Content = null;
        if (chosen == Draft)
        {
            save = null;
            buttons.Children.Add(PrimaryBtn("Añadir a la marcada", () => Add()));
            buttons.Children.Add(Btn("No añadirlo", () =>
            {
                (draft, chosen) = (null, 0);
                Note(message, "");
                Rebuild();
            }));
        }
        else
        {
            save = PrimaryBtn("Guardar", () => Save(), "Se puede deshacer");
            save.IsEnabled = false;
            buttons.Children.Add(save);
            if (guest is not null) leftButton.Content = Btn("Quitar de la marcada", () => Remove(), "Quita este modelo y todas sus piezas de las marcadas. Se puede deshacer");
        }
        var close = Btn("Cerrar", Close);
        close.IsCancel = true;
        close.Margin = new Thickness(0);
        buttons.Children.Add(close);
        leftButton.Visibility = leftButton.Content is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---------- Hacer ----------

    private void Browse()
    {
        if (pickFile() is not { } path || open(path) is not { } other) return;
        Offer(other, path);
    }

    /// <summary>Enseña un patrón para añadirlo (también en la prueba de humo).</summary>
    internal void Offer(PatternDocument other, string path)
    {
        if (!other.PiecesOnTable.Any())
        {
            Note(message, $"«{Path.GetFileNameWithoutExtension(path)}» no tiene ninguna pieza.", error: true);
            return;
        }
        if (dirty && chosen != Draft && !Save()) return;
        (draft, chosen, variant) = ((other, path), Draft, 0);
        Note(message, "");
        Rebuild();
    }

    /// <summary>Escribe prendas por talla (prueba de humo).</summary>
    internal void Type(params int[] garments)
    {
        for (var k = 0; k < garments.Length; k++) quantities[k].Text = garments[k].ToString(Es);
    }

    internal bool CanBring => attach is { IsEnabled: true };

    /// <summary>Elige traer su marcada (prueba de humo).</summary>
    internal void Bring() => attach!.IsChecked = true;

    /// <summary>Baja hasta el final de la ficha (prueba de humo).</summary>
    internal void ToEnd()
    {
        details.ScrollToEnd();
        UpdateLayout();
    }

    /// <summary>Pasa a otro modelo (prueba de humo).</summary>
    internal void Pick(int number) => Choose(number);

    private int[]? ReadQuantities()
    {
        var read = new int[quantities.Count];
        for (var k = 0; k < read.Length; k++)
        {
            if (quantities[k].Text.Trim().Length == 0 || int.TryParse(quantities[k].Text.Trim(), NumberStyles.None, Es, out read[k])) continue;
            Note(message, "Las prendas de cada talla son números enteros, por ejemplo 2.", error: true);
            quantities[k].Focus();
            return null;
        }
        return read;
    }

    private Dictionary<string, string> ReadFabrics() => fabrics.ToDictionary(f => f.Theirs, f => f.Here.SelectedItem is string s && s != NotHere ? s : "");

    private bool Do(Func<MarkerSet> change, string what, string done)
    {
        try
        {
            if (apply(change(), what) is { } error) throw new ArgumentException(error);
            dirty = false;
            Rebuild();
            Note(message, done);
            return true;
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
            return false;
        }
    }

    internal bool Add()
    {
        if (draft is not { } d || ReadQuantities() is not { } read) return false;
        var (title, own, doc, joined) = (name!.Text.Trim(), ReadFabrics(), document(), attach?.IsChecked == true);
        MarkerSet now;
        try
        {
            now = MarkerModels.With(doc, d.Doc, title, d.Path, read, own, joined, variant);
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
            return false;
        }
        (draft, chosen) = (null, now.Guests[^1].Number);
        return Do(() => now, "Añadir modelo", joined ? $"«{title}» añadido, con su marcada detrás de la nuestra." : $"«{title}» añadido. Sus piezas están en la bandeja.");
    }

    internal bool Save()
    {
        if (ReadQuantities() is not { } read) return false;
        var doc = document();
        // Si no se han tocado las prendas, cada marcada se queda con las suyas.
        if (Ours && SameAs(doc, read))
        {
            dirty = false;
            return true;
        }
        if (Ours) return Do(() => MarkerModels.Ordered(doc, chosen, read), "Prendas de la marcada", "Guardado.");
        var (number, title, own) = (chosen, name!.Text.Trim(), ReadFabrics());
        return Do(() => MarkerModels.Edited(doc, number, title, own, SameAs(doc, read) ? null : read, variant), "Cambiar modelo", "Guardado.");
    }

    internal bool Refresh()
    {
        var path = document().Guests.First(g => g.Number == chosen).Path;
        if (path.Length == 0 || !File.Exists(path))
        {
            Note(message, path.Length == 0 ? "Este modelo no recuerda de qué archivo salió. Búscalo." : $"No encuentro {Path.GetFileName(path)} donde estaba. Búscalo.", error: true);
            if (pickFile() is not { } other) return false;
            path = other;
        }
        return open(path) is { } source && Reread(source, path);
    }

    internal bool Reread(PatternDocument source, string path)
    {
        var number = chosen;
        return Do(() =>
        {
            var now = MarkerModels.Refreshed(document(), number, source);
            return now with { Guests = [.. now.Guests.Select(g => g.Number == number ? g with { Path = path } : g)] };
        }, "Volver a leer modelo", "Leído otra vez. Mira si alguna pieza sale en rojo.");
    }

    internal bool Remove()
    {
        var number = chosen;
        chosen = 0;
        return Do(() => MarkerModels.Without(document(), number), "Quitar modelo", "Modelo quitado.");
    }
}
