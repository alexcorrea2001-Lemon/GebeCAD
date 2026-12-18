using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using GebeCAD.App.Tools;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Valores exactos junto al cursor (doble botón o Tab): «el clic que harías aquí, pero con valores
/// escritos». Muestra los mismos campos que el panel de la herramienta y, si mide sobre una línea,
/// Ini/Fin, cm/% y la flecha de dirección.
/// </summary>
internal sealed class ValuePopup
{
    private readonly UIElement placementTarget;
    private readonly Action changed;
    private readonly Action<string> report;
    private readonly Func<int> errorCount;
    private readonly Popup popup;
    private readonly List<TextBox> boxes = [];
    private ITool? tool;
    private ToolInputs? inputs;
    private Vec2 screen;
    private Vec2 world;
    private ToggleButton? ini, fin, cm, pct;

    /// <param name="changed">Algo cambió (repintar el lienzo y el panel).</param>
    /// <param name="errorCount">Número de errores mostrados hasta ahora (para saber si la herramienta rechazó los valores).</param>
    public ValuePopup(UIElement placementTarget, Action changed, Action<string> report, Func<int> errorCount)
    {
        this.placementTarget = placementTarget;
        this.changed = changed;
        this.report = report;
        this.errorCount = errorCount;
        popup = new Popup
        {
            PlacementTarget = placementTarget,
            Placement = PlacementMode.Relative,
            StaysOpen = false,
            AllowsTransparency = true,
        };
        popup.Closed += (_, _) => Cleanup();
    }

    public bool IsOpen => popup.IsOpen;

    /// <summary>Esquina superior izquierda del recuadro respecto al lienzo (px).</summary>
    public Vec2 Offset => new(popup.HorizontalOffset, popup.VerticalOffset);
    public FrameworkElement? Content => popup.Child as FrameworkElement;

    /// <summary>Abre el pop-up. Devuelve el motivo si no se puede abrir aquí (null si se abrió).</summary>
    public string? Show(ITool activeTool, Vec2 screenPx, Vec2 worldMm, (int? Id, Vec2 Position) snap, Vec2? anchorPx = null)
    {
        if (activeTool.Inputs is not { } fields) return "Esta herramienta no necesita valores: haz clic en el lienzo.";
        var lineTool = activeTool as ILineMeasureTool;
        var line = lineTool?.LineAt(screenPx);
        if (lineTool is not null && line is null) return "Abre los valores exactos sobre una línea.";

        tool = activeTool;
        inputs = fields;
        screen = screenPx;
        world = worldMm;
        if (fields.PositionField is int pf)
        {
            fields.Values[pf] = Units.Format(snap.Position.X);
            fields.Values[pf + 1] = Units.Format(snap.Position.Y);
        }
        if (lineTool is not null)
        {
            lineTool.FromStartOverride = lineTool.NearestIsStart(line!, worldMm);
            lineTool.PopupLine = line;
        }

        popup.Child = Build(fields, lineTool);
        // Junto al cursor pero separado, y del lado contrario a la línea que se dibuja: no tapa ni el punto ni la línea.
        var child = (FrameworkElement)popup.Child;
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var area = placementTarget.RenderSize;
        var at = GebeCAD.Core.Ui.PopupPlacement.Place(screenPx, anchorPx, child.DesiredSize.Width, child.DesiredSize.Height, area.Width, area.Height);
        popup.HorizontalOffset = at.X;
        popup.VerticalOffset = at.Y;
        popup.IsOpen = true;
        changed();
        popup.Dispatcher.BeginInvoke(() =>
        {
            if (boxes.Count == 0) return;
            boxes[0].Focus();
            Keyboard.Focus(boxes[0]);
            boxes[0].SelectAll();
        });
        return null;
    }

    /// <summary>Elige el extremo desde el que se mide (Ini = true).</summary>
    public void SetFromStart(bool fromStart)
    {
        if (tool is not ILineMeasureTool lt) return;
        lt.FromStartOverride = fromStart;
        if (ini is not null) ini.IsChecked = fromStart;
        if (fin is not null) fin.IsChecked = !fromStart;
        changed();
    }

    public void SetValue(int index, string text) => boxes[index].Text = text;

    /// <summary>Botón «Mitad»: 50 % de la línea y aceptar.</summary>
    public bool Half()
    {
        if (inputs is not { } fields || boxes.Count == 0 || fields.Options.Length == 0) return false;
        SetPercent(fields, true);
        boxes[0].Text = "50";
        return Accept();
    }

    /// <summary>Aceptar: valida, aplica y cierra. False si algún campo no es válido (el pop-up sigue abierto).</summary>
    public bool Accept()
    {
        if (tool is null || inputs is null) return false;
        var ok = true;
        for (var bi = 0; bi < boxes.Count; bi++)
        {
            var box = boxes[bi];
            var valid = inputs.TextFields.Contains(bi) || string.IsNullOrWhiteSpace(box.Text) || Calculator.TryEvaluate(box.Text, out _, out _);
            if (valid) box.ClearValue(Control.BorderBrushProperty);
            else
            {
                box.BorderBrush = DialogParts.Res("ErrorBrush");
                if (ok)
                {
                    box.Focus();
                    box.SelectAll();
                }
                ok = false;
            }
        }
        if (!ok)
        {
            report("Hay un valor que no es un número ni una operación válida (por ejemplo 12,5 o 40/4).");
            return false;
        }
        var (t, s, w) = (tool, screen, world);
        var positional = inputs.PositionField is not null;
        var errors = errorCount();
        // La herramienta actúa con el extremo elegido.
        if (positional) t.Submit();
        else t.ApplyAt(s, w);
        if (errorCount() != errors)
        {
            // La herramienta no pudo con esos valores (y ya dijo por qué): se corrigen aquí mismo.
            changed();
            if (boxes.Count > 0)
            {
                boxes[0].Focus();
                boxes[0].SelectAll();
            }
            return false;
        }
        popup.IsOpen = false;
        changed();
        return true;
    }

    public void Close() => popup.IsOpen = false;

    private void Cleanup()
    {
        if (tool is ILineMeasureTool lt)
        {
            lt.FromStartOverride = null;
            lt.PopupLine = null;
        }
        tool = null;
        inputs = null;
        boxes.Clear();
        ini = fin = cm = pct = null;
        changed();
        placementTarget.Focus();
    }

    private Border Build(ToolInputs fields, ILineMeasureTool? lineTool)
    {
        boxes.Clear();
        var stack = new StackPanel { Margin = new Thickness(12, 10, 12, 10), Width = 230 };
        stack.Children.Add(new TextBlock { Text = fields.Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });

        if (lineTool is not null)
        {
            stack.Children.Add(Caption(lineTool.EndCaption));
            ini = Toggle("Ini", "Desde el inicio de la línea", () => SetFromStart(true));
            fin = Toggle("Fin", "Desde el final de la línea", () => SetFromStart(false));
            ini.IsChecked = lineTool.FromStartOverride == true;
            fin.IsChecked = lineTool.FromStartOverride == false;
            stack.Children.Add(Segmented(ini, fin));
        }

        for (var i = 0; i < fields.Labels.Length; i++)
        {
            var index = i;
            stack.Children.Add(Caption(lineTool is not null && i == 0 ? "Valor" : Units.Text(fields.Labels[i])));
            var box = new TextBox { Text = fields.Values[i], Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(4, 3, 4, 3) };
            box.TextChanged += (_, _) =>
            {
                fields.Values[index] = box.Text;
                if (lineTool is { OptionIsPercent: true } && index == 0 && fields.Options.Length > 0)
                {
                    var isPct = box.Text.Trim().EndsWith('%');
                    if (isPct && !fields.Options[0]) SetPercent(fields, true);
                }
                changed();
            };
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Accept();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    Close();
                    e.Handled = true;
                }
            };
            boxes.Add(box);
            stack.Children.Add(box);
        }

        if (lineTool is { OptionIsPercent: true } && fields.Options.Length > 0)
        {
            cm = Toggle(Units.Symbol, "El valor es una distancia", () => SetPercent(fields, false));
            pct = Toggle("%", "El valor es un porcentaje del largo de la línea", () => SetPercent(fields, true));
            cm.IsChecked = !fields.Options[0];
            pct.IsChecked = fields.Options[0];
            var half = new Button { Content = "Mitad", ToolTip = "A la mitad de la línea", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, 0, 8), VerticalAlignment = VerticalAlignment.Top };
            half.Click += (_, _) => Half();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { Segmented(cm, pct), half } };
            stack.Children.Add(row);
        }
        else
        {
            for (var i = 0; i < fields.OptionTexts.Length; i++)
            {
                var index = i;
                System.Windows.Controls.Primitives.ToggleButton check = fields.ExclusiveOptions
                    ? new RadioButton { GroupName = "popup-" + fields.Title }
                    : new CheckBox();
                check.Content = new TextBlock { Text = fields.OptionTexts[i], TextWrapping = TextWrapping.Wrap };
                check.IsChecked = fields.Options[i];
                check.Margin = new Thickness(0, 0, 0, 8);
                check.Checked += (_, _) => { fields.SelectOption(index); changed(); };
                check.Unchecked += (_, _) =>
                {
                    if (fields.ExclusiveOptions) return;
                    fields.Options[index] = false;
                    changed();
                };
                stack.Children.Add(check);
            }
        }

        var accept = new Button { Content = "Aceptar", Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 4, 6, 0) };
        accept.Click += (_, _) => Accept();
        var cancel = new Button { Content = "Cancelar", Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 4, 0, 0) };
        cancel.Click += (_, _) => Close();
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { accept, cancel } });
        stack.Children.Add(new TextBlock
        {
            Text = "Intro: aceptar · Esc: cancelar · admite operaciones (12,5+3)",
            FontSize = 10.5, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap,
            Foreground = DialogParts.Res("MutedTextBrush"),
        });

        return new Border
        {
            Background = DialogParts.Res("PopupBackBrush"),
            BorderBrush = DialogParts.Res("PopupBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 12, 12),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.18 },
            Child = stack,
        };
    }

    private void SetPercent(ToolInputs fields, bool percent)
    {
        if (fields.Options.Length == 0) return;
        fields.Options[0] = percent;
        if (cm is not null) cm.IsChecked = !percent;
        if (pct is not null) pct.IsChecked = percent;
        changed();
    }

    private static TextBlock Caption(string text) => new()
    {
        Text = text, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 3), TextWrapping = TextWrapping.Wrap,
        Foreground = DialogParts.Res("MutedTextBrush"),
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
