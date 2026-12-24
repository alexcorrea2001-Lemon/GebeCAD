using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Tools;
using GebeCAD.Core.Model;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Panel de datos con seguimiento (0.37): flechas para pasar al anterior y al siguiente (guardando lo cambiado), «Seguimiento» para que
/// vaya pasando solo, un filtro y los datos.
/// </summary>
internal sealed class InfoPanel : StackPanel
{
    private static readonly (string Name, double Seconds)[] Speeds = [("Despacio", 2.5), ("Normal", 1.4), ("Deprisa", 0.6)];
    private static int speed = 1;

    private readonly InfoTool tool;
    private readonly TextBlock where = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
    private readonly ToggleButton track;
    private readonly StackPanel body = new();
    private readonly TextBlock message = DialogParts.Message();
    private readonly Button apply;
    private readonly DispatcherTimer timer = new();
    private readonly Dictionary<string, Func<string>> readers = [];
    private IReadOnlyList<InfoField> loaded = [];

    public InfoPanel(InfoTool tool)
    {
        this.tool = tool;
        Children.Add(where);

        var previous = Arrow("\uE76B", "Anterior (en contra del reloj); guarda lo cambiado", -1);
        var next = Arrow("\uE76C", "Siguiente (en el sentido del reloj); guarda lo cambiado", 1);
        track = new ToggleButton { Content = "Seguimiento", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 6, 0), ToolTip = "Va pasando solo de uno a otro; vuelve a pulsar para parar en el que quieras" };
        track.Checked += (_, _) => Start();
        track.Unchecked += (_, _) => timer.Stop();
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(previous, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        bar.Children.Add(previous);
        bar.Children.Add(next);
        bar.Children.Add(track);
        Children.Add(bar);

        if (tool.Filters.Count > 0) Children.Add(DialogParts.Field("Pasar por", List(tool.Filters, tool.Filter, i =>
        {
            tool.Filter = i;
            Head();
        })));
        Children.Add(body);
        Children.Add(message);
        apply = DialogParts.Btn("Aplicar", () => Save(), "Guarda los cambios (Intro)");
        apply.HorizontalAlignment = HorizontalAlignment.Right;
        if (Application.Current.TryFindResource("AccentButtonStyle") is Style accent) apply.Style = accent;
        Children.Add(apply);
        Children.Add(DialogParts.Field("Velocidad del seguimiento", List([.. Speeds.Select(s => s.Name)], speed, i =>
        {
            speed = i;
            timer.Interval = TimeSpan.FromSeconds(Speeds[speed].Seconds);
        })));

        timer.Tick += (_, _) =>
        {
            if (!Go(1)) track.IsChecked = false;
        };
        tool.Moved += Load;
        Unloaded += (_, _) => Stop();
        Load();
    }

    /// <summary>Deja de escuchar a la herramienta (al cambiar a otra).</summary>
    public void Stop()
    {
        timer.Stop();
        tool.Moved -= Load;
    }

    /// <summary>¿Hay algo escrito sin aplicar?</summary>
    private bool Dirty => loaded.Any(f => readers.TryGetValue(f.Key, out var read) && read() != f.Value);

    private void Start()
    {
        timer.Interval = TimeSpan.FromSeconds(Speeds[speed].Seconds);
        if (Go(1)) timer.Start();
        else track.IsChecked = false;
    }

    /// <summary>Guarda lo cambiado y pasa al siguiente o al anterior.</summary>
    internal bool Go(int direction)
    {
        if (Dirty && !Save()) return false;
        if (tool.Go(direction)) return true;
        DialogParts.Note(message, "No hay ninguno por el que pasar.", error: true);
        return false;
    }

    internal bool Save()
    {
        var error = tool.Apply(key => readers[key]());
        if (error is not null)
        {
            DialogParts.Note(message, error, error: true);
            return false;
        }
        Load();
        return true;
    }

    /// <summary>El patrón ha cambiado (deshacer, otra herramienta…): se vuelve a leer si no hay nada a medio escribir.</summary>
    public void Refresh()
    {
        if (Dirty) return;
        var now = tool.Fields();
        if (now.Count == loaded.Count && now.Zip(loaded).All(p => p.First.Key == p.Second.Key && p.First.Value == p.Second.Value && Same(p.First.Items, p.Second.Items))) Head();
        else Load();
    }

    private static bool Same(IReadOnlyList<string>? a, IReadOnlyList<string>? b) => a is null ? b is null : b is not null && a.SequenceEqual(b);

    /// <summary>Escribe un dato como si se hiciera a mano (prueba de humo).</summary>
    internal void Set(string key, string value) => setters[key](value);

    private readonly Dictionary<string, Action<string>> setters = [];

    private void Head() => where.Text = tool.Where ?? Units.Text(GebeCAD.Core.Ui.Guide.StepOf(tool.Hint));

    private void Load()
    {
        Head();
        DialogParts.Note(message, "");
        loaded = tool.Fields();
        body.Children.Clear();
        readers.Clear();
        setters.Clear();
        apply.Visibility = loaded.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var field in loaded) body.Children.Add(Make(field));
    }

    private UIElement Make(InfoField field)
    {
        switch (field.Kind)
        {
            case InfoFieldKind.Choice:
                var list = List(field.Items!, int.Parse(field.Value, System.Globalization.CultureInfo.InvariantCulture), null);
                Bind(() => list.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), v => list.SelectedIndex = int.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
                return DialogParts.Field(field.Label, list);
            case InfoFieldKind.Check:
                var check = new CheckBox { Content = field.Label, IsChecked = field.Value == "1", Margin = new Thickness(0, 0, 0, 8) };
                Bind(() => check.IsChecked == true ? "1" : "", v => check.IsChecked = v == "1");
                return check;
            case InfoFieldKind.Letters:
                return Attributes(field);
            case InfoFieldKind.Note:
                return new TextBlock { Text = field.Value, TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 18, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(0, 0, 0, 10) };
            default:
                var box = DialogParts.Box(field.Value);
                box.ToolTip = field.Tip;
                box.KeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    Save();
                    e.Handled = true;
                };
                Bind(() => box.Text, v => box.Text = v);
                return DialogParts.Field(field.Label, box);
        }

        void Bind(Func<string> read, Action<string> write) => (readers[field.Key], setters[field.Key]) = (read, write);
    }

    /// <summary>Un botón por atributo, con su explicación al pasar por encima; debajo, qué hacen los puestos.</summary>
    private UIElement Attributes(InfoField field)
    {
        var meaning = DialogParts.Caption("");
        meaning.TextWrapping = TextWrapping.Wrap;
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        var buttons = new List<(char Letter, string Name, string Use, ToggleButton Button)>();
        foreach (var k in PointInfo.Known)
        {
            var b = new ToggleButton { Content = k.Letter.ToString(), Width = 28, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4), IsChecked = field.Value.Contains(k.Letter), ToolTip = $"{k.Name}: {k.Use}" };
            b.Checked += (_, _) => Explain();
            b.Unchecked += (_, _) => Explain();
            row.Children.Add(b);
            buttons.Add((k.Letter, k.Name, k.Use, b));
        }
        void Explain() => meaning.Text = string.Join("\n", buttons.Where(b => b.Button.IsChecked == true).Select(b => $"{b.Letter} · {b.Name}: {b.Use}."));
        Explain();
        readers[field.Key] = () => new string([.. buttons.Where(b => b.Button.IsChecked == true).Select(b => b.Letter).Order()]);
        setters[field.Key] = v =>
        {
            foreach (var b in buttons) b.Button.IsChecked = v.Contains(b.Letter);
        };
        return DialogParts.Field(field.Label, new StackPanel { Children = { row, meaning } });
    }

    private static ComboBox List(IReadOnlyList<string> items, int selected, Action<int>? changed)
    {
        var list = new ComboBox { ItemsSource = items, SelectedIndex = selected, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (changed is not null) list.SelectionChanged += (_, _) => changed(list.SelectedIndex);
        return list;
    }

    private Button Arrow(string glyph, string tip, int direction)
    {
        var b = new Button { Content = new TextBlock { Text = glyph, FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("GlyphFont"), FontSize = 13 }, Padding = new Thickness(12, 5, 12, 5), ToolTip = tip };
        b.Click += (_, _) =>
        {
            track.IsChecked = false;
            Go(direction);
        };
        return b;
    }
}
