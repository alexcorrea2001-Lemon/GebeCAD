using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>Panel de Archivo (como en AccuMark): acciones a la izquierda y archivos recientes a la derecha.</summary>
internal sealed class FilePanel(Action<string> execute, Func<IReadOnlyList<string>> recents, Action<string> openRecent)
{
    private readonly Popup popup = new()
    {
        StaysOpen = false,
        AllowsTransparency = true,
        Placement = PlacementMode.Bottom,
        PopupAnimation = PopupAnimation.Fade,
    };

    public bool IsOpen => popup.IsOpen;

    /// <summary>Contenido del panel (para la captura de la prueba de humo).</summary>
    public FrameworkElement? Content => popup.Child as FrameworkElement;

    public void Show(UIElement target)
    {
        popup.PlacementTarget = target;
        popup.Child = Build();
        popup.IsOpen = true;
    }

    public void Close() => popup.IsOpen = false;

    private Border Build()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });

        var actions = new StackPanel { Margin = new Thickness(6) };
        foreach (var command in CommandCatalog.All.Where(c => c.Tab == "Archivo"))
        {
            if (command.Id == "settings" || command.Id == "exit")
                actions.Children.Add(new Separator { Margin = new Thickness(6, 4, 6, 4) });
            actions.Children.Add(Row(Ribbon.Icon(command, 18), command.Name, command.Key, () => execute(command.Id)));
        }
        grid.Children.Add(actions);

        var right = new StackPanel { Margin = new Thickness(6) };
        right.Children.Add(new TextBlock { Text = "Archivos recientes", FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 6, 0, 6) });
        var list = recents();
        if (list.Count == 0)
            right.Children.Add(new TextBlock
            {
                Text = "Todavía no hay archivos recientes. Los proyectos que abras o guardes aparecerán aquí.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 10, 0),
                Foreground = (Brush)Application.Current.FindResource("MutedTextBrush"),
            });
        for (var i = 0; i < list.Count; i++)
        {
            var path = list[i];
            var text = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = Path.GetFileNameWithoutExtension(path), TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock
                    {
                        Text = Path.GetDirectoryName(path) ?? "", FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = (Brush)Application.Current.FindResource("MutedTextBrush"),
                    },
                },
            };
            var number = new TextBlock { Text = (i + 1).ToString(), Width = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Top };
            right.Children.Add(Row(number, text, null, () => openRecent(path), path));
        }
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        grid.Children.Add(new Border
        {
            Width = 1, HorizontalAlignment = HorizontalAlignment.Right,
            Background = (Brush)Application.Current.FindResource("CardBorderBrush"), Margin = new Thickness(0, 8, 0, 8),
        });

        return new Border
        {
            Background = DialogParts.Res("PopupBackBrush"),
            BorderBrush = DialogParts.Res("PopupBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 2, 12, 12),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.16 },
            Child = grid,
        };
    }

    private Button Row(FrameworkElement icon, object text, string? key, Action action, string? tip = null)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (key is not null)
        {
            var k = new TextBlock { Text = key, FontSize = 11, Foreground = (Brush)Application.Current.FindResource("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(k, Dock.Right);
            dock.Children.Add(k);
        }
        icon.Margin = new Thickness(0, 0, 10, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(icon);
        dock.Children.Add(text is string s ? new TextBlock { Text = s, VerticalAlignment = VerticalAlignment.Center } : (UIElement)text);
        var button = new Button
        {
            Content = dock,
            Style = (Style)Application.Current.FindResource("PanelRowButton"),
            ToolTip = tip,
        };
        button.Click += (_, _) =>
        {
            Close();
            action();
        };
        return button;
    }
}
