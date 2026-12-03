using System.Windows.Input;
using ICommand = GebeCAD.Core.Commands.ICommand;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.15 Acabado de pieza: taladro, anotación, piquete en la mitad del ángulo, hilo al bies y margen en un
    /// tramo, usados con clics simulados como lo haría el usuario. Trabaja en un documento nuevo.
    /// </summary>
    private void RunFinishSmokeTest(Func<string, string?> shot)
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
        var rect = Construct.Rectangle(new Vec2(0, 0), 300, 400);
        Must(rect);
        var create = new CreatePieceCommand(editor.Document.Lines.Select(l => l.Id).ToArray(), "Delantero");
        Must(create);
        var id = create.CreatedId;
        PieceEntity P() => editor.Document.FindPiece(id)!;
        Surface.FitToDocument();
        UpdateLayout();

        // Taladro: clic dentro pone uno; clic en él y clic en otro sitio lo mueve; Mayús+clic lo quita (aquí: el comando).
        Execute("drill");
        Click(S(100, 300));
        if (P().Drills.Count != 1 || !P().Drills[0].Position.NearlyEquals(new Vec2(100, 300), 1)) Fail($"Taladro: no se puso donde se hizo clic. {MessageText.Text}");
        if (Math.Abs(P().Drills[0].DiameterMm - 3) > 1e-9) Fail("Taladro: el diámetro de serie no es 0,3 cm.");
        Click(S(100, 300));
        Surface.SimulateMove(S(120, 280));
        Click(S(120, 280));
        if (!P().Drills[0].Position.NearlyEquals(new Vec2(120, 280), 1)) Fail("Taladro: clic en él y clic en otro sitio no lo movió.");
        Click(S(500, 300));
        if (P().Drills.Count != 1) Fail("Taladro: un clic fuera de la pieza no debe poner nada.");

        // Anotación con comodines.
        Execute("annotation");
        Click(S(150, 200));
        if (P().Annotations.Count != 1) Fail($"Anotación: no se puso. {MessageText.Text}");
        var text = editor.Document.AnnotationText(P(), P().Annotations[0]);
        if (!text.StartsWith("Delantero · ", StringComparison.Ordinal)) Fail($"Anotación: los comodines no se rellenan: «{text}».");
        tools["annotation"].Inputs!.Values[0] = "Cortar 2 · tela principal";
        tools["annotation"].Inputs!.Values[1] = "0,8";
        Click(S(150, 120));
        if (P().Annotations.Count != 2) Fail($"Anotación: la segunda no se puso. {MessageText.Text}");
        tools["annotation"].Inputs!.Values[0] = AnnotationTool.DefaultText;
        tools["annotation"].Inputs!.Values[1] = "1";

        // Piquete en la mitad del ángulo, haciendo clic cerca de la esquina de abajo a la izquierda.
        Execute("notch");
        tools["notch"].Inputs!.Options[0] = true;
        Click(S(3, 0));
        tools["notch"].Inputs!.Options[0] = false;
        if (P().Notches.Count != 1 || !P().Notches[0].Bisector) Fail($"Piquete en la mitad del ángulo: no se puso. {MessageText.Text}");
        var (outer, _) = editor.Document.NotchGeometry(P(), P().Notches[0]);
        if (!outer.NearlyEquals(new Vec2(-10, -10), 0.01)) Fail($"Piquete en la mitad del ángulo: no sale de la esquina del corte ({outer}).");

        // Margen en un tramo: el bajo, de x = 100 a x = 200, con 4 cm.
        Execute("seamSpan");
        tools["seamSpan"].Inputs!.Values[0] = "4";
        var edges = P().Edges.Count;
        Click(S(100, 0));
        Click(S(200, 0));
        if (P().Edges.Count != edges + 2 || !P().SeamMm.Any(s => Math.Abs(s - 40) < 1e-9)) Fail($"Margen en un tramo: no cambió el tramo. {MessageText.Text}");
        if (!editor.Document.PieceCutLine(P()).Any(v => Math.Abs(v.Y + 40) < 1e-6)) Fail("Margen en un tramo: la línea de corte no baja a 4 cm en ese tramo.");
        tools["seamSpan"].Inputs!.Values[0] = "2";

        // Hilo al bies.
        Execute("biasGrain");
        Click(S(200, 300));
        var g = P().GrainEnd - P().GrainStart;
        if (Math.Abs(Math.Atan2(g.Y, g.X) * 180 / Math.PI - 45) > 1e-6) Fail($"Hilo al bies: el hilo no quedó a 45°. {MessageText.Text}");

        // Todo viaja con la pieza.
        Must(PieceMoves.Move(editor.Document, id, new Vec2(50, 0)));
        if (!P().Drills[0].Position.NearlyEquals(new Vec2(170, 280), 1)) Fail("Mover la pieza no llevó el taladro.");
        Surface.FitToDocument();
        UpdateLayout();
        if (shot("acabado.png") is { } path) SaveScreenshot(path);

        editor.Reset(saved);
        Surface.FitToDocument();
        Execute("select");
    }
}
