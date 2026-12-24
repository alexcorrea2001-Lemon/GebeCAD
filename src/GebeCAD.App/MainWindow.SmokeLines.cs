using System.Windows.Input;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.18.1: con «Línea», el segundo clic con la mano un poco movida (pulsar y soltar a 10 px) termina la
    /// línea y no empieza otra. Trabaja en un documento nuevo.
    /// </summary>
    private void RunLineChainSmokeTest(Func<string, string?> shot)
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        Surface.FitToDocument();
        UpdateLayout();

        Execute("line");
        var a = new Vec2(200, 200);
        var b = new Vec2(400, 260);
        Surface.Simulate(MouseButton.Left, true, a);
        Surface.Simulate(MouseButton.Left, false, a);
        Surface.Simulate(MouseButton.Left, true, b);
        Surface.SimulateMove(new Vec2(b.X + 10, b.Y));
        Surface.Simulate(MouseButton.Left, false, new Vec2(b.X + 10, b.Y));
        if (editor.Document.Lines.Count != 1) Fail($"Línea: el segundo clic creó {editor.Document.Lines.Count} líneas.");
        if (!tools["line"].Hint.Contains("inicio")) Fail("Línea: tras el segundo clic quedó otra línea empezada.");

        // Arrastrar en el primer paso sigue sirviendo para hacer la línea de una vez.
        var c = new Vec2(200, 400);
        Surface.Simulate(MouseButton.Left, true, c);
        Surface.SimulateMove(new Vec2(300, 400));
        Surface.Simulate(MouseButton.Left, false, new Vec2(450, 400));
        if (editor.Document.Lines.Count != 2) Fail("Línea: arrastrar ya no hace la línea.");
        if (!tools["line"].Hint.Contains("inicio")) Fail("Línea: tras arrastrar quedó otra línea empezada.");

        // Recuadro de valores con la línea empezada: sale más allá del final, sin tapar el cursor ni la línea.
        var d = new Vec2(150, 120);
        var e = new Vec2(300, 160);
        Surface.Simulate(MouseButton.Left, true, d);
        Surface.Simulate(MouseButton.Left, false, d);
        Surface.SimulateMove(e);
        OnPopupRequested(e, Surface.View.ScreenToWorld(e));
        if (!Values.IsOpen) Fail("Línea: el recuadro de valores no se abrió.");
        var box = Values.Offset;
        var size = Values.Content!.RenderSize;
        bool Inside(Vec2 p) => p.X >= box.X && p.X <= box.X + size.Width && p.Y >= box.Y && p.Y <= box.Y + size.Height;
        for (var t = 0.0; t <= 1.0001; t += 0.05)
            if (Inside(d + (e - d) * t)) Fail($"Línea: el recuadro ({box}, {size.Width:0}×{size.Height:0}) tapa la línea o su final ({e}).");
        Values.Close();
        tools["line"].Cancel();

        // Cotas (0.18.1): lista con «Borrar» una a una, y clic en una cota con Medir la elige para Supr.
        Execute("measure");
        void Click(Vec2 at)
        {
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        Click(new Vec2(480, 60));
        Click(new Vec2(620, 60));
        Click(new Vec2(480, 120));
        Click(new Vec2(620, 120));
        if (editor.Document.Dimensions.Count != 2) Fail($"Medir: se esperaban 2 cotas y hay {editor.Document.Dimensions.Count}.");
        UpdateLayout();
        if (DimensionsBox.Visibility != System.Windows.Visibility.Visible) Fail("Medir: no sale la lista de cotas.");
        if (DimensionsPanel.Children.OfType<System.Windows.Controls.DockPanel>().Count() != 2) Fail("Medir: la lista no tiene una fila por cota.");
        RemoveDimensionAt(0);
        if (editor.Document.Dimensions.Count != 1) Fail("Medir: «Borrar» no quitó solo una cota.");
        Click(new Vec2(550, 120));
        if (!editor.SelectedDimensions.Contains(0)) Fail("Medir: clic en la cota no la eligió.");
        Delete_Executed(null, null!);
        if (editor.Document.Dimensions.Count != 0) Fail("Medir: Supr no borró la cota elegida.");

        // Ventana de reglas (0.18.1): vacía con su aviso, y con una regla en la lista.
        var rules = new GradeRulesWindow(() => editor.Document, c => editor.TryExecute(c)) { Owner = this, ShowActivated = false };
        rules.Show();
        rules.UpdateLayout();
        if (shot("reglas-vacia.png") is { } empty) SaveWindowImage(rules, empty);
        rules.Close();
        if (editor.TryExecute(new GebeCAD.Core.Commands.SaveGradeRuleCommand(new GradeRule(3, "Costado", Enumerable.Repeat(new Vec2(5, 0), editor.Document.Sizes.StepCount).ToArray()))) is { } ruleError)
            Fail(ruleError);
        rules = new GradeRulesWindow(() => editor.Document, c => editor.TryExecute(c)) { Owner = this, ShowActivated = false };
        rules.Show();
        rules.UpdateLayout();
        rules.Close();
        // Una pieza con esa regla en dos puntos: la ventana dice quién la usa (0.54).
        var used = GebeCAD.Core.Construction.Construct.Rectangle(new Vec2(-900, 0), 200, 300);
        if (editor.TryExecute(used) is { } rectError) Fail(rectError);
        if (editor.TryExecute(new GebeCAD.Core.Commands.CreatePieceCommand(used.CreatedLineIds, "Delantero", 10)) is { } pieceError) Fail(pieceError);
        if (editor.TryExecute(GebeCAD.Core.Commands.GradeRules.Assign(editor.Document, [.. editor.Document.FindLine(used.CreatedLineIds[1])!.PointIds], 3)) is { } useError) Fail(useError);
        rules = new GradeRulesWindow(() => editor.Document, c => editor.TryExecute(c)) { Owner = this, ShowActivated = false };
        rules.Show();
        rules.Pick(3);
        rules.UpdateLayout();
        if (shot("reglas-una.png") is { } one) SaveWindowImage(rules, one);
        if (!rules.Renumber(12).Contains("ahora la 12", StringComparison.Ordinal) || editor.Document.GradeRules[0].Number != 12) Fail("Reglas: no cambió el número.");
        rules.Close();
        editor.Reset(saved);
    }
}
