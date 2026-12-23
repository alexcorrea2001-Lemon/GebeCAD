using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.App.Tools;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>
/// Menú del botón derecho del lienzo (0.28) y formas de situar el siguiente punto: punto medio, marcas, cruce,
/// perpendicular, tangente y a una distancia de un punto o piquete. Valen para un clic y luego vuelve a «Normal».
/// </summary>
public partial class MainWindow
{
    /// <summary>Herramientas en las que un clic sitúa un punto.</summary>
    private static readonly HashSet<string> PointTools =
    [
        "point", "pointOnLine", "line", "curve", "curve2", "arc", "rectangle", "offsetLine", "perpendicular", "splitLine", "addPoint",
        "tangent", "circle", "blend", "setRotate", "rotateLine", "moveLine", "copyLine",
        "move", "notch", "drill", "drillRow", "markPoint", "spreadPoints", "annotation", "measure", "grain", "dart", "seamSpan",
    ];

    private string pointMode = CanvasMenu.Normal;

    /// <summary>Partes, separación o distancia (mm) que pide la forma elegida.</summary>
    private double pointValue;

    /// <summary>Línea y sitio de referencia, cuando la forma necesita dos clics.</summary>
    private (int LineId, Vec2 At)? pointReference;
    private Vec2 mouseScreen;
    private Vec2 mouseWorld;

    /// <summary>Lo último que ofreció el menú (prueba de humo).</summary>
    private IReadOnlyList<CanvasMenuItem> menuItems = [];

    private void SetupCanvas()
    {
        Surface.MenuRequested += OpenCanvasMenu;
        Surface.Cancelled += () =>
        {
            ResetPointMode();
            Unpin();
        };
        Surface.ClickFilter = FilterClick;
        Surface.MoveFilter = FilterMove;
        Surface.Overlay = DrawOverlay;
        Surface.ToolStateChanged += () => editor.ExactClick = false;
        Surface.CursorMoved += _ => dataBox?.Sync();
    }

    // ── Menú ────────────────────────────────────────────────────────────

    private CanvasMenuContext MenuContext()
    {
        var chain = (tools[currentTool] as LineTool)?.Chain;
        return new CanvasMenuContext
        {
            ToolActive = currentTool != "select",
            PlacesPoints = PointTools.Contains(currentTool),
            PointMode = pointMode,
            DrawsLine = chain is not null,
            LinePoints = chain?.Count ?? 0,
            Curve = chain?.Curve ?? false,
            LineLock = chain?.Lock switch
            {
                SegmentLock.Horizontal => "line.horizontal",
                SegmentLock.Vertical => "line.vertical",
                SegmentLock.Perpendicular => "line.perp",
                SegmentLock.Follow => "line.follow",
                _ => null,
            },
            HasSelection = CanDelete,
            HasPiece = editor.SelectedPiece is not null,
            HasElement = editor.SelectedPoint is not null || editor.SelectedLine is not null,
            CanUndo = editor.Undo.CanUndo,
            CanRedo = editor.Undo.CanRedo,
        };
    }

    private void OpenCanvasMenu(Vec2 screenPx, Vec2 worldMm)
    {
        if (markerMode) return;
        // Con «Seleccionar», el menú es de la pieza que hay debajo si no hay nada elegido.
        if (currentTool == "select" && !CanDelete && editor.Document.PieceAt(worldMm) is { } under) editor.SelectPiece(under.Id);
        menuItems = CanvasMenu.Items(MenuContext());
        if (smokeTest) return;
        var menu = BuildCanvasMenu();
        // Después de soltar el ratón: si no, el lienzo le quita el ratón al menú.
        Dispatcher.BeginInvoke(() => menu.IsOpen = true);
    }

    private ContextMenu BuildCanvasMenu()
    {
        var menu = new ContextMenu { PlacementTarget = Surface, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        string? group = null;
        foreach (var item in menuItems)
        {
            if (group is not null && group != item.Group) menu.Items.Add(new Separator());
            group = item.Group;
            var entry = new MenuItem
            {
                Header = item.Text, IsEnabled = item.Enabled, IsChecked = item.Checked,
                FontWeight = item.Id == "ok" ? FontWeights.SemiBold : FontWeights.Normal,
            };
            entry.Click += (_, _) => RunCanvasMenu(item.Id);
            menu.Items.Add(entry);
        }
        return menu;
    }

    internal void RunCanvasMenu(string id)
    {
        MessageText.Text = "";
        var tool = tools[currentTool];
        switch (id)
        {
            case "ok":
                if (pinned is not null || !tool.UsesFinish) CommitValues(false);
                else tool.Finish();
                break;
            case "cancel": CancelValues(); break;
            case "undo" or "redo" or "storePiece" or "settings": Execute(id); break;
            case "info": ShowInfoOfSelection(); break;
            case "removePiece" or "deleteSelection": Execute("delete"); break;
            case "selectAll": SelectAll(); break;
            case "point.divide": AskPointValue(id, "Dividir una línea en partes iguales", "¿En cuántas partes?", "2", false); break;
            case "point.step": AskPointValue(id, "Marcas cada cierta distancia", $"Distancia entre marcas, desde el inicio de la línea ({Units.Symbol})", "", true); break;
            case "point.from": AskPointValue(id, "A una distancia de un punto o piquete", $"Distancia por la línea ({Units.Symbol})", "", true); break;
            case "line.straight": SetSegment(false); break;
            case "line.curve": SetSegment(true); break;
            default:
                if (id.StartsWith("point.", StringComparison.Ordinal)) StartPointMode(id);
                else if (tool is LineTool line) RunLineMenu(line, id);
                break;
        }
        OnDataChanged();
    }

    private void RunLineMenu(LineTool line, string id)
    {
        switch (id)
        {
            case "line.horizontal": Toggle(SegmentLock.Horizontal); break;
            case "line.vertical": Toggle(SegmentLock.Vertical); break;
            case "line.perp": Toggle(SegmentLock.Perpendicular); break;
            case "line.follow": Toggle(SegmentLock.Follow); break;
            case "line.undo": line.Chain.RemoveLast(); break;
            case "line.close": line.Create(true); break;
            case "line.finish": line.Create(false); break;
        }
        void Toggle(SegmentLock to) => line.Chain.Lock = line.Chain.Lock == to ? SegmentLock.None : to;
    }

    /// <summary>Tramo recto o curvo. Elegir «Curva» pasa a dibujar por tramos (una curva necesita más de dos puntos).</summary>
    private void SetSegment(bool curve)
    {
        if (tools[currentTool] is not LineTool line) return;
        line.Chain.Curve = curve;
        if (!curve || line.Inputs.Options[0]) return;
        line.Inputs.Options[0] = true;
        BuildToolInputs(line.Inputs);
    }

    private void SelectAll()
    {
        Execute("select");
        var (lines, points) = editor.Document.UntouchableGeometry();
        editor.SelectMany(editor.Document.Points.Select(p => p.Id).Where(p => !points.Contains(p)),
            editor.Document.Lines.Select(l => l.Id).Where(l => !lines.Contains(l)), false);
    }

    // ── Situar el siguiente punto ───────────────────────────────────────

    private void AskPointValue(string mode, string title, string question, string initial, bool length)
    {
        var window = new Window { Owner = this };
        DialogParts.Setup(window, title, 380);
        var box = DialogParts.Box(initial);
        var message = DialogParts.Message();
        void Ok()
        {
            double value;
            var valid = length ? Units.TryParse(box.Text, out value) && value > 0
                : GebeCAD.Core.Input.Calculator.TryEvaluate(box.Text, out value, out _) && value is >= 2 and <= 100 && Math.Abs(value - Math.Round(value)) < 1e-9;
            if (!valid)
            {
                DialogParts.Note(message, length ? "Escribe una distancia mayor que 0." : "Escribe un número entero entre 2 y 100.", error: true);
                box.Focus();
                box.SelectAll();
                return;
            }
            window.DialogResult = true;
            pointValue = value;
        }
        var cancel = DialogParts.Btn("Cancelar", window.Close);
        cancel.IsCancel = true;
        window.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                DialogParts.Field(question, box), message,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, DialogParts.PrimaryBtn("Aceptar", Ok) } },
            },
        };
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        if (window.ShowDialog() == true) StartPointMode(mode, pointValue);
    }

    internal void StartPointMode(string mode, double value = 0)
    {
        (pointMode, pointValue, pointReference) = (mode, value, null);
        if (mode != CanvasMenu.Normal) ShowResult(PointStep());
        Surface.InvalidateVisual();
    }

    private void ResetPointMode() => (pointMode, pointReference) = (CanvasMenu.Normal, null);

    private string PointStep() => pointMode switch
    {
        "point.mid" => "Punto medio: haz clic en la línea.",
        "point.divide" => $"Haz clic en la línea, cerca de la marca que quieras ({pointValue:0} partes iguales).",
        "point.step" => $"Haz clic en la línea, cerca de la marca que quieras (una cada {Units.Format(pointValue)} {Units.Symbol} desde el inicio).",
        "point.cross" => "Cruce: haz clic cerca de donde se cruzan las dos líneas.",
        "point.perp" when pointReference is null => "Perpendicular: haz clic en la línea, en el sitio de donde sale.",
        "point.tangent" when pointReference is null => "Tangente: haz clic en la línea, en el sitio de donde sale.",
        "point.from" when pointReference is null => "Haz clic en la línea, en el punto o piquete desde el que se mide.",
        "point.from" => "Ahora haz clic hacia el lado de la línea donde lo quieres.",
        "point.perp" or "point.tangent" => "Ahora haz clic hasta dónde llega.",
        _ => "",
    };

    private bool NeedsReference => pointMode is "point.perp" or "point.tangent" or "point.from";

    /// <summary>Sitio que da la forma elegida con el ratón ahí, o el motivo de que no pueda.</summary>
    private (Vec2? At, string? Why) Pick(Vec2 screenPx, Vec2 worldMm)
    {
        var doc = editor.Document;
        var near = 12 / Surface.View.PixelsPerMm;
        try
        {
            if (pointMode == "point.cross")
                return PointPick.NearestIntersection(doc, worldMm, 2 * near) is { } cross ? (cross, null) : (null, "Ahí no se cruzan dos líneas: haz clic más cerca del cruce.");
            if (pointReference is { } from)
            {
                if (doc.FindLine(from.LineId) is not { } line) return (null, "La línea de referencia ya no está: vuelve a elegirlo con el botón derecho.");
                // En una esquina, la línea por la que se mide es la que se señala después.
                if (pointMode == "point.from" && editor.HitLine(screenPx, Surface.View, 12) is { } other
                    && Polyline.Closest(doc.LinePolyline(other), from.At).Distance <= LineEdits.SameSpotMm) line = other;
                return (pointMode switch
                {
                    "point.perp" => PointPick.OnPerpendicular(doc, line, from.At, worldMm),
                    "point.tangent" => PointPick.OnTangent(doc, line, from.At, worldMm),
                    _ => PointPick.AtDistance(doc, line, from.At, pointValue, worldMm),
                }, null);
            }
            if (editor.HitLine(screenPx, Surface.View, 12) is not { } hit) return (null, "Haz clic sobre una línea.");
            return (pointMode switch
            {
                "point.mid" => PointPick.Midpoint(doc, hit),
                "point.divide" => PointPick.NearestDivision(doc, hit, worldMm, (int)pointValue),
                "point.step" => PointPick.NearestStep(doc, hit, worldMm, pointValue),
                _ => PointPick.Reference(doc, hit, worldMm, near),
            }, null);
        }
        catch (ArgumentException e)
        {
            return (null, e.Message);
        }
    }

    private (Vec2 Screen, Vec2 World)? FilterClick(Vec2 screenPx, Vec2 worldMm)
    {
        if (pointMode == CanvasMenu.Normal || !PointTools.Contains(currentTool))
            return TryPin(screenPx, worldMm) ? null : (screenPx, worldMm);
        var (at, why) = Pick(screenPx, worldMm);
        if (at is not { } place)
        {
            ShowMessage(why!);
            return null;
        }
        if (NeedsReference && pointReference is null)
        {
            pointReference = (editor.HitLine(screenPx, Surface.View, 12)!.Id, place);
            ShowResult(PointStep());
            return null;
        }
        ResetPointMode();
        // El sitio es exacto: que el imán no lo lleve a otro punto cercano.
        editor.ExactClick = true;
        return (Surface.View.WorldToScreen(place), place);
    }

    private (Vec2 Screen, Vec2 World) FilterMove(Vec2 screenPx, Vec2 worldMm)
    {
        (mouseScreen, mouseWorld) = (screenPx, worldMm);
        if (pointMode == CanvasMenu.Normal || !PointTools.Contains(currentTool) || (NeedsReference && pointReference is null)) return (screenPx, worldMm);
        return Pick(screenPx, worldMm).At is { } at ? (Surface.View.WorldToScreen(at), at) : (screenPx, worldMm);
    }

    // ── Dibujo por encima ───────────────────────────────────────────────

    private void DrawOverlay(DrawingContext dc)
    {
        var view = Surface.View;
        if (pointMode != CanvasMenu.Normal && PointTools.Contains(currentTool))
        {
            if (pointReference is { } from) Tools.Preview.Marker(dc, view, from.At);
            if (Pick(mouseScreen, mouseWorld).At is { } at) Tools.Preview.Marker(dc, view, at);
        }
        var tool = tools[currentTool];
        if (tool is ILineMeasureTool { PopupLine: null, FromStartOverride: bool fromStart } line && line.LineAt(mouseScreen) is { } under)
            Tools.Preview.DirectionArrow(dc, view, editor.Document.LinePolyline(under), fromStart, null);
        if (Chrome.DataBox.Focused is { } field && tool.Inputs?.IndexOf(field) >= 0)
        {
            if (field is GebeCAD.Core.Input.DataField.Ini or GebeCAD.Core.Input.DataField.Fin)
            {
                if (tool is not ILineMeasureTool && editor.HitLine(mouseScreen, view) is { } hover)
                    Tools.Preview.DirectionArrow(dc, view, editor.Document.LinePolyline(hover), field == GebeCAD.Core.Input.DataField.Ini, null);
            }
            else if (tool.Anchor is { } anchor) Tools.Preview.FieldArrow(dc, view, anchor, field);
        }
    }
}
