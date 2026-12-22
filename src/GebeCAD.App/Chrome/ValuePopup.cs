using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Effects;
using GebeCAD.App.Tools;
using GebeCAD.Core.Geometry;

namespace GebeCAD.App.Chrome;

/// <summary>
/// La caja de datos junto al cursor (los dos botones del ratón, o Tab): «el clic que harías aquí, pero con valores
/// escritos». Es la misma caja del panel derecho (<see cref="DataBox"/>).
/// </summary>
internal sealed class ValuePopup
{
    private readonly UIElement placementTarget;
    private readonly Action changed;
    private readonly Action<string> report;
    private readonly Func<int> errorCount;
    private readonly Action<bool> setMode;
    private readonly Popup popup;
    private DataBox? box;
    private ITool? tool;
    private ToolInputs? inputs;
    private Vec2 screen;
    private Vec2 world;
    private bool modeBefore;
    private bool accepted;

    /// <param name="changed">Algo cambió (repintar el lienzo y el panel).</param>
    /// <param name="errorCount">Número de errores mostrados hasta ahora (para saber si la herramienta rechazó los valores).</param>
    /// <param name="setMode">Pasar a Valor (true) o a Cursor (false).</param>
    public ValuePopup(UIElement placementTarget, Action changed, Action<string> report, Func<int> errorCount, Action<bool> setMode)
    {
        (this.placementTarget, this.changed, this.report, this.errorCount, this.setMode) = (placementTarget, changed, report, errorCount, setMode);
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
        if (!activeTool.HasPopup || activeTool.Inputs is not { } fields) return "Esta herramienta no necesita valores junto al ratón: haz clic en el lienzo, o escríbelos en el panel de la derecha.";
        var lineTool = activeTool as ILineMeasureTool;
        var line = lineTool?.LineAt(screenPx);
        if (lineTool is not null && line is null) return "Abre los valores exactos sobre una línea.";

        (tool, inputs, screen, world) = (activeTool, fields, screenPx, worldMm);
        (modeBefore, accepted) = (ToolInputs.ValueMode, false);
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

        popup.Child = Build(activeTool, fields);
        // Junto al cursor pero separado, y del lado contrario a la línea que se dibuja: no tapa ni el punto ni la línea.
        var child = (FrameworkElement)popup.Child;
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var area = placementTarget.RenderSize;
        var at = GebeCAD.Core.Ui.PopupPlacement.Place(screenPx, anchorPx, child.DesiredSize.Width, child.DesiredSize.Height, area.Width, area.Height);
        popup.HorizontalOffset = at.X;
        popup.VerticalOffset = at.Y;
        popup.IsOpen = true;
        changed();
        var opened = box;
        popup.Dispatcher.BeginInvoke(() => opened?.FocusFirst());
        return null;
    }

    /// <summary>Elige el extremo desde el que se mide (Ini = true).</summary>
    public void SetFromStart(bool fromStart) => box?.SetFromStart(fromStart);

    public void SetValue(int index, string text) => box?.SetValue(index, text);

    /// <summary>Botón «Mitad»: 50 % de la línea y aceptar.</summary>
    public bool Half() => box?.Half() ?? false;

    /// <summary>Aceptar: valida, aplica y cierra. False si algún campo no es válido (el pop-up sigue abierto).</summary>
    public bool Accept() => Commit(false);

    private bool Commit(bool keepOpen)
    {
        if (tool is null || inputs is null || box is null) return false;
        if (!box.Validate())
        {
            report("Hay un valor que no es un número ni una operación válida (por ejemplo 12,5 o 40/4).");
            return false;
        }
        var errors = errorCount();
        // La herramienta actúa con el extremo elegido.
        if (inputs.PositionField is not null) tool.Submit();
        else tool.ApplyAt(screen, world);
        if (errorCount() != errors)
        {
            // La herramienta no pudo con esos valores (y ya dijo por qué): se corrigen aquí mismo.
            changed();
            box?.FocusFirst();
            return false;
        }
        accepted = true;
        // «Aplicar» deja el recuadro abierto para seguir, si la línea en la que se mide sigue ahí.
        if (keepOpen && (tool is not ILineMeasureTool { PopupLine: { } line } lt || (lt.LineAt(screen) is { } now && now.Id == line.Id)))
        {
            box?.Sync();
            changed();
            return true;
        }
        popup.IsOpen = false;
        changed();
        return true;
    }

    public void Close() => popup.IsOpen = false;

    private void Cleanup()
    {
        if (tool is ILineMeasureTool lt) lt.PopupLine = null;
        // Si se cierra sin aceptar, el modo (y los valores) quedan como estaban.
        var mode = accepted ? ToolInputs.ValueMode : modeBefore;
        (tool, inputs, box) = (null, null, null);
        setMode(mode);
        changed();
        placementTarget.Focus();
    }

    private Border Build(ITool activeTool, ToolInputs fields)
    {
        box = new DataBox(activeTool, fields, new DataBoxHost("recuadro", changed, Commit, Close, setMode, EnterKeepsOpen: false));
        var stack = new StackPanel { Margin = new Thickness(12, 10, 12, 12), Width = 244 };
        stack.Children.Add(new TextBlock { Text = fields.Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(box);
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
}
