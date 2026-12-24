using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// Biblioteca de reglas (0.18 #7): reglas de escalado con número y nombre. Se guardan una vez y se ponen en los
/// puntos desde su panel («Regla nº»). Cambiar una regla cambia los puntos que la llevan.
/// </summary>
internal sealed class GradeRulesWindow : Window
{
    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly ListBox list = new() { MaxHeight = 190, BorderThickness = new Thickness(0), Background = Brushes.Transparent };
    private readonly Border listFrame = new();
    private readonly TextBlock emptyList = new()
    {
        Text = "Aún no hay reglas. Escribe una abajo y pulsa «Guardar regla».",
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(10, 8, 10, 8),
    };
    private readonly TextBox numberBox = new() { Padding = new Thickness(4, 3, 4, 3) };
    private readonly TextBox nameBox = new() { Padding = new Thickness(4, 3, 4, 3) };
    private readonly TextBlock editTitle = new() { FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) };
    private readonly Grid steps = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly List<(TextBox Dx, TextBox Dy)> boxes = [];
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), FontWeight = FontWeights.SemiBold };
    private readonly Button deleteButton;
    private readonly Button renumberButton = new() { Content = "Cambiar número", Padding = new Thickness(10, 3, 10, 3), VerticalAlignment = VerticalAlignment.Bottom, ToolTip = "La regla elegida pasa a tener el número escrito; sus puntos la siguen llevando" };

    /// <summary>La regla elegida en la lista, para poder cambiarle el número.</summary>
    private int? chosen;

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static TextBlock Caption(string text) => new() { Text = text, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 0, 0, 3), FontSize = 12 };

    public GradeRulesWindow(Func<PatternDocument> document, Func<ICommand, string?> run)
    {
        this.document = document;
        this.run = run;
        Title = "Reglas de escalado";
        Width = 640;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Res("InspectorBackBrush");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");

        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem { Tag: GradeRule r }) Show(r); };
        Button Make(string text, Action action, string tip)
        {
            var b = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 0), ToolTip = tip };
            b.Click += (_, _) => action();
            return b;
        }

        // Cabecera: qué es una regla.
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Una regla dice cuánto se mueve un punto en cada salto de talla. Guárdala aquí con un número y ponla en los puntos con «Regla nº» en el panel del punto.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Res("MutedTextBrush"),
            Margin = new Thickness(0, 0, 0, 12),
        });

        // Lista de reglas guardadas (o un aviso si no hay ninguna).
        panel.Children.Add(new TextBlock { Text = "Reglas guardadas", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 6) });
        listFrame.Background = Res("CardBrush");
        listFrame.BorderBrush = Res("CardBorderBrush");
        listFrame.BorderThickness = new Thickness(1);
        listFrame.CornerRadius = new CornerRadius(6);
        listFrame.Margin = new Thickness(0, 0, 0, 14);
        panel.Children.Add(listFrame);

        // Tarjeta de la regla que se edita.
        var card = new Border
        {
            Background = Res("CardBrush"),
            BorderBrush = Res("CardBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14),
        };
        var edit = new StackPanel();
        edit.Children.Add(editTitle);
        var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        var numberCol = new StackPanel();
        numberCol.Children.Add(Caption("Número (1–9999)"));
        numberCol.Children.Add(numberBox);
        var nameCol = new StackPanel();
        nameCol.Children.Add(Caption("Nombre (opcional: «Costado», «Hombro»…)"));
        nameCol.Children.Add(nameBox);
        Grid.SetColumn(renumberButton, 2);
        Grid.SetColumn(nameCol, 4);
        renumberButton.Click += (_, _) => Renumber();
        numberBox.TextChanged += (_, _) => ShowRenumber();
        head.Children.Add(numberCol);
        head.Children.Add(renumberButton);
        head.Children.Add(nameCol);
        edit.Children.Add(head);
        edit.Children.Add(Caption($"Cuánto se mueve el punto en cada salto de talla ({Units.Symbol})"));
        edit.Children.Add(steps);
        edit.Children.Add(message);
        card.Child = edit;
        panel.Children.Add(card);

        // Botones: a la izquierda los secundarios, a la derecha guardar y cerrar.
        var bar = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        var save = new Button
        {
            Content = "Guardar regla",
            Padding = new Thickness(16, 5, 16, 5),
            Margin = new Thickness(0, 0, 6, 0),
            Background = Res("TealBrush"),
            Foreground = Res("OnAccentBrush"),
            BorderBrush = Res("TealBrush"),
            FontWeight = FontWeights.SemiBold,
            IsDefault = true,
            ToolTip = "Guardar la regla con este número (si ya existe, se cambia en todos los puntos que la llevan)",
        };
        save.Click += (_, _) => Save();
        var close = new Button { Content = "Cerrar", IsCancel = true, Padding = new Thickness(16, 5, 16, 5) };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(save, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(save);
        bar.Children.Add(Make("Nueva", New, "Empezar una regla nueva con el siguiente número libre"));
        deleteButton = Make("Borrar", Delete, "Borrar la regla elegida (los puntos se quedan con su escalado)");
        deleteButton.Foreground = DialogParts.Res("ErrorBrush");
        bar.Children.Add(deleteButton);
        bar.Children.Add(Make("Asignar tabla…", Import, "Abrir una tabla de reglas exportada (CSV): sustituye a las de este proyecto y cambia los puntos que las llevan"));
        bar.Children.Add(Make("Exportar CSV…", Export, "Guardar todas las reglas en un archivo para Excel"));
        panel.Children.Add(bar);
        Content = new Border { Padding = new Thickness(18), Background = Res("InspectorBackBrush"), Child = panel };
        Refresh(null);
        New();
    }

    private PatternDocument Doc => document();

    private void Refresh(int? select)
    {
        list.Items.Clear();
        foreach (var rule in Doc.GradeRules.OrderBy(r => r.Number))
            list.Items.Add(new ListBoxItem { Content = RuleRow(rule), Tag = rule, Padding = new Thickness(8, 5, 8, 5) });
        listFrame.Child = list.Items.Count == 0 ? emptyList : list;
        emptyList.Foreground = Res("MutedTextBrush");
        if (select is int n) list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault(i => ((GradeRule)i.Tag).Number == n);
        if (list.SelectedItem is null) BuildSteps(null);
    }

    /// <summary>Una regla en una línea: número, nombre, salto (si es igual en todas las tallas) y puntos que la llevan.</summary>
    private FrameworkElement RuleRow(GradeRule rule)
    {
        var step = GradeRules.UniformStep(rule) is { } s
            ? $"ΔX {Units.Format(s.X)} · ΔY {Units.Format(s.Y)} {Units.Symbol} por salto"
            : "salto distinto según la talla";
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = rule.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), FontWeight = FontWeights.SemiBold, Width = 44 });
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = rule.Name.Length > 0 ? rule.Name : "(sin nombre)", FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = $"{step} · {Uses(rule.Number)}", Foreground = Res("MutedTextBrush"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 520 });
        row.Children.Add(text);
        return row;
    }

    /// <summary>Qué piezas usan esa regla y en cuántos puntos (0.54).</summary>
    private string Uses(int number)
    {
        var users = GradeRules.UsersOf(Doc, number);
        static string Points(int n) => n == 1 ? "1 punto" : $"{n} puntos";
        return users.Count == 0 ? "no la usa ningún punto" : string.Join(", ", users.Select(u => $"{u.Piece?.Name ?? "sueltos"} ({Points(u.Points)})"));
    }

    /// <summary>Elige una regla de la lista (prueba de humo).</summary>
    internal void Pick(int number) => list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault(i => ((GradeRule)i.Tag).Number == number);

    /// <summary>Escribe otro número y lo cambia (prueba de humo).</summary>
    internal string Renumber(int number)
    {
        numberBox.Text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Renumber();
        return message.Text;
    }

    private void ShowRenumber() => renumberButton.IsEnabled = chosen is int c && int.TryParse(numberBox.Text.Trim(), out var n) && n != c;

    /// <summary>Le pone a la regla elegida el número escrito.</summary>
    private void Renumber()
    {
        if (chosen is not int from || !int.TryParse(numberBox.Text.Trim(), out var to)) return;
        if (run(new RenumberGradeRuleCommand(from, to)) is { } error)
        {
            Note(error, error: true);
            return;
        }
        Refresh(to);
        Note($"La regla {from} es ahora la {to}. Sus puntos la siguen llevando.");
    }

    private void BuildSteps(GradeRule? rule)
    {
        var sizes = Doc.Sizes;
        steps.Children.Clear();
        steps.RowDefinitions.Clear();
        steps.ColumnDefinitions.Clear();
        boxes.Clear();
        steps.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        steps.ColumnDefinitions.Add(new ColumnDefinition());
        steps.ColumnDefinitions.Add(new ColumnDefinition());
        void Cell(UIElement e, int row, int col)
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, col);
            steps.Children.Add(e);
        }
        steps.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Cell(Caption("Salto de talla"), 0, 0);
        Cell(new TextBlock { Text = "ΔX (horizontal)", Foreground = Res("MutedTextBrush"), FontSize = 12, Margin = new Thickness(8, 0, 0, 3) }, 0, 1);
        Cell(new TextBlock { Text = "ΔY (vertical)", Foreground = Res("MutedTextBrush"), FontSize = 12, Margin = new Thickness(8, 0, 0, 3) }, 0, 2);
        for (var i = 0; i < sizes.StepCount; i++)
        {
            steps.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var step = rule is not null && i < rule.Steps.Count ? rule.Steps[i] : Vec2.Zero;
            var dx = new TextBox { Text = Units.Format(step.X), Margin = new Thickness(8, 0, 0, 5), Padding = new Thickness(4, 2, 4, 2), TextAlignment = TextAlignment.Right };
            var dy = new TextBox { Text = Units.Format(step.Y), Margin = new Thickness(8, 0, 0, 5), Padding = new Thickness(4, 2, 4, 2), TextAlignment = TextAlignment.Right };
            Cell(new TextBlock { Text = $"{sizes.Names[i]} → {sizes.Names[i + 1]}", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) }, i + 1, 0);
            Cell(dx, i + 1, 1);
            Cell(dy, i + 1, 2);
            boxes.Add((dx, dy));
        }
        if (sizes.StepCount == 0) Cell(new TextBlock { Text = "Solo hay una talla. Añade tallas en «Tallas».", TextWrapping = TextWrapping.Wrap }, 0, 0);
    }

    private void Show(GradeRule r)
    {
        chosen = r.Number;
        numberBox.Text = r.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ShowRenumber();
        nameBox.Text = r.Name;
        BuildSteps(r);
        editTitle.Text = $"Regla {r.Number}" + (r.Name.Length > 0 ? $" · {r.Name}" : "");
        deleteButton.IsEnabled = true;
        Note(GradeRules.UsersOf(Doc, r.Number).Count == 0 ? "No la usa ningún punto." : $"La usan: {Uses(r.Number)}.");
    }

    private void New()
    {
        list.SelectedItem = null;
        chosen = null;
        var next = Doc.GradeRules.Count == 0 ? 1 : Doc.GradeRules.Max(r => r.Number) + 1;
        numberBox.Text = next.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ShowRenumber();
        nameBox.Text = "";
        BuildSteps(null);
        editTitle.Text = "Regla nueva";
        deleteButton.IsEnabled = false;
        Note("");
    }

    /// <summary>Mensaje bajo la regla: en verde lo que ha ido bien, en rojo los errores.</summary>
    private void Note(string text, bool error = false)
    {
        message.Text = text;
        message.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        message.Foreground = error ? Res("ErrorBrush") : Res("OkTextBrush");
    }

    private void Save()
    {
        if (!int.TryParse(numberBox.Text.Trim(), out var number))
        {
            Note("Escribe el número de la regla (1 a 9999).", error: true);
            return;
        }
        var list2 = new List<Vec2>();
        foreach (var (dx, dy) in boxes)
        {
            if (!Units.TryParse(dx.Text, out var x) || !Units.TryParse(dy.Text, out var y))
            {
                Note("Hay un incremento que no es un número. Escribe, por ejemplo, 0,5", error: true);
                return;
            }
            list2.Add(new Vec2(x, y));
        }
        var existed = Doc.GradeRules.Any(r => r.Number == number);
        if (run(new SaveGradeRuleCommand(new GradeRule(number, nameBox.Text.Trim(), list2))) is { } error)
        {
            Note(error, error: true);
            return;
        }
        Refresh(number);
        Note(existed ? $"Regla {number} cambiada (y los puntos que la llevaban)." : $"Regla {number} guardada.");
    }

    private void Delete()
    {
        if (!int.TryParse(numberBox.Text.Trim(), out var number)) return;
        if (run(new DeleteGradeRuleCommand(number)) is { } error)
        {
            Note(error, error: true);
            return;
        }
        Refresh(null);
        New();
        Note($"Regla {number} borrada. Los puntos se quedan con su escalado.");
    }

    private void Import()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Tabla de reglas (CSV)|*.csv" };
        if (dialog.ShowDialog(this) != true) return;
        ICommand command;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 5_000_000) throw new ArgumentException("Ese archivo es demasiado grande para ser una tabla de reglas.");
            command = GradeRules.FromCsv(Doc, File.ReadAllText(dialog.FileName));
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Note(e.Message, error: true);
            return;
        }
        if (run(command) is { } error)
        {
            Note(error, error: true);
            return;
        }
        Refresh(null);
        New();
        Note($"Tabla asignada: {Doc.GradeRules.Count} reglas. Los puntos con una regla que no está en ella se quedan sin crecimiento.");
    }

    private void Export()
    {
        if (Doc.GradeRules.Count == 0)
        {
            Note("No hay reglas que exportar.", error: true);
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (punto y coma)|*.csv", FileName = "reglas.csv" };
        if (dialog.ShowDialog(this) != true) return;
        File.WriteAllText(dialog.FileName, GradeRules.ToCsv(Doc), new UTF8Encoding(true));
        Note($"Reglas exportadas a {Path.GetFileName(dialog.FileName)}.");
    }
}
