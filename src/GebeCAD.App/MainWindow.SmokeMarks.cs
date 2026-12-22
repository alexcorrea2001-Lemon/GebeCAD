using System.Windows.Input;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.29: piquetes con su número, en cruce, reparto, taladros en fila, X y mover punto.</summary>
public partial class MainWindow
{
    private void RunMarksSmokeTest(Func<string, string?> shot)
    {
        void Fail(string message) => throw new InvalidOperationException($"{message} {MessageText.Text}");
        void Render()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(double x, double y)
        {
            Surface.Simulate(MouseButton.Left, true, S(x, y));
            Surface.Simulate(MouseButton.Left, false, S(x, y));
        }
        PieceEntity P() => editor.Document.Pieces[0];

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        SetValueMode(false);
        if (editor.TryExecute(Construct.Rectangle(new Vec2(0, 0), 160, 100)) is { } error) Fail(error);
        if (editor.TryExecute(new CreatePieceCommand(editor.Document.Lines.Select(l => l.Id).ToArray(), "Pieza", 10)) is { } noPiece) Fail(noPiece);
        if (editor.TryExecute(Construct.Line((null, new Vec2(120, 30)), (null, new Vec2(120, 60)))) is { } noLine) Fail(noLine);
        Surface.FitToDocument();

        // Los siete números de la tabla, uno detrás de otro, en el bajo.
        Execute("notch");
        var notch = tools["notch"].Inputs!;
        for (var k = 0; k < 7; k++)
        {
            notch.Values[1] = $"{k}";
            Click(14 + k * 13, 0);
        }
        if (!P().Notches.Select(n => n.Type).SequenceEqual([1, 2, 3, 4, 5, 6, 7])) Fail($"Piquete: se pusieron {string.Join(",", P().Notches.Select(n => n.Type))}.");
        // Clic en uno que ya está: cambia de número.
        notch.Values[1] = "3";
        Click(14, -7);
        if (P().Notches.Count != 7 || P().Notches[0].Type != 4) Fail("Piquete: clic en uno puesto no le cambió el número.");
        notch.Values[1] = "0";
        Click(14, -7);

        // Modo Valor: desde Fin, a 2 cm.
        SetValueMode(true);
        Click(60, 100);
        if (pinned is null) Fail("Piquete en modo Valor: el clic no eligió la línea.");
        dataBox!.SetFromStart(false);
        dataBox.SetValue(0, "2");
        CommitValues(false);
        SetValueMode(false);
        if (P().Notches.Count != 8 || Math.Abs(P().Notches[7].AlongMm - 140) > 1e-6) Fail("Piquete con Fin 2: no está a 2 cm del final.");

        // En cruce: la línea de dentro, alargada, corta el bajo en x = 120. Si se mueve, el piquete la sigue.
        Execute("notchCross");
        Click(130, 0);
        Click(120, 45);
        if (P().Notches.Count != 9 || P().Notches[8].CrossLineId == 0) Fail("Piquete en cruce: no se puso.");
        var inner = editor.Document.Lines[^1];
        if (editor.TryExecute(PointEdits.MovePoints(editor.Document, inner.PointIds, new Vec2(10, 0))) is { } noMove) Fail(noMove);
        if (Math.Abs(editor.Document.NotchGeometry(P(), P().Notches[8]).Outer.X - 130) > 1e-6) Fail("Piquete en cruce: no siguió a la línea.");

        // Repartir: tres marcas X en el lado izquierdo, y fila de taladros.
        Execute("spreadPoints");
        tools["spreadPoints"].Inputs!.Values[4] = "1";
        Click(0, 50);
        Render();
        if (shot("repartir.png") is { } spreadShot) SaveScreenshot(spreadShot);
        CommitValues(true);
        if (editor.Document.MarkedPoints.Count != 3) Fail($"Repartir: {editor.Document.MarkedPoints.Count} marcas (se esperaban 3).");
        tools["spreadPoints"].Inputs!.Values[4] = "0";
        Execute("drillRow");
        Click(20, 70);
        Click(100, 70);
        if (P().Drills.Count != 5) Fail($"Fila de taladros: {P().Drills.Count} (se esperaban 5).");

        // Punto dentro de la pieza: taladro. X: se ve siempre.
        Execute("point");
        Click(30, 40);
        if (P().Drills.Count != 6) Fail("Punto dentro de la pieza: no puso un taladro.");
        Execute("markPoint");
        Click(60, 40);
        if (editor.Document.MarkedPoints.Count != 4) Fail("Marcar punto X: no puso la marca.");
        Execute("select");
        Render();
        if (shot("piquetes.png") is { } notchShot) SaveScreenshot(notchShot);

        // Mover punto: en horizontal, por la línea y suave.
        Execute("move");
        var move = tools["move"].Inputs!;
        if (!new MoveTool(editor, () => Surface.View, ShowMessage).Inputs.Options[1]) Fail("Mover: «Mover juntos los extremos unidos» no viene marcada.");
        var corner = editor.Document.Points.First(p => p.Position.NearlyEquals(new Vec2(160, 100), 1e-6)).Id;
        move.Values[5] = "2";
        Click(160, 100);
        Click(150, 70);
        if (!editor.Document.FindPoint(corner)!.Position.NearlyEquals(new Vec2(150, 100), 0.5)) Fail($"Mover en horizontal: quedó en {editor.Document.FindPoint(corner)!.Position}.");
        move.Values[5] = "1";
        Click(150, 100);
        Surface.SimulateMove(S(140, 101));
        Render();
        if (shot("mover-por-linea.png") is { } slideShot) SaveScreenshot(slideShot);
        Click(140, 101);
        var slid = editor.Document.FindPoint(corner)!.Position;
        if (Math.Abs(slid.Y - 100) > 0.01 || Math.Abs(slid.X - 140) > 0.5) Fail($"Mover por la línea: quedó en {slid}.");
        move.Values[5] = "0";
        move.Options[0] = true;
        Click(140, 100);
        dataBox!.SetValue(0, "1");
        CommitValues(true);
        if (!editor.Document.FindPoint(corner)!.Position.NearlyEquals(slid + new Vec2(10, 0), 0.01)) Fail("Mover suave con X = 1: no se movió 1 cm.");
        move.Options[0] = false;
        SetValueMode(false);

        // Tabla de piquetes.
        var table = new NotchTableWindow(editor.Document.NotchTypes) { Owner = this };
        table.AddRow();
        if (table.Types.Count != 8) Fail("Tabla de piquetes: «Añadir» no añadió.");
        SaveDialogScreenshot(table, shot("tabla-piquetes.png"));
        Execute("select");
        editor.Reset(saved);
    }
}
