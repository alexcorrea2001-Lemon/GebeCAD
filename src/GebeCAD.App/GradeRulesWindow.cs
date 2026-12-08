using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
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
    private readonly ListBox list = new() { Height = 140, Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBox numberBox = new() { Width = 70, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBox nameBox = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly Grid steps = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly List<(TextBox Dx, TextBox Dy)> boxes = [];
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };

    public GradeRulesWindow(Func<PatternDocument> document, Func<ICommand, string?> run)
    {
        this.document = document;
        this.run = run;
        Title = "Reglas de escalado";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("UiFont");

        list.SelectionChanged += (_, _) => { if (list.SelectedItem is GradeRule r) Show(r); };
        Button Make(string text, Action action)
        {
            var b = new Button { Content = text, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => action();
            return b;
        }
        var buttons = new WrapPanel();
        buttons.Children.Add(Make("Nueva", New));
        buttons.Children.Add(Make("Guardar regla", Save));
        buttons.Children.Add(Make("Borrar regla", Delete));
        buttons.Children.Add(Make("Exportar CSV…", Export));
        var close = new Button { Content = "Cerrar", IsCancel = true, Padding = new Thickness(18, 5, 18, 5), HorizontalAlignment = HorizontalAlignment.Right };

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Reglas guardadas", Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(list);
        panel.Children.Add(new TextBlock { Text = "Número de regla (1 a 9999)", Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(numberBox);
        panel.Children.Add(new TextBlock { Text = "Nombre (opcional: «Costado», «Hombro»…)", Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(nameBox);
        panel.Children.Add(new TextBlock { Text = $"Cuánto se mueve el punto en cada salto de talla ({Units.Symbol})", Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(steps);
        panel.Children.Add(message);
        panel.Children.Add(buttons);
        panel.Children.Add(close);
        Content = panel;
        Refresh(null);
        New();
    }

    private PatternDocument Doc => document();

    private void Refresh(int? select)
    {
        list.ItemsSource = null;
        list.ItemsSource = Doc.GradeRules;
        list.DisplayMemberPath = null;
        list.ItemTemplate = null;
        list.Items.Refresh();
        if (select is int n) list.SelectedItem = Doc.GradeRules.FirstOrDefault(r => r.Number == n);
        BuildSteps(list.SelectedItem as GradeRule);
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
        Cell(new TextBlock { Text = "Salto" }, 0, 0);
        Cell(new TextBlock { Text = "ΔX", Margin = new Thickness(6, 0, 0, 3) }, 0, 1);
        Cell(new TextBlock { Text = "ΔY", Margin = new Thickness(6, 0, 0, 3) }, 0, 2);
        for (var i = 0; i < sizes.StepCount; i++)
        {
            steps.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var step = rule is not null && i < rule.Steps.Count ? rule.Steps[i] : Vec2.Zero;
            var dx = new TextBox { Text = Units.Format(step.X), Margin = new Thickness(6, 0, 0, 4) };
            var dy = new TextBox { Text = Units.Format(step.Y), Margin = new Thickness(6, 0, 0, 4) };
            Cell(new TextBlock { Text = $"{sizes.Names[i]} → {sizes.Names[i + 1]}", VerticalAlignment = VerticalAlignment.Center }, i + 1, 0);
            Cell(dx, i + 1, 1);
            Cell(dy, i + 1, 2);
            boxes.Add((dx, dy));
        }
        if (sizes.StepCount == 0) Cell(new TextBlock { Text = "Solo hay una talla. Añade tallas en «Tallas».", TextWrapping = TextWrapping.Wrap }, 0, 0);
    }

    private void Show(GradeRule r)
    {
        numberBox.Text = r.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        nameBox.Text = r.Name;
        BuildSteps(r);
        message.Text = $"Puntos con esta regla: {Doc.Points.Count(p => Doc.RuleOf(p)?.Number == r.Number)}.";
    }

    private void New()
    {
        list.SelectedItem = null;
        var next = Doc.GradeRules.Count == 0 ? 1 : Doc.GradeRules.Max(r => r.Number) + 1;
        numberBox.Text = next.ToString(System.Globalization.CultureInfo.InvariantCulture);
        nameBox.Text = "";
        BuildSteps(null);
        message.Text = "";
    }

    private void Save()
    {
        if (!int.TryParse(numberBox.Text.Trim(), out var number))
        {
            message.Text = "Escribe el número de la regla (1 a 9999).";
            return;
        }
        var list2 = new List<Vec2>();
        foreach (var (dx, dy) in boxes)
        {
            if (!Units.TryParse(dx.Text, out var x) || !Units.TryParse(dy.Text, out var y))
            {
                message.Text = "Hay un incremento que no es un número. Escribe, por ejemplo, 0,5";
                return;
            }
            list2.Add(new Vec2(x, y));
        }
        var existed = Doc.GradeRules.Any(r => r.Number == number);
        if (run(new SaveGradeRuleCommand(new GradeRule(number, nameBox.Text.Trim(), list2))) is { } error)
        {
            message.Text = error;
            return;
        }
        Refresh(number);
        message.Text = existed ? $"Regla {number} cambiada (y los puntos que la llevaban)." : $"Regla {number} guardada.";
    }

    private void Delete()
    {
        if (!int.TryParse(numberBox.Text.Trim(), out var number)) return;
        if (run(new DeleteGradeRuleCommand(number)) is { } error)
        {
            message.Text = error;
            return;
        }
        Refresh(null);
        New();
        message.Text = $"Regla {number} borrada. Los puntos se quedan con su escalado.";
    }

    private void Export()
    {
        if (Doc.GradeRules.Count == 0)
        {
            message.Text = "No hay reglas que exportar.";
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (punto y coma)|*.csv", FileName = "reglas.csv" };
        if (dialog.ShowDialog(this) != true) return;
        File.WriteAllText(dialog.FileName, GradeRules.ToCsv(Doc), new UTF8Encoding(true));
        message.Text = $"Reglas exportadas a {Path.GetFileName(dialog.FileName)}.";
    }
}
