using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Buscador de comandos (Ctrl+K): se escribe lo que se quiere hacer y se elige con las flechas e Intro.
/// </summary>
internal sealed class CommandPalette
{
    private readonly Action<string> execute;
    private readonly Popup popup;
    private readonly TextBox box = new() { FontSize = 14, Padding = new Thickness(8, 6, 8, 6), BorderThickness = new Thickness(0, 0, 0, 1) };
    private readonly StackPanel list = new() { Margin = new Thickness(4) };
    private readonly TextBlock empty = new()
    {
        Text = "No hay ninguna herramienta con ese nombre. Prueba con otra palabra.",
        Margin = new Thickness(10, 8, 10, 10), TextWrapping = TextWrapping.Wrap,
    };
    private IReadOnlyList<UiCommand> results = [];
    private int selected;

    public CommandPalette(UIElement placementTarget, Action<string> execute)
    {
        this.execute = execute;
        empty.Foreground = DialogParts.Res("MutedTextBrush");
        var panel = new StackPanel { Children = { box, list } };
        Content = new Border
        {
            Width = 420,
            Background = DialogParts.Res("PopupBackBrush"),
            BorderBrush = DialogParts.Res("PopupBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(12, 0, 12, 12),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.18 },
            Child = panel,
        };
        popup = new Popup
        {
            Child = Content,
            PlacementTarget = placementTarget,
            Placement = PlacementMode.Relative,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.None,
        };
        box.TextChanged += (_, _) => Filter();
        box.PreviewKeyDown += OnKey;
        popup.Opened += (_, _) => box.Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            Keyboard.Focus(box);
        });
    }

    /// <summary>Entre qué órdenes se busca: con la marcada a la vista, las suyas van delante.</summary>
    public Func<IReadOnlyList<UiCommand>> Among { get; set; } = () => CommandCatalog.All;

    public FrameworkElement Content { get; }
    public bool IsOpen => popup.IsOpen;
    public IReadOnlyList<UiCommand> Results => results;

    public string Query
    {
        get => box.Text;
        set => box.Text = value;
    }

    public void Open()
    {
        box.Text = "";
        Filter();
        var target = (FrameworkElement)popup.PlacementTarget;
        popup.HorizontalOffset = Math.Max(0, (target.ActualWidth - 444) / 2);
        popup.VerticalOffset = 12;
        popup.IsOpen = true;
    }

    public void Close() => popup.IsOpen = false;

    /// <summary>Ejecuta el resultado marcado (Intro).</summary>
    public void RunSelected()
    {
        if (results.Count == 0) return;
        var id = results[selected].Id;
        Close();
        execute(id);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                Select(selected + 1);
                break;
            case Key.Up:
                Select(selected - 1);
                break;
            case Key.Enter:
                RunSelected();
                break;
            case Key.Escape:
                Close();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Filter()
    {
        results = CommandSearch.Find(box.Text, Among());
        list.Children.Clear();
        if (results.Count == 0) list.Children.Add(empty);
        foreach (var command in results)
        {
            var key = new TextBlock { Text = command.Key ?? "", FontSize = 11, Foreground = DialogParts.Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(key, Dock.Right);
            var where = new TextBlock
            {
                Text = MenuLayout.PlaceOf(MenuLayout.Current, command.Id),
                FontSize = 11, Foreground = DialogParts.Res("MutedTextBrush"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
            };
            DockPanel.SetDock(where, Dock.Right);
            var icon = Ribbon.Icon(command, 18);
            icon.Margin = new Thickness(0, 0, 10, 0);
            var row = new Button
            {
                Style = (Style)Application.Current.FindResource("PanelRowButton"),
                Foreground = DialogParts.Res("NavyBrush"),
                Content = new DockPanel { Children = { key, where, icon, new TextBlock { Text = command.Name, VerticalAlignment = VerticalAlignment.Center, Foreground = DialogParts.Res("TextBrush") } } },
            };
            var id = command.Id;
            row.Click += (_, _) =>
            {
                Close();
                execute(id);
            };
            list.Children.Add(row);
        }
        Select(0);
    }

    private void Select(int index)
    {
        if (results.Count == 0) return;
        selected = Math.Clamp(index, 0, results.Count - 1);
        var rows = list.Children.OfType<Button>().ToList();
        for (var i = 0; i < rows.Count; i++) rows[i].Tag = i == selected ? "on" : null;
    }
}
