using System.Windows.Input;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.28: caja de datos común, menú del botón derecho y línea por tramos.</summary>
public partial class MainWindow
{
    private void RunDataBoxSmokeTest(Func<string, string?> shot)
    {
        void Fail(string message) => throw new InvalidOperationException(message);
        void Render()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(double x, double y, MouseButton b = MouseButton.Left)
        {
            Surface.Simulate(b, true, S(x, y));
            Surface.Simulate(b, false, S(x, y));
        }
        bool HasPoint(double x, double y) => editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(x, y), 1e-6));

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        if (editor.TryExecute(Construct.Rectangle(new Vec2(0, 0), 400, 300)) is { } error) Fail(error);
        Surface.FitToDocument();
        SetValueMode(false);

        // Todas las herramientas con valores enseñan la misma caja.
        foreach (var (key, tool) in tools)
        {
            Execute(key);
            Render();
            if (GuideHost.ActualHeight > 90) Fail($"{key}: la guía mide {GuideHost.ActualHeight:0} px de alto y tapa el lienzo.");
            if (tool.Inputs is not { } inputs) continue;
            if (dataBox is null) Fail($"{key}: sin caja de datos.");
            for (var i = 0; i < inputs.Map.Length; i++)
                if (inputs.FieldOf(i) is { } f && inputs.IndexOf(f) != i) Fail($"{key}: dos valores en el campo {f}.");
        }

        // Modo Valor: el clic elige la línea y espera la medida; Fin 5 cm deja el punto a 5 cm del final.
        Execute("pointOnLine");
        SetValueMode(true);
        var count = editor.Document.Points.Count;
        Click(100, 0);
        if (editor.Document.Points.Count != count || pinned is null) Fail("Modo Valor: el clic en la línea puso el punto sin esperar la medida.");
        dataBox!.SetFromStart(false);
        dataBox.SetValue(0, "5");
        var line = tools["pointOnLine"];
        if (line.Live(DataField.Ini) is not double ini || Math.Abs(ini - 350) > 1e-6) Fail($"Con Fin 5, Ini debería marcar 35 y marca {line.Live(DataField.Ini)}.");
        Render();
        if (shot("caja-valor.png") is { } boxShot) SaveScreenshot(boxShot);
        if (!CommitValues(true)) Fail($"Aplicar no puso el punto: {MessageText.Text}");
        if (!HasPoint(350, 0) && !HasPoint(50, 0)) Fail("Fin 5 cm: el punto no está a 5 cm del final.");
        CancelValues();
        SetValueMode(false);
        if (tools["pointOnLine"].Inputs!.HasTyped) Fail("Al pasar a Cursor quedaron medidas escritas.");

        // Rectángulo (0.53): la esquina del primer clic no se mueve al escribir el ancho y el alto.
        Execute("rectangle");
        Click(600, 0);
        Surface.SimulateMove(S(650, 90));
        dataBox!.SetValue(0, "3");
        if (!ToolInputs.ValueMode) Fail("Escribir una medida no pasó a Valor.");
        dataBox.SetValue(1, "4");
        CommitValues(true);
        if (!HasPoint(600, 0) || !HasPoint(630, 40)) Fail($"Rectángulo de 3 × 4 desde (60, 0): faltan esquinas. {MessageText.Text}");
        if (tools["rectangle"].Inputs!.HasTyped) Fail("Rectángulo: al crearlo no se vaciaron sus medidas.");
        // Y con las dos medidas escritas antes, un clic basta.
        dataBox.SetValue(0, "2");
        dataBox.SetValue(1, "1");
        Click(600, 200);
        if (!HasPoint(620, 210)) Fail($"Rectángulo con las medidas ya escritas: no salió con un clic. {MessageText.Text}");
        SetValueMode(false);

        // Botón derecho: punto medio de una línea.
        Execute("point");
        Click(200, 150, MouseButton.Right);
        if (!menuItems.Any(i => i.Id == "point.mid")) Fail("El menú no ofrece situar el punto.");
        if (shot("menu-derecho.png") is { } menuShot)
        {
            var menu = BuildCanvasMenu();
            menu.IsOpen = true;
            Render();
            SaveElementImage(menu, menuShot);
            menu.IsOpen = false;
        }
        RunCanvasMenu("point.mid");
        Click(400, 80);
        if (!HasPoint(400, 150)) Fail("Punto medio: no está en la mitad de la línea.");
        if (pointMode != GebeCAD.Core.Ui.CanvasMenu.Normal) Fail("Situar punto: no volvió a Normal.");

        // A una distancia de un punto: 3 cm desde la esquina, por la línea.
        StartPointMode("point.from", 30);
        Click(400, 300);
        Click(200, 300);
        if (!HasPoint(370, 300)) Fail($"A 3 cm de la esquina: el punto no está. {MessageText.Text}");

        // Línea por tramos: horizontal obligado, un tramo curvo y cerrar.
        Execute("line");
        var lines = editor.Document.Lines.Count;
        var lineTool = (LineTool)tools["line"];
        RunCanvasMenu("line.curve");
        RunCanvasMenu("line.straight");
        Click(100, 80);
        RunCanvasMenu("line.horizontal");
        Click(200, 95);
        if (!lineTool.Chain.Last!.Value.Position.NearlyEquals(new Vec2(200, 80), 1e-6)) Fail("Tramo horizontal: no salió horizontal.");
        RunCanvasMenu("line.curve");
        Click(240, 130);
        Click(220, 200);
        Surface.SimulateMove(S(150, 210));
        OnDataChanged();
        Render();
        if (GuideHost.ActualHeight > 90) Fail($"Línea por tramos: la guía mide {GuideHost.ActualHeight:0} px y tapa el lienzo.");
        if (shot("linea-tramos.png") is { } chainShot) SaveScreenshot(chainShot);
        RunCanvasMenu("line.straight");
        RunCanvasMenu("line.close");
        if (editor.Document.Lines.Count != lines + 3) Fail($"Línea por tramos: {editor.Document.Lines.Count - lines} líneas nuevas (se esperaban 3). {MessageText.Text}");

        // Y con medidas: Dist y Ang desde el último punto, con Aplicar.
        Click(60, 200);
        dataBox!.SetValue(0, "4");
        dataBox.SetValue(1, "0");
        CommitValues(true);
        dataBox.SetValue(2, "0");
        dataBox.SetValue(3, "5");
        CommitValues(true);
        RunCanvasMenu("ok");
        if (!HasPoint(100, 200) || !HasPoint(100, 250)) Fail($"Línea con medidas: faltan puntos. {MessageText.Text}");
        lineTool.Inputs.Options[0] = false;
        SetValueMode(false);

        // Mover pieza: en modo Cursor la caja enseña lo que se mueve.
        var piece = new CreatePieceCommand(editor.Document.Lines.Take(4).Select(l => l.Id).ToArray(), "Pieza");
        if (editor.TryExecute(piece) is { } noPiece) Fail(noPiece);
        Execute("movePiece");
        Click(300, 200);
        Surface.SimulateMove(S(330, 240));
        if (tools["movePiece"].Live(DataField.X) is not double moved || Math.Abs(moved - 30) > 0.5) Fail("Mover pieza: la caja no enseña lo que se mueve.");
        if (tools["movePiece"].Live(DataField.Dist) is not null || tools["movePiece"].Live(DataField.Ang) is not null) Fail("Mover pieza: la caja rellena datos que no usa.");
        tools["movePiece"].Cancel();

        // Seleccionar todo desde el botón derecho.
        Execute("select");
        Click(300, 200, MouseButton.Right);
        RunCanvasMenu("selectAll");
        if (!editor.HasMultiSelection) Fail("Seleccionar todo no eligió nada.");
        editor.ClearSelection();
        editor.Reset(saved);
    }
}
