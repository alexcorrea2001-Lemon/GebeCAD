using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.20 Área de trabajo: Crear pinza desde sus marcas, Arco, Casar bordes y unir, girar hasta el ángulo del hilo,
    /// Enviar al menú y sacar, F2 y la ✕ de la guía. Trabaja en un documento nuevo.
    /// </summary>
    private void RunWorkAreaSmokeTest(Func<string, string?> shot)
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        void Must(ICommand c)
        {
            if (editor.TryExecute(c) is { } error) Fail(error);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(Vec2 at)
        {
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        int Rect(double x, double y, double w, double h)
        {
            var rect = Construct.Rectangle(new Vec2(x, y), w, h);
            Must(rect);
            var c = new CreatePieceCommand(rect.CreatedLineIds);
            Must(c);
            return c.CreatedId;
        }
        int EdgeAt(int pieceId, Vec2 near) => editor.Document.FindPiece(pieceId)!.Edges.Select(e => editor.Document.FindLine(e.LineId)!)
            .MinBy(l => Polyline.Closest(editor.Document.LinePolyline(l), near).Distance)!.Id;

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        var front = Rect(0, 0, 300, 400);
        var other = Rect(500, 0, 200, 400);
        Surface.FitToDocument();
        UpdateLayout();
        var doc = editor.Document;

        // Crear pinza: piquetes en el borde de arriba (x = 120 y 180) y taladro en (140, 300); igualar al lado largo.
        var top = EdgeAt(front, new Vec2(150, 400));
        var topStart = doc.FindPoint(doc.FindLine(top)!.StartPointId)!.Position;
        Must(new AddNotchCommand(front, top, Math.Abs(120 - topStart.X)));
        Must(new AddNotchCommand(front, top, Math.Abs(180 - topStart.X)));
        Must(new AddDrillCommand(front, new Vec2(140, 300), 3));
        Execute("dartFromMarks");
        tools["dartFromMarks"].Inputs!.Options[0] = true;
        Click(S(140, 300));
        var piece = editor.Document.FindPiece(front)!;
        if (piece.Darts.Count != 1) Fail($"Crear pinza: no se creó. {MessageText.Text}");
        var dart = DartGeometry.Shape(editor.Document, piece, piece.Darts[0]);
        if (Math.Abs(dart.Apex.DistanceTo(dart.MouthA) - dart.Apex.DistanceTo(dart.MouthB)) > 1e-6) Fail("Crear pinza: las patas no quedaron iguales.");
        if (shot("crear-pinza.png") is { } d1) SaveScreenshot(d1);
        tools["dartFromMarks"].Inputs!.Options[0] = false;

        // Arco por tres puntos y circunferencia por centro y radio escrito.
        Execute("arc");
        var lines = editor.Document.Lines.Count;
        Click(S(-200, 0));
        Click(S(-150, 100));
        Click(S(-100, 0));
        if (editor.Document.Lines.Count != lines + 1) Fail($"Arco: no se creó. {MessageText.Text}");
        tools["arc"].Inputs!.SelectOption(2);
        tools["arc"].Inputs!.Values[0] = "5";
        Click(S(-150, 300));
        if (editor.Document.Lines.Count != lines + 3) Fail($"Circunferencia: no se creó. {MessageText.Text}");
        tools["arc"].Inputs!.Values[0] = "";
        // 0.27: por inicio, centro y fin (el segundo clic es el centro); gira hacia donde va el ratón (aquí,
        // en sentido horario: de 90° a 0°).
        tools["arc"].Inputs!.SelectOption(1);
        if (tools["arc"].Inputs!.Options.Count(o => o) != 1) Fail("Arco: las opciones no son excluyentes.");
        var before = editor.Document.Lines.Select(l => l.Id).ToHashSet();
        Click(S(300, 50));
        Click(S(300, 0));
        foreach (var deg in new[] { 80, 60, 40, 20, 0 })
            Surface.SimulateMove(S(300 + 50 * Math.Cos(deg * Math.PI / 180), 50 * Math.Sin(deg * Math.PI / 180)));
        Click(S(350, 0));
        var arc = editor.Document.Lines.Where(l => !before.Contains(l.Id)).SelectMany(l => editor.Document.LinePolyline(l)).ToArray();
        if (arc.Length == 0) Fail($"Arco por inicio, centro y fin: no se creó. {MessageText.Text}");
        if (!arc[0].NearlyEquals(new Vec2(300, 50), 1) || arc.Any(q => Math.Abs(q.DistanceTo(new Vec2(300, 0)) - 50) > 1)) Fail("Arco por inicio, centro y fin: el segundo clic no fue el centro.");
        if (arc.Any(q => q.X < 300 - 1 || q.Y < -1)) Fail("Arco por inicio, centro y fin: no giró en sentido horario hacia el ratón (dio la vuelta larga).");
        tools["arc"].Inputs!.SelectOption(0);

        // F2: del lienzo al primer campo de la herramienta (si la ventana tiene el teclado).
        if (IsActive)
        {
            ToggleValuesFocus();
            if (Keyboard.FocusedElement is not System.Windows.Controls.TextBox) Fail("F2 no llevó al campo de valores.");
            ToggleValuesFocus();
        }

        // Guía: la ✕ la cierra; al elegir otra herramienta vuelve.
        guide.CloseGuide();
        Execute("line");
        if (guide.IsClosed || guide.Visibility != System.Windows.Visibility.Visible) Fail("La guía no volvió al elegir otra herramienta.");

        // Casar bordes: el lado izquierdo de la otra pieza sobre el derecho del delantero, y unirlas.
        Execute("matchEdges");
        tools["matchEdges"].Inputs!.Options[0] = true;
        Click(S(500, 200));
        Click(S(300, 200));
        if (editor.Document.Pieces.Count != 1) Fail($"Casar bordes: no quedaron unidas. {MessageText.Text}");
        tools["matchEdges"].Inputs!.Options[0] = false;
        var joined = editor.Document.Pieces[0].Id;

        // Girar hasta que el hilo quede a 0° de la horizontal.
        Execute("rotatePiece");
        Click(S(150, 200));
        tools["rotatePiece"].Inputs!.Options[0] = true;
        tools["rotatePiece"].Inputs!.Values[0] = "0";
        tools["rotatePiece"].Submit();
        var grain = Tools.RotatePieceTool.GrainAngle(editor.Document.FindPiece(joined)!);
        if (Math.Abs(Tools.RotatePieceTool.Normalize(grain)) > 1e-6) Fail($"Girar al hilo: el hilo quedó a {grain:0.##}°. {MessageText.Text}");
        tools["rotatePiece"].Inputs!.Options[0] = false;
        tools["rotatePiece"].Inputs!.Values[0] = "";

        // Enviar al menú y sacar.
        Execute("select");
        editor.SelectPiece(joined);
        Execute("storePiece");
        if (!editor.Document.IsStored(joined)) Fail("Enviar al menú: la pieza no se guardó aparte.");
        UpdateLayout();
        if (StoredBox.Visibility != System.Windows.Visibility.Visible) Fail("Enviar al menú: no sale «Piezas aparte».");
        if (shot("piezas-aparte.png") is { } s1) SaveScreenshot(s1);
        TakeOutPiece(joined);
        if (editor.Document.IsStored(joined)) Fail("Sacar: la pieza sigue aparte.");

        editor.Reset(saved);
    }
}
