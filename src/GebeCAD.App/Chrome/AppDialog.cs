using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

internal enum DialogKind
{
    Info,
    Question,
    Warning,
    Error,
}

/// <summary>
/// Aviso con el diseño de GEBECAD (sustituye a los cuadros de Windows): icono de color, título corto,
/// mensaje, texto con formato opcional (notas de versión) y botones que dicen lo que hacen.
/// Intro elige el botón principal; Esc o cerrar la ventana, el de cancelar.
/// </summary>
internal sealed class AppDialog : Window
{
    private static readonly SolidColorBrush Navy = Frozen(Color.FromRgb(0x17, 0x2C, 0x45));
    private static readonly SolidColorBrush Muted = Frozen(Color.FromRgb(0x5F, 0x6B, 0x78));
    private static readonly SolidColorBrush Teal = Frozen(Color.FromRgb(0x1F, 0xA3, 0x9A));
    private static readonly SolidColorBrush TealHover = Frozen(Color.FromRgb(0x18, 0x8A, 0x82));
    private static readonly SolidColorBrush TealPressed = Frozen(Color.FromRgb(0x14, 0x75, 0x6F));
    private static readonly SolidColorBrush Soft = Frozen(Color.FromRgb(0xF4, 0xF6, 0xF8));
    private static readonly SolidColorBrush Line = Frozen(Color.FromRgb(0xE3, 0xE7, 0xEB));

    private readonly int cancel;

    /// <param name="buttons">Textos de los botones, de izquierda a derecha.</param>
    /// <param name="primary">Índice del botón principal (Intro).</param>
    /// <param name="cancel">Índice que se devuelve con Esc o al cerrar la ventana.</param>
    public AppDialog(Window? owner, DialogKind kind, string title, string message, string[] buttons, int primary, int cancel,
        string? rich = null, string? footnote = null, FrameworkElement? icon = null)
    {
        this.cancel = cancel;
        Choice = cancel;
        Title = "GEBECAD";
        Width = rich is null ? 440 : 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = owner is null;
        Background = Brushes.White;
        if (Application.Current?.TryFindResource("UiFont") is FontFamily font) FontFamily = font;
        if (owner is not null && owner.IsLoaded)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Navy, TextWrapping = TextWrapping.Wrap });
        if (message.Length > 0)
            body.Children.Add(new TextBlock { Text = message, FontSize = 13.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        if (rich is not null) body.Children.Add(RichPanel(rich));
        if (footnote is not null)
            body.Children.Add(new TextBlock { Text = footnote, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });

        var top = new Grid { Margin = new Thickness(24, 22, 24, 18) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        var badge = icon ?? Badge(kind);
        badge.Margin = new Thickness(0, 0, 16, 0);
        badge.VerticalAlignment = VerticalAlignment.Top;
        top.Children.Add(badge);
        Grid.SetColumn(body, 1);
        top.Children.Add(body);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;
            var button = new Button
            {
                Content = buttons[i],
                MinWidth = 96,
                Padding = new Thickness(16, 6, 16, 6),
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = i == primary,
                IsCancel = i == cancel,
            };
            if (i == primary)
            {
                // Verde azulado de GEBECAD (no el color de acento de Windows), también al pasar el ratón.
                if (TryFindResource("AccentButtonStyle") is Style accent) button.Style = accent;
                button.Resources["AccentFillColorDefaultBrush"] = Teal;
                button.Resources["AccentFillColorSecondaryBrush"] = TealHover;
                button.Resources["AccentFillColorTertiaryBrush"] = TealPressed;
                button.Resources["AccentControlElevationBorderBrush"] = Teal;
                button.Background = Teal;
                button.BorderBrush = Teal;
                button.Foreground = Brushes.White;
            }
            button.Click += (_, _) =>
            {
                Choice = index;
                Close();
            };
            row.Children.Add(button);
        }
        var footer = new Border
        {
            Background = Soft,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 12, 24, 12),
            Child = row,
        };

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(top);
        Content = root;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Choice = this.cancel;
            Close();
            e.Handled = true;
        };
    }

    /// <summary>Botón elegido (índice); el de cancelar si se cerró la ventana.</summary>
    public int Choice { get; private set; }

    /// <summary>Muestra el aviso y espera la respuesta.</summary>
    public static int Ask(Window? owner, DialogKind kind, string title, string message, string[] buttons, int primary, int cancel,
        string? rich = null, string? footnote = null, FrameworkElement? icon = null)
    {
        var dialog = new AppDialog(owner, kind, title, message, buttons, primary, cancel, rich, footnote, icon);
        dialog.ShowDialog();
        return dialog.Choice;
    }

    /// <summary>Aviso informativo con un solo botón «Aceptar».</summary>
    public static void Tell(Window? owner, DialogKind kind, string title, string message) =>
        Ask(owner, kind, title, message, ["Aceptar"], 0, 0);

    private static FrameworkElement Badge(DialogKind kind)
    {
        var (glyph, color) = kind switch
        {
            DialogKind.Question => ("?", Color.FromRgb(0x1F, 0xA3, 0x9A)),
            DialogKind.Warning => ("!", Color.FromRgb(0xD9, 0x8A, 0x1C)),
            DialogKind.Error => ("×", Color.FromRgb(0xB0, 0x00, 0x20)),
            _ => ("i", Color.FromRgb(0x00, 0x5A, 0xA0)),
        };
        return new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20),
            Background = Frozen(color),
            Child = new TextBlock
            {
                Text = glyph, Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -2, 0, 0),
            },
        };
    }

    /// <summary>Texto con formato (negrita, viñetas, títulos) en una zona con desplazamiento.</summary>
    private static FrameworkElement RichPanel(string text)
    {
        var stack = new StackPanel { Margin = new Thickness(14, 10, 14, 10) };
        foreach (var block in RichText.Parse(text))
        {
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Navy, LineHeight = 19 };
            foreach (var run in block.Runs)
                tb.Inlines.Add(new Run(run.Text) { FontWeight = run.Bold || block.Kind == RichBlockKind.Heading ? FontWeights.SemiBold : FontWeights.Normal });
            if (block.Kind == RichBlockKind.Bullet)
            {
                var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.Children.Add(new TextBlock { Text = "•", Foreground = Teal, FontSize = 13, FontWeight = FontWeights.Bold });
                Grid.SetColumn(tb, 1);
                grid.Children.Add(tb);
                stack.Children.Add(grid);
            }
            else
            {
                tb.Margin = new Thickness(0, block.Kind == RichBlockKind.Heading ? 8 : 2, 0, 6);
                if (block.Kind == RichBlockKind.Heading) tb.FontSize = 14;
                stack.Children.Add(tb);
            }
        }
        return new Border
        {
            Background = Soft,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 14, 0, 0),
            Child = new ScrollViewer { Content = stack, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
