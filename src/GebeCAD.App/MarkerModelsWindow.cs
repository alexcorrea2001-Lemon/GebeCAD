using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// «Otros modelos» de la marcada (0.51): qué patrones se cortan juntos. A la izquierda, cada modelo con sus piezas dibujadas; a la derecha, el elegido: su
/// nombre, cuántas prendas de cada talla y con qué tela va cada uno de sus tejidos. Cada cambio se hace al momento y se puede deshacer.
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
    private readonly StackPanel list = new();
    private readonly ContentControl details = new();
    private readonly TextBlock message = Message();
    private (PatternDocument Doc, string Path)? draft;
    private int chosen;

    // Lo que se escribe del modelo elegido.
    private TextBox name = null!;
    private readonly List<TextBox> quantities = [];
    private readonly List<(string Theirs, ComboBox Here)> fabrics = [];
    private ToggleButton? attach;

    public MarkerModelsWindow(Func<PatternDocument> document, Func<string?> pickFile, Func<string, PatternDocument?> open, Func<MarkerSet, string, string?> apply)
    {
        (this.document, this.pickFile, this.open, this.apply) = (document, pickFile, open, apply);
        Setup(this, "Modelos que se cortan juntos", 940);
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (780, 440);
        Height = Math.Min(640, SystemParameters.WorkArea.Height - 40);
        FontSize = 13;
        Foreground = Res("TextBrush");

        var add = Btn("Añadir otro patrón…", Browse, "Elige el archivo de otro patrón. Se guarda una copia dentro de este: el otro no cambia");
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        add.Margin = new Thickness(0, 10, 0, 0);
        DockPanel.SetDock(add, Dock.Bottom);
        var side = new Border
        {
            Width = 292, Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(16, 16, 12, 14),
            Child = new DockPanel { Children = { add, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list } } },
        };
        DockPanel.SetDock(side, Dock.Left);
        var close = Btn("Cerrar", Close);
        close.IsCancel = true;
        close.Margin = new Thickness(0);
        var foot = new DockPanel { Margin = new Thickness(20, 8, 20, 14) };
        DockPanel.SetDock(close, Dock.Right);
        foot.Children.Add(close);
        message.Margin = new Thickness(0, 0, 12, 0);
        message.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(message);
        DockPanel.SetDock(foot, Dock.Bottom);
        Content = new DockPanel { Children = { side, foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(20, 16, 20, 4), Child = details } } } };
        chosen = document().Guests.LastOrDefault()?.Number ?? 0;
        Rebuild();
    }

    internal string Says => message.Text;
    internal int Listed => list.Children.OfType<RadioButton>().Count();

    /// <summary>La referencia del modelo o, si no la tiene, el nombre del archivo.</summary>
    private static string TitleOf(PatternDocument model, string path) => model.Model.Reference.Trim() is { Length: > 0 } reference ? reference : Path.GetFileNameWithoutExtension(path);

    // ---------- Lista ----------

    private void Rebuild()
    {
        var doc = document();
        list.Children.Clear();
        foreach (var model in doc.ForMarkers.Models) list.Children.Add(Row(model.Number, model.Name, model.Doc, model.Number == 0 ? "El patrón abierto" : null));
        if (draft is { } d) list.Children.Add(Row(Draft, TitleOf(d.Doc, d.Path), d.Doc, "Sin añadir todavía"));
        if (chosen == Draft ? draft is null : chosen > 0 && doc.Guests.All(g => g.Number != chosen)) chosen = 0;
        foreach (var row in list.Children.OfType<RadioButton>()) row.IsChecked = (int)row.Tag == chosen;
        ShowDetails();
    }

    private RadioButton Row(int number, string title, PatternDocument model, string? state)
    {
        var picture = new PiecesPicture { Height = 66, Pad = 4 };
        picture.Show(PiecesPicture.Shapes(model), []);
        var pieces = model.PiecesOnTable.Count();
        var words = new StackPanel { Margin = new Thickness(2, 6, 0, 0) };
        words.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock
        {
            Text = state ?? $"{pieces} {(pieces == 1 ? "pieza" : "piezas")}, tallas {Cutting.SizesText(model.CutSizes, model.CutSizes.Names)}", FontSize = 12,
            Foreground = Res(number == Draft ? "WarnBrush" : "MutedTextBrush"), Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var row = new RadioButton
        {
            Style = (Style)FindResource("PlotChip"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 4, 8), Tag = number,
            Content = new StackPanel { Children = { picture, words } },
        };
        System.Windows.Automation.AutomationProperties.SetName(row, title);
        row.Checked += (_, _) =>
        {
            if (chosen == number) return;
            chosen = number;
            Note(message, "");
            ShowDetails();
        };
        return row;
    }

    // ---------- El elegido ----------

    private void ShowDetails()
    {
        quantities.Clear();
        fabrics.Clear();
        attach = null;
        details.Content = chosen == 0 ? Own() : Guest();
    }

    private StackPanel Own()
    {
        var doc = document();
        var marker = doc.Marker;
        var sizes = string.Join(", ", Enumerable.Range(0, doc.CutSizes.Count).Where(k => marker.QuantityOf(k) > 0).Select(k => $"{doc.CutSizes.Names[k]} × {marker.QuantityOf(k)}"));
        var part = new StackPanel { Children = { Heading(doc.ForMarkers.Models.First().Name), new TextBlock { Text = "Es el patrón que tienes abierto. Sus prendas y sus piezas se cambian en el panel de la derecha de la marcada.", TextWrapping = TextWrapping.Wrap } } };
        if (sizes.Length > 0) part.Children.Add(Hint($"La marcada de {marker.Fabric} lleva: {sizes}."));
        if (doc.Guests.Count == 0)
            part.Children.Add(new Border
            {
                Background = Res("AccentSoftBrush"), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 16, 0, 0),
                Child = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = "¿Cortas otro modelo con la misma tela? Por ejemplo, el pantalón de una chaqueta. Añádelo aquí y sus piezas saldrán en la bandeja con las de este, cada una con sus tallas.",
                },
            });
        return part;
    }

    private StackPanel Guest()
    {
        var doc = document();
        var guest = doc.Guests.FirstOrDefault(g => g.Number == chosen);
        var adding = guest is null;
        var (model, path) = guest is null ? draft!.Value : (guest.Doc, guest.Path);
        name = Box(guest?.Name ?? TitleOf(model, path));
        name.TextChanged += (_, _) => Note(message, "");
        var part = new StackPanel { Children = { Heading(adding ? "Añadir este modelo" : "Modelo añadido"), Field("Cómo se llama en la marcada", name) } };
        var now = guest is null ? null : doc.Marker.Quantities(guest.Number);

        var sizes = new WrapPanel();
        for (var k = 0; k < model.CutSizes.Count; k++)
        {
            var box = Box((now is null ? k == model.CutSizes.BaseIndex ? 1 : 0 : k < now.Count ? now[k] : 0).ToString(Es), 48);
            box.TextAlignment = TextAlignment.Center;
            box.TextChanged += (_, _) => Note(message, "");
            System.Windows.Automation.AutomationProperties.SetName(box, $"Prendas de la talla {model.CutSizes.Names[k]}");
            quantities.Add(box);
            sizes.Children.Add(new StackPanel
            {
                Margin = new Thickness(0, 0, 8, 6),
                Children = { new TextBlock { Text = model.CutSizes.Names[k], FontSize = 12, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 2), FontWeight = k == model.CutSizes.BaseIndex ? FontWeights.Bold : FontWeights.Normal }, box },
            });
        }
        var garments = new StackPanel { Children = { Heading("Prendas de cada talla"), sizes } };
        if (doc.MarkerFabrics.Count > 1) garments.Children.Add(Hint("Son las mismas en las marcadas de todos los tejidos. En una sola se cambian en su panel."));
        part.Children.Add(Card(garments));

        var ours = doc.MarkerFabrics;
        var matched = guest?.Fabrics ?? MarkerModels.MatchFabrics(doc, model);
        var table = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = new GridLength(220) } } };
        foreach (var fabric in Costing.FabricsOf(model).Select(f => f.Name))
        {
            var here = new ComboBox { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
            foreach (var o in ours) here.Items.Add(o);
            here.Items.Add(NotHere);
            here.SelectedItem = matched.GetValueOrDefault(fabric) is { Length: > 0 } to && ours.Contains(to) ? to : NotHere;
            System.Windows.Automation.AutomationProperties.SetName(here, $"Con qué tela va {fabric}");
            var row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = $"Su «{fabric}» se corta con", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(label, row);
            Grid.SetRow(here, row);
            Grid.SetColumn(here, 1);
            table.Children.Add(label);
            table.Children.Add(here);
            fabrics.Add((fabric, here));
        }
        part.Children.Add(Card(new StackPanel { Children = { Heading("Con qué tela va"), table } }));

        if (adding && model.Markers.Any(m => m.Placements.Count > 0))
        {
            var can = MarkerModels.CanAttach(doc, model, out var why);
            attach = new ToggleButton
            {
                Style = (Style)FindResource("PlotChip"), IsEnabled = can, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4),
                Content = new TextBlock { Text = "Traer también su marcada ya hecha, detrás de la nuestra", TextWrapping = TextWrapping.Wrap },
            };
            // Entonces las prendas las pone su marcada.
            attach.Checked += (_, _) => sizes.IsEnabled = false;
            attach.Unchecked += (_, _) => sizes.IsEnabled = true;
            part.Children.Add(attach);
            part.Children.Add(Hint(can ? "Vienen sus piezas ya colocadas, con las prendas que lleve su marcada." : why));
        }

        var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        if (adding)
        {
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
            buttons.Children.Add(PrimaryBtn("Guardar cambios", () => Save()));
            buttons.Children.Add(Btn("Volver a leer su archivo", () => Refresh(), path.Length == 0 ? null : $"Trae los cambios que se hayan hecho en {path}. Lo que hay colocado se queda en su sitio"));
            buttons.Children.Add(Btn("Quitar", () => Remove(), "Quita este modelo y todas sus piezas de las marcadas"));
        }
        part.Children.Add(buttons);
        return part;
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
        (draft, chosen) = ((other, path), Draft);
        Note(message, "");
        Rebuild();
    }

    /// <summary>Escribe prendas por talla (prueba de humo).</summary>
    internal void Type(params int[] garments)
    {
        for (var k = 0; k < garments.Length; k++) quantities[k].Text = garments[k].ToString(Es);
    }

    internal bool CanBring => attach is { IsEnabled: true };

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

    internal bool Add(bool bring = false)
    {
        if (draft is not { } d || ReadQuantities() is not { } read) return false;
        var (title, own, doc) = (name.Text.Trim(), ReadFabrics(), document());
        var joined = bring || attach?.IsChecked == true;
        MarkerSet now;
        try
        {
            now = MarkerModels.With(doc, d.Doc, title, d.Path, read, own, joined);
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
        var guest = doc.Guests.First(g => g.Number == chosen);
        var (title, own) = (name.Text.Trim(), ReadFabrics());
        // Si no se han tocado las prendas, cada marcada se queda con las suyas.
        return Do(() => MarkerModels.Edited(doc, guest.Number, title, own, read.SequenceEqual(doc.Marker.Quantities(guest.Number)) ? null : read), "Cambiar modelo", "Guardado.");
    }

    internal bool Refresh()
    {
        var guest = document().Guests.First(g => g.Number == chosen);
        var path = guest.Path;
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
