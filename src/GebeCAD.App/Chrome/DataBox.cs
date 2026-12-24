using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GebeCAD.App.Tools;
using GebeCAD.Core.Input;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Caja de datos común (0.28), la misma para todas las herramientas: qué toca hacer, las opciones, los campos fijos (Ini, Fin, X, Y, Dist y
/// Ang), Cursor | Valor y Aceptar, Cancelar y Aplicar. Desde la 0.53 solo salen los datos que hacen falta con lo que hay elegido.
/// Está en el panel derecho y es también lo que sale junto al cursor con los dos botones del ratón.
/// Lo que escribes sale en negro; lo que mide el ratón, en gris.
/// </summary>
/// <remarks>
/// Lo que mide el ratón es un rótulo encima del campo, nunca el texto del campo (0.52.1): cada cambio en un campo de texto se le cuenta al
/// servicio de escritura de Windows, y con el ratón en marcha eso paraba la ventana décimas de segundo cada poco.
/// </remarks>
internal sealed class DataBox : StackPanel
{
    private readonly ITool tool;
    private readonly ToolInputs fields;
    private readonly DataBoxHost host;
    private readonly ILineMeasureTool? line;
    private readonly Dictionary<DataField, TextBox> six = [];

    /// <summary>Lo que mide el ratón, encima de cada uno de los seis campos.</summary>
    private readonly Dictionary<DataField, TextBlock> measured = [];
    private readonly Dictionary<int, TextBox> extra = [];
    private readonly Dictionary<int, ComboBox> lists = [];

    /// <summary>Lo que se enseña o se esconde según lo elegido, y cuándo.</summary>
    private readonly List<(FrameworkElement Element, Func<bool> When)> parts = [];
    private readonly Dictionary<DataField, TextBlock> names = [];
    private readonly Grid grid = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock legend;

    /// <summary>«Más opciones» y lo que hay plegado dentro.</summary>
    private readonly StackPanel more = new();
    private readonly Button moreButton;
    private string? layout;
    private readonly TextBlock step;
    private readonly ToggleButton cursorMode, valueMode;
    private ToggleButton? cm, pct, ini, fin;
    private bool syncing;

    public DataBox(ITool tool, ToolInputs fields, DataBoxHost host)
    {
        (this.tool, this.fields, this.host) = (tool, fields, host);
        line = tool as ILineMeasureTool;

        step = Muted("", 11.5);
        step.Margin = new Thickness(0, 0, 0, 8);
        Children.Add(step);
        legend = Muted("", 11.5);
        legend.Margin = new Thickness(0, 0, 0, 5);
        moreButton = new Button { HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(4, 2, 6, 2), Margin = new Thickness(-4, 0, 0, 8), Style = (Style)Application.Current.FindResource("LinkButton") };
        moreButton.Click += (_, _) =>
        {
            fields.MoreOpen = !fields.MoreOpen;
            Sync();
        };
        BuildOptions();
        BuildExtraFields();
        BuildSixFields();
        if (MeasuresLine) BuildPercentRow();
        Children.Add(moreButton);
        Children.Add(more);
        parts.Add((moreButton, () => fields.HasMore));
        parts.Add((more, () => fields.MoreOpen && fields.HasMore));

        cursorMode = Toggle("Cursor", "Mandan los clics del ratón; los campos enseñan lo que mide", () => host.SetMode(false));
        valueMode = Toggle("Valor", "Manda lo que escribes; un campo vacío lo decide el ratón", () => host.SetMode(true));
        cursorMode.MinWidth = valueMode.MinWidth = 70;
        var mode = Segmented(cursorMode, valueMode);
        Children.Add(mode);
        // Sin nada que pueda dar el ratón o escribirse, no hay modo que elegir.
        parts.Add((mode, () => MeasuresLine || Enumerable.Range(0, fields.Values.Length).Any(i => fields.IsMouseField(i) && fields.Shows(i))));

        var buttons = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -6, 0) };
        buttons.Children.Add(Command("Aceptar", "Hacerlo y terminar; si no hay nada que hacer, salir de la herramienta", () => host.Commit(false)));
        buttons.Children.Add(Command("Cancelar", "Dejarlo sin hacer (Esc); si no hay nada a medias, salir de la herramienta", host.Cancel));
        var apply = Command("Aplicar", "Hacerlo y seguir con la misma herramienta (Intro)", () => host.Commit(true));
        if (Application.Current.TryFindResource("AccentButtonStyle") is Style accent) apply.Style = accent;
        buttons.Children.Add(apply);
        Children.Add(buttons);
        // En las que solo son clics no hay nada que aplicar (0.53).
        bool Applies() => fields.ButtonText is not null || line is not null || Enumerable.Range(0, fields.Values.Length).Any(i => fields.Needs(i) && fields.ItemsOf(i) is null);
        parts.Add((apply, () =>
        {
            buttons.Columns = Applies() ? 3 : 2;
            return Applies();
        }));
        Sync();
    }

    /// <summary>Qué toca hacer ahora. Con la línea ya elegida, escribir la medida (no volver a hacer clic).</summary>
    public static string StepOf(ITool tool) => tool is ILineMeasureTool { OptionIsPercent: true, PopupLine: not null }
        ? "Escribe la medida en Ini (desde el inicio de la línea) o en Fin (desde el final) y pulsa Aplicar"
        : GebeCAD.Core.Ui.Guide.StepOf(Units.Text(tool.Hint));

    /// <summary>Campo en el que se está escribiendo (para dibujar en el lienzo hacia dónde se mide).</summary>
    public static DataField? Focused { get; private set; }

    /// <summary>La herramienta mide por una línea: su primer valor es Ini o Fin.</summary>
    private bool MeasuresLine => line is { OptionIsPercent: true };

    private bool IsLineField(DataField field) => MeasuresLine && (field is DataField.Ini or DataField.Fin);

    // ── Montaje ─────────────────────────────────────────────────────────

    private void BuildOptions()
    {
        if (line is { OptionIsPercent: false, PopupLine: not null })
        {
            Children.Add(Muted(line.EndCaption, 11.5));
            ini = Toggle("Ini", "El del inicio de la línea", () => SetFromStart(true));
            fin = Toggle("Fin", "El del final de la línea", () => SetFromStart(false));
            Children.Add(Segmented(ini, fin));
        }
        // Si mide por una línea, la primera opción es «%» y va con los campos Ini y Fin.
        for (var i = MeasuresLine ? 1 : 0; i < fields.OptionTexts.Length; i++)
        {
            var index = i;
            // Opciones excluyentes: botones de opción, siempre una elegida. Cambiar de modo empieza de nuevo.
            ToggleButton check = fields.ExclusiveOptions ? new RadioButton { GroupName = $"{host.Name}-{fields.Title}" } : new CheckBox();
            check.Content = new TextBlock { Text = fields.OptionTexts[i], TextWrapping = TextWrapping.Wrap };
            check.IsChecked = fields.Options[i];
            check.Margin = new Thickness(0, 0, 0, 8);
            check.Checked += (_, _) =>
            {
                if (fields.ExclusiveOptions && !fields.Options[index]) tool.Cancel();
                fields.SelectOption(index);
                host.Changed();
            };
            check.Unchecked += (_, _) =>
            {
                if (fields.ExclusiveOptions) return;
                fields.Options[index] = false;
                host.Changed();
            };
            (fields.MoreOptions.Contains(index) ? more : this).Children.Add(check);
            parts.Add((check, () => fields.ShowsOption(index)));
        }
    }

    /// <summary>Valores propios de la herramienta que no son ninguno de los seis (número de copias, texto…).</summary>
    private void BuildExtraFields()
    {
        for (var i = 0; i < fields.Labels.Length; i++)
        {
            if ((MeasuresLine && i == 0) || fields.FieldOf(i) is not null) continue;
            var index = i;
            Panel into = fields.More.Contains(i) ? more : this;
            var label = Muted(Units.Text(fields.Labels[i]), 11.5);
            into.Children.Add(label);
            parts.Add((label, () => fields.Shows(index)));
            if (fields.ItemsOf(i) is { } items)
            {
                var list = new ComboBox { ItemsSource = items(), Margin = new Thickness(0, 3, 0, 8), HorizontalAlignment = HorizontalAlignment.Stretch };
                list.SelectedIndex = Math.Min(fields.Choice(i), list.Items.Count - 1);
                list.SelectionChanged += (_, _) =>
                {
                    if (syncing || list.SelectedIndex < 0) return;
                    fields.Values[index] = list.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    host.Changed();
                };
                lists[i] = list;
                into.Children.Add(list);
                parts.Add((list, () => fields.Shows(index)));
                continue;
            }
            var box = NewBox();
            box.Text = fields.Values[i];
            box.Margin = new Thickness(0, 3, 0, 8);
            box.TextChanged += (_, _) =>
            {
                if (syncing) return;
                fields.Values[index] = box.Text;
                host.Changed();
            };
            extra[i] = box;
            into.Children.Add(box);
            parts.Add((box, () => fields.Shows(index)));
        }
    }

    /// <summary>Los campos fijos, de dos en dos como se usan: Ini y Fin, X e Y, Dist y Ang.</summary>
    private static readonly (DataField Left, DataField Right)[] Pairs = [(DataField.Ini, DataField.Fin), (DataField.X, DataField.Y), (DataField.Dist, DataField.Ang)];

    private bool ShowsField(DataField field) => IsLineField(field) || (fields.IndexOf(field) is var i and >= 0 && fields.Shows(i));

    private void BuildSixFields()
    {
        Children.Add(legend);
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        for (var r = 0; r < 3; r++) grid.RowDefinitions.Add(new RowDefinition());
        foreach (var field in DataEntry.Fields.Where(f => IsLineField(f) || fields.IndexOf(f) >= 0))
        {
            var name = new TextBlock { Text = DataEntry.Name(field), VerticalAlignment = VerticalAlignment.Center, ToolTip = Tip(field) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            names[field] = name;
            var box = NewBox();
            box.Margin = new Thickness(0, 0, 0, 6);
            box.ToolTip = Tip(field);
            box.TextChanged += (_, _) => { if (!syncing) Typed(field, box.Text); };
            // Donde el campo escribe su texto: borde, hueco de dentro y los 2 puntos que deja siempre el cursor de escribir.
            var live = new TextBlock
            {
                IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(box.Padding.Left + 3, 0, box.Padding.Right + 3, box.Margin.Bottom), Foreground = DialogParts.Res("MutedTextBrush"),
            };
            measured[field] = live;
            box.GotKeyboardFocus += (_, _) =>
            {
                Focused = field;
                Sync();
                host.Changed();
            };
            box.LostKeyboardFocus += (_, _) =>
            {
                if (Focused == field) Focused = null;
                Sync();
                host.Changed();
            };
            grid.Children.Add(name);
            grid.Children.Add(box);
            grid.Children.Add(live);
            six[field] = box;
        }
        Children.Add(grid);
    }

    /// <summary>
    /// Enseña solo lo que hace falta con lo que hay elegido (0.53). Los campos van de dos en dos; el que se queda sin pareja ocupa toda la fila.
    /// </summary>
    private void Arrange()
    {
        var shown = six.Keys.Where(ShowsField).ToHashSet();
        var state = string.Join(",", parts.Select(p => p.When() ? 1 : 0)) + "|" + string.Join(",", shown) + "|" + fields.MoreOpen + fields.MoreUsed;
        if (state == layout) return;
        layout = state;
        foreach (var (element, when) in parts) element.Visibility = when() ? Visibility.Visible : Visibility.Collapsed;
        moreButton.Content = (fields.MoreOpen ? "▾  Menos opciones" : "▸  Más opciones") + (!fields.MoreOpen && fields.MoreUsed is > 0 and var used ? $" ({used} en uso)" : "");

        grid.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var field in six.Keys)
        {
            var visibility = shown.Contains(field) ? Visibility.Visible : Visibility.Collapsed;
            (names[field].Visibility, six[field].Visibility, measured[field].Visibility) = (visibility, visibility, visibility);
        }
        // Primero las parejas; después, los sueltos, también de dos en dos.
        var rows = Pairs.Where(p => shown.Contains(p.Left) && shown.Contains(p.Right)).Select(p => new[] { p.Left, p.Right }).ToList();
        rows.AddRange(Pairs.Where(p => shown.Contains(p.Left) != shown.Contains(p.Right)).Select(p => shown.Contains(p.Left) ? p.Left : p.Right).Chunk(2));
        for (var row = 0; row < rows.Count; row++)
            for (var k = 0; k < rows[row].Length; k++)
            {
                var (field, alone) = (rows[row][k], rows[row].Length == 1);
                names[field].Margin = new Thickness(k == 0 ? 0 : 10, 0, 6, 0);
                Grid.SetColumn(names[field], k * 2);
                Grid.SetRow(names[field], row);
                foreach (FrameworkElement cell in new FrameworkElement[] { six[field], measured[field] })
                {
                    Grid.SetRow(cell, row);
                    Grid.SetColumn(cell, k * 2 + 1);
                    Grid.SetColumnSpan(cell, alone ? 3 : 1);
                }
            }
        var meanings = rows.SelectMany(r => r).Where(f => fields.IndexOf(f) >= 0).Select(f => (Field: f, Text: fields.Map[fields.IndexOf(f)]!.Value.Meaning))
            .Where(m => m.Text.Length > 0).Select(m => $"{DataEntry.Name(m.Field)}: {m.Text}").ToArray();
        legend.Text = string.Join(" · ", meanings);
        legend.Visibility = meanings.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>¿Se ve ese campo ahora? (Para la prueba de humo.)</summary>
    internal bool IsShown(DataField field) => six.TryGetValue(field, out var box) && box.Visibility == Visibility.Visible;

    internal bool IsShown(int index) => BoxOf(index) is { } box ? box.Visibility == Visibility.Visible && fields.Shows(index) : lists.TryGetValue(index, out var list) && list.Visibility == Visibility.Visible;

    private void BuildPercentRow()
    {
        cm = Toggle(Units.Symbol, "El valor es una distancia", () => SetPercent(false));
        pct = Toggle("%", "El valor es un porcentaje del largo de la línea", () => SetPercent(true));
        cm.MinWidth = pct.MinWidth = 44;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { Segmented(cm, pct) } };
        if (line!.PopupLine is not null)
        {
            var half = new Button { Content = "Mitad", ToolTip = "A la mitad de la línea", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, 0, 10) };
            half.Click += (_, _) => Half();
            row.Children.Add(half);
        }
        Children.Add(row);
    }

    // ── Valores ─────────────────────────────────────────────────────────

    /// <summary>Lo que ha escrito el usuario en ese campo, o null si está vacío (y lo decide el ratón).</summary>
    private string? TypedText(DataField field)
    {
        var index = IsLineField(field) ? 0 : fields.IndexOf(field);
        if (index < 0 || fields.IsEmpty(index)) return null;
        if (MeasuresLine && index == 0 && line!.MeasuresFromStart != (field == DataField.Ini)) return null;
        return fields.Values[index];
    }

    private string LiveText(DataField field) =>
        tool.Live(field) is not double v ? "" : field == DataField.Ang ? $"{v:0.#}".Replace('.', ',') : Units.Format(v);

    private void Typed(DataField field, string text)
    {
        var empty = string.IsNullOrWhiteSpace(text);
        if (IsLineField(field))
        {
            fields.Values[0] = text;
            if (!empty) line!.FromStartOverride = field == DataField.Ini;
            else if (line!.PopupLine is null) line.FromStartOverride = null;
            if (text.Trim().EndsWith('%') && fields.Options.Length > 0) fields.Options[0] = true;
        }
        else if (fields.IndexOf(field) is var at and >= 0) fields.Values[at] = text;
        // Escribir una medida que también puede dar el ratón pasa al modo Valor.
        if (!empty && (IsLineField(field) || fields.IsMouseField(fields.IndexOf(field)))) ToolInputs.ValueMode = true;
        Sync();
        host.Changed();
    }

    /// <summary>Pone al día la caja: el paso, el modo y los números que mide el ratón.</summary>
    public void Sync()
    {
        syncing = true;
        try
        {
            Arrange();
            var now = StepOf(tool);
            if (step.Text != now) step.Text = now;
            (cursorMode.IsChecked, valueMode.IsChecked) = (!ToolInputs.ValueMode, ToolInputs.ValueMode);
            if (cm is not null) cm.IsChecked = !fields.Option;
            if (pct is not null) pct.IsChecked = fields.Option;
            if (ini is not null) ini.IsChecked = line!.FromStartOverride == true;
            if (fin is not null) fin.IsChecked = line!.FromStartOverride == false;
            foreach (var (field, box) in six)
            {
                // Con cada movimiento del ratón pasa por aquí: el campo solo cambia si ha cambiado lo escrito.
                var typed = TypedText(field) ?? "";
                if (box.Text != typed) box.Text = typed;
                var live = typed.Length > 0 || box.IsKeyboardFocused || box.Visibility != Visibility.Visible ? "" : LiveText(field);
                if (measured[field].Text != live) measured[field].Text = live;
            }
            foreach (var (index, list) in lists)
            {
                // La lista puede cambiar mientras se usa (posiciones guardadas).
                if (fields.ItemsOf(index)?.Invoke() is { } items && !items.SequenceEqual(list.Items.OfType<string>())) list.ItemsSource = items;
                if (list.SelectedIndex != fields.Choice(index) && fields.Choice(index) < list.Items.Count) list.SelectedIndex = fields.Choice(index);
            }
            foreach (var (index, box) in extra)
                if (box.Text != fields.Values[index]) box.Text = fields.Values[index];
        }
        finally
        {
            syncing = false;
        }
    }

    /// <summary>Marca en rojo lo que no es un número ni una operación. False si hay algo mal.</summary>
    public bool Validate()
    {
        TextBox? wrong = null;
        for (var i = 0; i < fields.Values.Length; i++)
        {
            if (BoxOf(i) is not { } box || !fields.Needs(i)) continue;
            if (fields.TextFields.Contains(i) || fields.IsEmpty(i) || Calculator.TryEvaluate(fields.Values[i], out _, out _))
                box.ClearValue(Control.BorderBrushProperty);
            else
            {
                box.BorderBrush = DialogParts.Res("ErrorBrush");
                wrong ??= box;
            }
        }
        if (wrong is null) return true;
        wrong.Focus();
        wrong.SelectAll();
        return false;
    }

    private TextBox? BoxOf(int index)
    {
        if (extra.TryGetValue(index, out var own)) return own;
        if (MeasuresLine && index == 0) return six[line!.MeasuresFromStart ? DataField.Ini : DataField.Fin];
        return fields.FieldOf(index) is { } f ? six.GetValueOrDefault(f) : null;
    }

    public void SetValue(int index, string text)
    {
        if (BoxOf(index) is { } box) box.Text = text;
    }

    /// <summary>Pone el cursor de escribir en el primer campo.</summary>
    public void FocusFirst()
    {
        var box = fields.Values.Length == 0 ? null : BoxOf(fields.Values.Length > 1 && extra.ContainsKey(0) && fields.Shows(0) ? 0 : FirstIndex());
        if (box is null || box.Visibility != Visibility.Visible) return;
        box.Focus();
        Keyboard.Focus(box);
        box.SelectAll();
    }

    private int FirstIndex() => MeasuresLine ? 0
        : DataEntry.Fields.Select(fields.IndexOf).FirstOrDefault(i => i >= 0 && fields.Shows(i) && fields.FieldOf(i) is not (DataField.Ini or DataField.Fin));

    /// <summary>Elige el extremo desde el que se mide (Ini = true).</summary>
    public void SetFromStart(bool fromStart)
    {
        if (line is null) return;
        line.FromStartOverride = fromStart;
        Sync();
        host.Changed();
    }

    /// <summary>Botón «Mitad»: 50 % de la línea y aceptar.</summary>
    public bool Half()
    {
        if (!MeasuresLine) return false;
        fields.Options[0] = true;
        SetValue(0, "50");
        return host.Commit(false);
    }

    private void SetPercent(bool percent)
    {
        if (fields.Options.Length > 0) fields.Options[0] = percent;
        Sync();
        host.Changed();
    }

    // ── Piezas ──────────────────────────────────────────────────────────

    private static string Tip(DataField field) => field switch
    {
        DataField.Ini => "Ini: distancia por la línea desde su inicio",
        DataField.Fin => "Fin: distancia por la línea desde su final",
        DataField.Dist => "Dist: distancia, largo o radio",
        DataField.X => "X: en horizontal, + hacia la derecha",
        DataField.Y => "Y: en vertical, + hacia arriba",
        _ => "Ang: ángulo en grados, + en sentido antihorario",
    };

    private TextBox NewBox()
    {
        var box = new TextBox { Padding = new Thickness(4, 3, 4, 3), MinWidth = 0 };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                host.Commit(host.EnterKeepsOpen);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                host.Cancel();
                e.Handled = true;
            }
        };
        return box;
    }

    private static Button Command(string text, string tip, Action action)
    {
        var b = new Button { Content = text, ToolTip = tip, Padding = new Thickness(2, 5, 2, 5), Margin = new Thickness(0, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        b.Click += (_, _) => action();
        return b;
    }

    private static TextBlock Muted(string text, double size) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("MutedTextBrush"),
    };

    private static ToggleButton Toggle(string text, string tip, Action onClick)
    {
        var t = new ToggleButton { Content = text, ToolTip = tip, Style = (Style)Application.Current.FindResource("ModeToggle"), MinWidth = 54 };
        t.Click += (_, _) => onClick();
        return t;
    }

    private static Border Segmented(params ToggleButton[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var i in items) row.Children.Add(i);
        return new Border { Background = DialogParts.Res("SegmentBackBrush"), CornerRadius = new CornerRadius(6), Padding = new Thickness(2), Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Left, Child = row };
    }
}

/// <summary>Lo que la caja de datos pide a quien la enseña (el panel derecho o el recuadro junto al cursor).</summary>
/// <param name="Changed">Cambió un valor o una opción (repintar).</param>
/// <param name="Commit">Hacerlo; true = seguir después (Aplicar), false = terminar (Aceptar). Devuelve si salió bien.</param>
/// <param name="EnterKeepsOpen">Intro es Aplicar (panel) o Aceptar (recuadro).</param>
internal sealed record DataBoxHost(string Name, Action Changed, Func<bool, bool> Commit, Action Cancel, Action<bool> SetMode, bool EnterKeepsOpen);
