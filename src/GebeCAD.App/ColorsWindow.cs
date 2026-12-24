using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Model;
using GebeCAD.Core.Ui;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// Colores (0.54): con qué se rellenan las piezas, y el color de cada pieza, de cada talla y de cada piquete. Todo se ve al momento en el patrón.
/// </summary>
internal sealed class ColorsWindow : Window
{
    private readonly UiSettings settings;
    private readonly Func<PatternDocument> doc;
    private readonly Action<ICommand> run;
    private readonly Action changed;
    private readonly StackPanel pieces = new(), sizes = new(), notches = new();
    private readonly List<RadioButton> modes = [];

    public ColorsWindow(UiSettings settings, Func<PatternDocument> doc, Action<ICommand> run, Action changed)
    {
        (this.settings, this.doc, this.run, this.changed) = (settings, doc, run, changed);
        DialogParts.Setup(this, "Colores", 640);
        Foreground = DialogParts.Res("TextBrush");

        var fill = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (mode, text, tip) in new[]
        {
            (PieceFillMode.None, "Sin rellenar", "Solo el contorno, como siempre"), (PieceFillMode.Piece, "Cada pieza con su color", "El que elijas aquí, o el que le toque"),
            (PieceFillMode.Fabric, "Según su tela", "Las piezas de una misma tela, del mismo color; en gris, las que aún no tienen tela en el modelo"),
        })
        {
            var option = new RadioButton { Content = text, ToolTip = tip, GroupName = "relleno", IsChecked = settings.PieceFill == mode, Margin = new Thickness(0, 0, 18, 0), Tag = mode };
            option.Checked += (_, _) =>
            {
                settings.PieceFill = mode;
                Changed();
            };
            modes.Add(option);
            fill.Children.Add(option);
        }

        var left = DialogParts.Card(new StackPanel
        {
            Children = { DialogParts.Heading("Piezas"), DialogParts.Caption("Haz clic en un color para cambiarlo. Va guardado con el patrón."), new Border { Height = 6 }, Scroll(pieces, 330) },
        });
        var right = new StackPanel
        {
            Children =
            {
                DialogParts.Card(new StackPanel { Children = { DialogParts.Heading("Tallas"), Scroll(sizes, 150) } }),
                DialogParts.Card(new StackPanel { Children = { DialogParts.Heading("Piquetes"), Scroll(notches, 116) } }),
            },
        };
        var body = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = new GridLength(16) }, new ColumnDefinition() } };
        Grid.SetColumn(right, 2);
        body.Children.Add(left);
        body.Children.Add(right);

        var close = DialogParts.PrimaryBtn("Cerrar", Close);
        close.IsCancel = true;
        close.Margin = new Thickness(0);
        var usual = DialogParts.Btn("Volver a los de siempre", () =>
        {
            settings.SizeColors = [];
            settings.NotchColors = [];
            Changed();
        }, "Quita los colores elegidos de tallas y piquetes. Los de las piezas se quedan.");
        DockPanel.SetDock(close, Dock.Right);
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 16),
            Children = { DialogParts.Heading("Rellenar las piezas"), fill, body, new DockPanel { LastChildFill = false, Children = { close, usual } } },
        };
        Fill();
    }

    private static ScrollViewer Scroll(UIElement content, double height) => new() { Content = content, Height = height, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    private void Changed()
    {
        settings.Save();
        changed();
        Fill();
    }

    private void Fill()
    {
        var d = doc();
        pieces.Children.Clear();
        foreach (var piece in d.Pieces)
        {
            var id = piece.Id;
            var own = d.InfoOfPiece(id).Color;
            pieces.Children.Add(Row(piece.Name, own is null ? "el que le toca" : null, Inks.Parse(own ?? PieceColors.FillOf(d, piece, PieceFillMode.Piece)!), hex =>
            {
                run(InfoEdits.Color(doc(), id, hex));
                // Elegir un color y no verlo despista: si no se rellenaban, ahora sí.
                if (hex is not null && settings.PieceFill == PieceFillMode.None) modes.First(m => (PieceFillMode)m.Tag == PieceFillMode.Piece).IsChecked = true;
                else Changed();
            }));
        }
        if (d.Pieces.Count == 0) pieces.Children.Add(DialogParts.Hint("Todavía no hay piezas."));

        sizes.Children.Clear();
        for (var k = 0; k < d.Sizes.Count; k++)
        {
            if (k == d.Sizes.BaseIndex) continue;
            var name = d.Sizes.Names[k];
            sizes.Children.Add(Row($"Talla {name}", null, settings.SizeColors.TryGetValue(name, out var hex) ? Inks.Parse(hex) : Inks.UsualOf(k, d.Sizes.BaseIndex), chosen =>
            {
                settings.SizeColors = Put(settings.SizeColors, name, chosen);
                Changed();
            }));
        }
        if (d.Sizes.Count < 2) sizes.Children.Add(DialogParts.Hint("Solo hay una talla."));

        notches.Children.Clear();
        for (var k = 1; k <= d.NotchTypes.Count; k++)
        {
            var type = k;
            var own = settings.NotchColors.GetValueOrDefault(k);
            notches.Children.Add(Row($"Piquete {k}", own is null ? "el de todos" : null, own is null ? ((SolidColorBrush)DialogParts.Res("IconBrush")).Color : Inks.Parse(own), chosen =>
            {
                settings.NotchColors = Put(settings.NotchColors, type, chosen);
                Changed();
            }));
        }
    }

    private static Dictionary<TKey, string> Put<TKey>(Dictionary<TKey, string> from, TKey key, string? hex) where TKey : notnull
    {
        var made = new Dictionary<TKey, string>(from);
        if (hex is null) made.Remove(key);
        else made[key] = hex;
        return made;
    }

    /// <summary>Un renglón: el color, que se pulsa, y de qué es.</summary>
    private FrameworkElement Row(string name, string? more, Color color, Action<string?> chosen)
    {
        var swatch = new Button
        {
            Width = 34, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 10, 0), ToolTip = "Cambiar el color",
            Content = new Border { Width = 24, Height = 14, CornerRadius = new CornerRadius(3), Background = Inks.BrushOf(color) },
        };
        System.Windows.Automation.AutomationProperties.SetName(swatch, $"Color de {name}");
        swatch.Click += (_, _) => Pick(swatch, chosen);
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        text.Inlines.Add(name);
        if (more is not null) text.Inlines.Add(new System.Windows.Documents.Run($"  {more}") { Foreground = DialogParts.Res("MutedTextBrush"), FontSize = 12 });
        return new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { swatch, text } };
    }

    /// <summary>Los colores para elegir, junto al que se ha pulsado.</summary>
    private void Pick(UIElement at, Action<string?> chosen)
    {
        var popup = new Popup { PlacementTarget = at, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
        var grid = new UniformGrid { Columns = 8 };
        foreach (var (name, hex) in PieceColors.Palette)
        {
            var b = new Button { Width = 30, Height = 30, Padding = new Thickness(0), Margin = new Thickness(2), ToolTip = name, Content = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(4), Background = Inks.BrushOf(Inks.Parse(hex)) } };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => Choose(hex);
            grid.Children.Add(b);
        }
        var usual = DialogParts.Btn("El de siempre", () => Choose(null));
        usual.Margin = new Thickness(2, 8, 2, 2);
        usual.HorizontalAlignment = HorizontalAlignment.Left;
        popup.Child = new Border
        {
            Background = DialogParts.Res("CardBrush"), BorderBrush = DialogParts.Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10),
            Child = new StackPanel { Children = { grid, usual } },
        };
        popup.IsOpen = true;

        void Choose(string? hex)
        {
            popup.IsOpen = false;
            chosen(hex);
        }
    }
}
