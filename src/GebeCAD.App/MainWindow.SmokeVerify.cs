using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.23 Verificar: Perímetro, Casar puntos, Caminar, Terminado, Limpiar y copiar y pegar piezas (sin el
    /// portapapeles de Windows). Trabaja en un documento nuevo.
    /// </summary>
    private void RunVerifySmokeTest(Func<string, string?> shot)
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(Vec2 at)
        {
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        var ids = new List<int>();
        foreach (var (x, h, name) in new[] { (0.0, 400.0, "Delantero"), (400.0, 390.0, "Espalda") })
        {
            var rect = Construct.Rectangle(new Vec2(x, 0), 250, h);
            if (editor.TryExecute(rect) is { } e1) Fail(e1);
            var c = new CreatePieceCommand(rect.CreatedLineIds, name);
            if (editor.TryExecute(c) is { } e2) Fail(e2);
            ids.Add(c.CreatedId);
        }
        Surface.FitToDocument();
        UpdateLayout();

        Execute("perimeter");
        Click(S(125, 200));
        if (!MessageText.Text.Contains("perímetro de costura", StringComparison.Ordinal)) Fail($"Perímetro: no lo dijo. {MessageText.Text}");

        // Costado del delantero (40 cm) contra costado de la espalda (39 cm): 1 cm de diferencia.
        Execute("compareSeams");
        Click(S(250, 0));
        Click(S(250, 400));
        Click(S(400, 0));
        Click(S(400, 390));
        if (!MessageText.Text.Contains("diferencia 1,00", StringComparison.Ordinal)) Fail($"Casar puntos: no dio 1 cm de diferencia. {MessageText.Text}");

        Execute("walk");
        Click(S(250, 0));
        Click(S(400, 0));
        Surface.SimulateMove(S(250, 200));
        if (shot("caminar.png") is { } w1) SaveScreenshot(w1);
        // Saltarse 5 cm del costado quieto (0.54).
        tools["walk"].Inputs!.Values[3] = "4";
        Click(S(250, 100));
        Click(S(250, 150));
        Surface.SimulateMove(S(250, 200));
        if (shot("caminar-saltar.png") is { } w2) SaveScreenshot(w2);
        if (tools["walk"].Live(GebeCAD.Core.Input.DataField.Dist) is not double walked || Math.Abs(walked - 150) > 1) Fail($"Caminar: el trozo saltado se cuenta. {MessageText.Text}");
        tools["walk"].Inputs!.Values[3] = "0";
        tools["walk"].Cancel();

        // Copiar y pegar: la copia sale al lado; Terminado la ve repetida.
        Execute("select");
        editor.SelectPiece(ids[0]);
        var text = CopyPiecesText() ?? throw new InvalidOperationException("Copiar: no salió nada.");
        PastePiecesText(text);
        if (editor.Document.Pieces.Count != 3) Fail("Pegar: no salió la copia.");
        var issues = ReviewPieces(showDialog: false);
        if (!issues.Values.Any(v => v.Any(i => i.Contains("repetida", StringComparison.Ordinal)))) Fail("Terminado: no vio la pieza repetida.");

        if (editor.TryExecute(new AddPointCommand(new Vec2(-300, -300))) is { } e3) Fail(e3);
        var points = editor.Document.Points.Count;
        CleanUp();
        if (editor.Document.Points.Count != points - 1) Fail("Limpiar: no quitó el punto suelto.");
        editor.Reset(saved);
    }
}
