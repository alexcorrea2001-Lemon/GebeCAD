using System.Windows.Input;
using ICommand = GebeCAD.Core.Commands.ICommand;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>0.16 Confección: pliegue, fruncido y holgura con clics simulados. Trabaja en un documento nuevo.</summary>
    private void RunSewingSmokeTest(Func<string, string?> shot)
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

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        Must(Construct.Rectangle(new Vec2(0, 0), 300, 400));
        var create = new CreatePieceCommand(editor.Document.Lines.Select(l => l.Id).ToArray(), "Falda");
        Must(create);
        var id = create.CreatedId;
        PieceEntity P() => editor.Document.FindPiece(id)!;
        double Area() => Math.Abs(Polygon.SignedArea(editor.Document.PieceSewLine(P())));
        Must(Construct.Line((null, new Vec2(-20, 200)), (null, new Vec2(420, 200))));
        Surface.FitToDocument();
        UpdateLayout();

        // Pliegue plano de 1 cm de borde a borde: añade 2 cm de tela.
        var before = Area();
        Execute("pleat");
        tools["pleat"].Inputs!.Values[0] = "1";
        Click(S(100, 0));
        Click(S(100, 400));
        if (P().Pleats.Count != 1 || Math.Abs(Area() - before - 20 * 400) > 1e-3) Fail($"Pliegue: no se abrió 2 cm. {MessageText.Text}");
        tools["pleat"].Inputs!.Values[0] = "";
        if (shot("pliegue.png") is { } pleatShot) SaveScreenshot(pleatShot);

        // Fruncido: un tramo de 9 cm del borde de arriba (en la parte que no se movió) hasta 15 cm, para fruncir a 10.
        Execute("gather");
        tools["gather"].Inputs!.Values[0] = "15";
        tools["gather"].Inputs!.Values[1] = "10";
        Click(S(110, 400));
        Click(S(200, 400));
        if (P().Gathers.Count != 1 || Math.Abs(editor.Document.GatherLength(P(), P().Gathers[0]) - 150) > 1e-3) Fail($"Fruncido: el tramo no llegó a 15 cm. {MessageText.Text}");
        tools["gather"].Inputs!.Values[0] = "";
        tools["gather"].Inputs!.Values[1] = "";
        if (shot("fruncido.png") is { } gatherShot) SaveScreenshot(gatherShot);

        // Holgura: 4 cm en total en la única pieza → 2 cm en su costado derecho, a la altura de la línea de y = 200.
        Execute("ease");
        tools["ease"].Inputs!.Values[0] = "4";
        // El pliegue y el fruncido han movido partes de la pieza: el costado derecho está donde quede ahora. La
        // referencia se elige cerca de él, lejos de las líneas del pliegue (que pueden quedar a un lado o al otro).
        var side = editor.Document.PieceSewLine(P()).Max(p => p.X);
        Click(S(side - 30, 200));
        Click(S(side, 300));
        tools["ease"].Submit();
        if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(side + 20, 200), 1e-3))) Fail($"Holgura: el costado no salió 2 cm a la altura de la referencia. {MessageText.Text} · lado {side} · zoom {Surface.View.PixelsPerMm:0.###} · "
            + string.Join(" | ", editor.Document.Lines.Select(l => string.Join(";", editor.Document.LinePolyline(l).Select(p => $"{p.X:0},{p.Y:0}")))));
        tools["ease"].Inputs!.Values[0] = "";
        if (shot("holgura.png") is { } easeShot) SaveScreenshot(easeShot);
        Execute("select");
        editor.Reset(saved);
    }
}
