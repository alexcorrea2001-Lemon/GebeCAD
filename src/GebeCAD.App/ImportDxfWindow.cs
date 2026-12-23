using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Output;
using Microsoft.Win32;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// Antes de abrir un DXF (0.46): sus piezas con todas las tallas superpuestas, lo que no ha casado y la tabla de reglas (.rul) si le hace falta.
/// </summary>
internal sealed class ImportDxfWindow : Window
{
    private readonly string path;
    private readonly WrapPanel cards = new() { Margin = new Thickness(18, 6, 8, 10) };
    private readonly TextBlock note = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Res("TextBrush") };
    private readonly TextBlock rulesText = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel legend = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock message = Message();
    private readonly Button open;
    private string? rulesPath;

    /// <summary>Lo leído, si se ha pulsado «Abrir».</summary>
    public DxfImport? Result { get; private set; }

    internal DxfImport? Read { get; private set; }

    /// <exception cref="ArgumentException">El archivo no es un DXF con piezas.</exception>
    public ImportDxfWindow(string path)
    {
        this.path = path;
        rulesPath = RulesBeside(path);
        Setup(this, "Importar DXF", Math.Min(1040, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (680, 440);
        Height = Math.Min(720, SystemParameters.WorkArea.Height - 40);

        var name = new TextBlock { Text = Path.GetFileNameWithoutExtension(path), FontSize = 22, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Res("TextBrush"), Margin = new Thickness(0, 0, 0, 4) };
        var choose = Btn("Elegir la tabla de reglas…", ChooseRules, "El archivo .rul que acompaña al DXF: lleva cuánto crece cada punto en cada talla");
        choose.VerticalAlignment = VerticalAlignment.Top;
        choose.Margin = new Thickness(18, 2, 0, 0);
        var band = new DockPanel();
        DockPanel.SetDock(choose, Dock.Right);
        band.Children.Add(choose);
        band.Children.Add(new StackPanel { Children = { name, note, rulesText, legend } });
        var top = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 18, 22, 12), Child = band };

        open = PrimaryBtn("Abrir", () =>
        {
            Result = Read;
            Close();
        });
        var cancel = Btn("Cancelar", Close);
        (cancel.IsCancel, cancel.Margin) = (true, new Thickness(0));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { open, cancel } };
        var foot = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        foot.Children.Add(buttons);
        (message.Margin, message.VerticalAlignment) = (new Thickness(0, 0, 12, 0), VerticalAlignment.Center);
        foot.Children.Add(message);
        var bottom = new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 10, 22, 12), Child = foot };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Children = { top, bottom, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = cards } } };
        try
        {
            Load();
        }
        catch (ArgumentException e) when (rulesPath is not null)
        {
            // La tabla de reglas de al lado no vale: el DXF se abre igual, sin ella.
            var bad = Path.GetFileName(rulesPath);
            rulesPath = null;
            Load();
            Note(message, $"No se ha usado «{bad}»: {e.Message}", error: true);
        }
    }

    /// <summary>La tabla de reglas con el mismo nombre que el DXF, en su carpeta; o la única que haya en ella.</summary>
    internal static string? RulesBeside(string path)
    {
        try
        {
            var all = Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(path))!, "*.rul").Take(50).ToArray();
            return all.FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase)) ?? (all.Length == 1 ? all[0] : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void ChooseRules()
    {
        var dialog = new OpenFileDialog { Filter = "Tabla de reglas|*.rul;*.txt|Todos los archivos|*.*", CheckFileExists = true, InitialDirectory = Path.GetDirectoryName(path) };
        if (dialog.ShowDialog(this) != true) return;
        UseRules(dialog.FileName);
    }

    internal void UseRules(string file)
    {
        var before = rulesPath;
        rulesPath = file;
        try
        {
            Load();
            Note(message, "");
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            rulesPath = before;
            Note(message, e.Message, error: true);
        }
    }

    private void Load()
    {
        Read = AamaDxf.Read(File.ReadAllText(path, Encoding.Latin1), rulesPath is null ? null : File.ReadAllText(rulesPath, Encoding.Latin1));
        var doc = Read.Document;
        note.Text = Read.Note;
        rulesText.Text = rulesPath is null ? "" : $"Con la tabla de reglas {Path.GetFileName(rulesPath)}.";
        rulesText.Visibility = rulesPath is null ? Visibility.Collapsed : Visibility.Visible;
        legend.Children.Clear();
        if (doc.Sizes.Count > 1 && Read.Pieces.Any(p => p.Sizes > 1)) legend.Children.Add(NestPicture.Legend(doc.Sizes));
        cards.Children.Clear();
        // Primero, las que hay que mirar.
        foreach (var piece in Read.Pieces.OrderByDescending(p => p.Warnings.Count > 0))
        {
            var look = new NestPicture { Width = 212, Height = 190, Air = 12 };
            look.Show(piece.Sizes > 1 ? NestPicture.Of(doc, piece.Id) : NestPicture.OnlyBase(doc, piece.Id), piece.Sizes > 1 ? doc.Sizes.BaseIndex : 0);
            var words = new StackPanel
            {
                Margin = new Thickness(4, 8, 4, 0),
                Children =
                {
                    new TextBlock { Text = piece.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = piece.Name },
                    new TextBlock { Text = piece.Sizes > 1 ? $"{piece.Sizes} tallas" : "Una talla", FontSize = 12, Foreground = Res("MutedTextBrush") },
                },
            };
            foreach (var w in piece.Warnings) words.Children.Add(new TextBlock { Text = w, FontSize = 12, Foreground = Res("WarnBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            cards.Children.Add(new Border
            {
                Width = 238, Margin = new Thickness(6, 8, 6, 6), Padding = new Thickness(12, 10, 12, 12), CornerRadius = new CornerRadius(8), Background = Res("CardBrush"),
                BorderBrush = Res(piece.Warnings.Count > 0 ? "WarnBrush" : "CardBorderBrush"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top,
                Child = new StackPanel { Children = { look, words } },
            });
        }
    }
}
