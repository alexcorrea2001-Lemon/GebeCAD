using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Línea: clic en el inicio y clic en el final (o arrastrar), en cualquier sitio, con imán a los puntos. Si un extremo
/// cae sobre otra línea, esa línea se parte ahí y comparten el punto. Mayús: ángulos de 45°.
/// Cada punto se puede dar con medidas (0.28): Dist y Ang, X e Y desde el anterior, o Ini o Fin sobre una línea.
/// Con «Seguir dibujando tramos», cada clic añade un tramo recto o curvo hasta terminar.
/// </summary>
internal sealed class LineTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private const int Length = 0, Angle = 1, OffsetX = 2, OffsetY = 3, FromIni = 4, FromFin = 5;

    private readonly LineChain chain = new();
    private (int? ExistingId, Vec2 Position, int? OnLineId) cursor;

    public ToolInputs Inputs { get; } = new("Línea",
        ("Longitud (cm, vacío = con el ratón)", ""),
        ("Ángulo desde la horizontal (°, vacío = con el ratón)", ""),
        ("X (cm, vacío = con el ratón)", ""),
        ("Y (cm, vacío = con el ratón)", ""),
        ("Ini (cm, vacío = con el ratón)", ""),
        ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "largo"), (DataField.Ang, ""), (DataField.X, "desde el punto anterior"), (DataField.Y, ""), (DataField.Ini, "para empezar o acabar en otra línea"), (DataField.Fin, "")],
        OptionTexts = ["Seguir dibujando tramos (Intro o doble clic para terminar)"],
        ButtonText = "Aplicar",
    };

    /// <summary>Línea que se está dibujando (para el menú del botón derecho).</summary>
    public LineChain Chain => chain;

    private bool Continuous => Inputs.Option;

    public bool UsesFinish => Continuous;

    public bool DragAsTwoClicks => chain.Count == 0 && !Continuous;

    public Vec2? Anchor => chain.Last?.Position;

    public string Hint => chain.Count == 0
        ? "Línea: haz clic en el inicio (sobre un punto, sobre una línea o en cualquier sitio)"
        : Continuous
            ? $"Línea: haz clic en el siguiente punto (tramo {(chain.Curve ? "curvo" : "recto")}{LockText}) · Intro o doble clic termina · clic derecho: más opciones · Esc cancela"
            : $"Línea: haz clic en el final{LockText} (Mayús: ángulos de 45° · Esc cancela)";

    private string LockText => chain.Lock switch
    {
        SegmentLock.Horizontal => ", en horizontal",
        SegmentLock.Vertical => ", en vertical",
        SegmentLock.Perpendicular => ", perpendicular al último",
        SegmentLock.Follow => ", siguiendo el último",
        _ => "",
    };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        DropIfGone();
        var node = editor.SnapOnLine(screenPx, worldMm, view());
        if (!Inputs.IsEmpty(FromIni) || !Inputs.IsEmpty(FromFin))
        {
            if (OnLine(screenPx) is not { } placed) return;
            node = placed;
        }
        else if (chain.Last is { } last)
        {
            if (Target(last.Position, node, report) is not { } target) return;
            node = target;
        }
        Add(node);
    }

    /// <summary>Sitio de la línea bajo el ratón a la distancia escrita en Ini o en Fin.</summary>
    private (int?, Vec2, int?)? OnLine(Vec2 screenPx)
    {
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Con Ini o Fin escritos, haz clic sobre la línea en la que se miden.");
            return null;
        }
        var fromStart = !Inputs.IsEmpty(FromIni);
        if (!Inputs.TryGetMm(fromStart ? FromIni : FromFin, report, out var mm)) return null;
        try
        {
            return (null, Construct.PointOnLine(editor.Document, line, fromStart, mm).NewPoints[0], line.Id);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
            return null;
        }
    }

    private void Add((int? ExistingId, Vec2 Position, int? OnLineId) node)
    {
        if (!chain.Add(node))
        {
            report("Los dos extremos de la línea no pueden estar en el mismo sitio.");
            return;
        }
        // Ini y Fin valen para un solo punto; dibujando por tramos, todas las medidas.
        Inputs.Values[FromIni] = Inputs.Values[FromFin] = "";
        if (Continuous)
        {
            Inputs.ClearTyped();
            return;
        }
        if (chain.Count < 2) Inputs.Values[OffsetX] = Inputs.Values[OffsetY] = "";
        else if (!Create(false)) chain.RemoveLast();
    }

    /// <summary>Crea lo dibujado; con <paramref name="close"/>, vuelve al primer punto.</summary>
    public bool Create(bool close)
    {
        try
        {
            var command = chain.Build(close);
            if (editor.TryExecute(command) is { } error)
            {
                report(error);
                return false;
            }
            var created = command is SequenceCommand sequence ? (AddGeometryCommand)sequence.Steps[^1] : (AddGeometryCommand)command;
            chain.Clear();
            editor.SelectLine(created.CreatedLineIds[^1]);
            return true;
        }
        catch (ArgumentException e)
        {
            report(e.Message);
            return false;
        }
    }

    /// <summary>«Aplicar»: el punto siguiente con lo escrito, sin clic (el primero, en la posición X, Y del lienzo).</summary>
    public void Submit()
    {
        DropIfGone();
        if (!Inputs.IsEmpty(FromIni) || !Inputs.IsEmpty(FromFin))
        {
            report("Con Ini o Fin escritos, haz clic sobre la línea en la que se miden.");
            return;
        }
        if (chain.Last is not { } last)
        {
            if (Inputs.IsEmpty(OffsetX) || Inputs.IsEmpty(OffsetY))
            {
                report("Haz clic donde empieza la línea, o escribe X e Y (posición en el lienzo) y pulsa Aplicar.");
                return;
            }
            if (Inputs.TryGetMm(OffsetX, report, out var x) && Inputs.TryGetMm(OffsetY, report, out var y)) Add((null, new Vec2(x, y), null));
            return;
        }
        var offset = !Inputs.IsEmpty(OffsetX) || !Inputs.IsEmpty(OffsetY);
        if (!offset && Inputs.IsEmpty(Length))
        {
            report("Escribe Dist y Ang, o X e Y, o haz clic en el final.");
            return;
        }
        // Sin ratón, la X o la Y que falta es 0; si solo hay largo, la dirección es la del ratón.
        if (Target(last.Position, offset ? (null, last.Position, null) : (null, cursor.Position, null), report) is { } target) Add(target);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = editor.SnapOnLine(screenPx, worldMm, view());

    public void Finish()
    {
        if (Continuous && chain.Count >= 2) Create(false);
        else chain.Clear();
    }

    public void Cancel() => chain.Clear();

    public double? Live(DataField field)
    {
        if (field is DataField.Ini or DataField.Fin)
        {
            if (cursor.OnLineId is not int id || editor.Document.FindLine(id) is not { } line) return null;
            var poly = editor.Document.LinePolyline(line);
            var along = Polyline.Closest(poly, cursor.Position).Along;
            return field == DataField.Ini ? along : Polyline.Length(poly) - along;
        }
        if (chain.Last is not { } last)
            return field switch { DataField.X => cursor.Position.X, DataField.Y => cursor.Position.Y, _ => null };
        if (End(last.Position) is not { } end) return null;
        var d = end - last.Position;
        return field switch
        {
            DataField.X => d.X,
            DataField.Y => d.Y,
            DataField.Dist => d.Length,
            _ => Math.Atan2(d.Y, d.X) * 180 / Math.PI,
        };
    }

    private Vec2? End(Vec2 from) => Target(from, cursor, _ => { }) is { } t ? chain.Constrain(t.Position) : null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (chain.Last is not { } last) return;
        var end = End(last.Position);
        foreach (var shape in chain.Shapes(end)) Preview.Polyline(dc, v, shape, Preview.Pen);
        foreach (var node in chain.Nodes) Preview.Marker(dc, v, node.Position);
        if (end is not { } e) return;
        var d = e - last.Position;
        Preview.LabelAt(dc, v, e, $"{Units.Format(d.Length)} {Units.Symbol} · {Math.Atan2(d.Y, d.X) * 180 / Math.PI:0.#}°");
    }

    /// <summary>Si el punto o la línea donde empezaba ya no existe (deshacer), se empieza de nuevo.</summary>
    private void DropIfGone()
    {
        if (chain.Nodes.Any(n => (n.ExistingId is int id && editor.Document.FindPoint(id) is null)
            || (n.OnLineId is int line && editor.Document.FindLine(line) is null))) chain.Clear();
    }

    /// <summary>
    /// Siguiente punto. Con X o Y escritas, ese desplazamiento desde el anterior (la que falta, con el ratón). Con
    /// ángulo, en esa dirección (el largo, el escrito o el del ratón medido en ella). Si no, con Mayús a 45°, y con el
    /// largo escrito si lo hay. Null si algo no es válido.
    /// </summary>
    private (int? ExistingId, Vec2 Position, int? OnLineId)? Target(Vec2 from, (int? ExistingId, Vec2 Position, int? OnLineId) mouse, Action<string> onError)
    {
        var to = mouse.Position;
        if (!Inputs.TryGetOptionalMm(OffsetX, onError, out var dx) || !Inputs.TryGetOptionalMm(OffsetY, onError, out var dy)
            || !Inputs.TryGetOptionalMm(Length, onError, out var fixedLength)) return null;
        if (dx is not null || dy is not null)
            return (null, new Vec2(dx is double x ? from.X + x : to.X, dy is double y ? from.Y + y : to.Y), null);
        if (!Inputs.IsEmpty(Angle))
        {
            if (!Inputs.TryGetNumber(Angle, onError, out var degrees)) return null;
            var dir = Construct.EndAtAngle(Vec2.Zero, degrees, 1);
            var len = fixedLength ?? Math.Abs((to - from).Dot(dir));
            if (len < 1e-6) len = (to - from).Length;
            return (null, Construct.EndAtAngle(from, degrees, len), null);
        }
        var constrained = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (!constrained && fixedLength is null) return mouse;
        to = chain.Constrain(constrained ? Editor.ConstrainAngle(from, to) : to);
        if (fixedLength is double wanted && (to - from).Length > 1e-9) to = from + (to - from).Normalized() * wanted;
        return (null, to, null);
    }
}
