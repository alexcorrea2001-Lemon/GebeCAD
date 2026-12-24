using System.IO;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>«Copiar otra marcada» (0.42): elegir de cuál, de este patrón o de otro. Cada una con su dibujo.</summary>
internal sealed class CopyMarkerWindow : Window
{
    /// <summary>Marcada de la que se puede copiar.</summary>
    internal sealed record Source(PatternDocument Doc, Marker Marker, string From);

    private readonly StackPanel list = new();
    private readonly TextBlock message = Message();
    private readonly Func<string, PatternDocument?> open;
    private readonly Func<string?> pickFile;

    public CopyMarkerWindow(PatternDocument doc, Func<string?> pickFile, Func<string, PatternDocument?> open)
    {
        (this.pickFile, this.open) = (pickFile, open);
        Setup(this, "Copiar otra marcada", 520);
        foreach (var m in doc.Markers.Where(m => m.Key != doc.Marker.Key && m.Placements.Count > 0)) Add(new Source(doc, m, "De este patrón"));
        var buttons = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var ok = PrimaryBtn("Copiar", Accept);
        var cancel = Btn("Cancelar", Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } };
        DockPanel.SetDock(right, Dock.Right);
        buttons.Children.Add(right);
        buttons.Children.Add(Btn("Abrir otro patrón…", Browse));
        ((Button)buttons.Children[1]).HorizontalAlignment = HorizontalAlignment.Left;
        var intro = Hint($"Las piezas de la marcada de {doc.NameOf(doc.Marker.Key)} se colocan como en la que elijas: cada una donde estaba la que se llama igual o es de la misma categoría. Vale aunque sean otras tallas; si alguna queda encima de otra sale en rojo, y se arrima.");
        intro.Margin = new Thickness(0, 0, 0, 12);
        Content = new Border { Padding = new Thickness(20, 16, 20, 16), Child = new StackPanel { Children = { intro, new ScrollViewer { MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list }, message, buttons } } };
        if (list.Children.Count == 0) Note(message, "En este patrón no hay otra marcada hecha. Abre otro patrón que la tenga.");
    }

    /// <summary>La elegida, o null si se ha cancelado.</summary>
    public Source? Result { get; private set; }

    /// <summary>Añade las marcadas de otro patrón (también en la prueba de humo). Devuelve cuántas.</summary>
    internal int AddFrom(PatternDocument other, string name)
    {
        var made = other.Markers.Where(m => m.Placements.Count > 0).ToArray();
        foreach (var m in made) Add(new Source(other, m, $"De «{name}»"));
        Note(message, made.Length == 0 ? $"«{name}» no tiene ninguna marcada hecha." : "", error: made.Length == 0);
        return made.Length;
    }

    private void Browse()
    {
        if (pickFile() is not { } path || open(path) is not { } other) return;
        AddFrom(other, Path.GetFileNameWithoutExtension(path));
    }

    private void Add(Source source)
    {
        var (doc, m) = (source.Doc, source.Marker);
        var sizes = string.Join("; ", MarkerGeometry.ModelsIn(doc, m).Select(x => (x.Number > 0 ? x.Name + " " : "")
            + string.Join(", ", Enumerable.Range(0, x.Doc.CutSizes.Count).Where(k => m.QuantityOf(x.Number, k) > 0).Select(k => $"{x.Doc.CutSizes.Names[k]} × {m.QuantityOf(x.Number, k)}"))));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        words.Children.Add(new TextBlock { Text = m.Options.Code.Length > 0 ? $"{doc.NameOf(m.Key)} · {m.Options.Code}" : doc.NameOf(m.Key), FontWeight = FontWeights.SemiBold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
        foreach (var line in new[] { source.From, $"Tallas {sizes}", $"{Units.Format(MarkerGeometry.Length(doc, m))} {Units.Symbol} de largo, {m.Placements.Count} piezas" })
            words.Children.Add(new TextBlock { Text = line, FontSize = 12, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        var row = new RadioButton
        {
            Style = (Style)FindResource("PlotChip"), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10), Margin = new Thickness(0, 0, 4, 8), Tag = source,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new MarkerPicture(doc, m) { Width = 170, Height = 74 }, words } },
        };
        list.Children.Add(row);
        row.IsChecked = true;
    }

    internal void Accept()
    {
        Result = list.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as Source;
        if (Result is null)
        {
            Note(message, "Elige de qué marcada se copia.", error: true);
            return;
        }
        if (IsVisible) Close();
    }
}
