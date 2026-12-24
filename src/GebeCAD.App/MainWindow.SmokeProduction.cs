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
    /// 0.19 Modelo y orden: rellenar el modelo y la orden en sus ventanas, margen por talla con «Solo tallas»,
    /// línea de casado con clic, y pasar la orden a la marcada. Trabaja en un documento nuevo.
    /// </summary>
    private void RunProductionSmokeTest(Func<string, string?> shot)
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
        int Piece(Vec2 at, string name)
        {
            var rect = Construct.Rectangle(at, 300, 400);
            Must(rect);
            var c = new CreatePieceCommand(rect.CreatedLineIds, name);
            Must(c);
            return c.CreatedId;
        }
        var front = Piece(Vec2.Zero, "Delantero");
        var back = Piece(new Vec2(450, 0), "Espalda");
        Surface.FitToDocument();
        UpdateLayout();

        // Modelo: Delantero «cortar 2 (par)» de Principal; Espalda sin datos.
        var model = new ModelWindow(() => editor.Document, c => editor.TryExecute(c)) { Owner = this, ShowActivated = false };
        model.Show();
        model.UpdateLayout();
        var row = model.Pieces.Single(p => p.PieceId == front);
        row.Fabric.SelectedItem = "Principal";
        row.Pairs.IsChecked = true;
        if (row.Quantity.Text != "2") Fail($"Modelo: al marcar «Par» la cantidad no pasó a 2 ({row.Quantity.Text}).");
        if (!model.Apply()) Fail("Modelo: no se guardó.");
        if (shot("modelo.png") is { } m1) SaveWindowImage(model, m1);
        model.Close();
        if (GebeCAD.Core.Production.Cutting.Label(editor.Document, editor.Document.FindPiece(front)!) != "Cortar 2 (par) · Principal")
            Fail("Modelo: la pieza no lleva «Cortar 2 (par) · Principal».");
        if (editor.Document.Model.CutOf(back) is not null) Fail("Modelo: la espalda sin tejido no debería tener corte.");

        // Margen por talla: 2 cm solo en la 44, en el tramo de abajo del delantero.
        Execute("seam");
        tools["seam"].Inputs!.Values[0] = "2";
        tools["seam"].Inputs!.Values[1] = "44";
        Click(S(150, 0));
        if (editor.Document.Model.SeamExceptions.Count != 1) Fail($"Margen por talla: no se añadió. {MessageText.Text}");
        var k44 = editor.Document.Sizes.Names.ToList().IndexOf("44");
        var edge = editor.Document.Model.SeamExceptions[0].EdgeIndex;
        if (Math.Abs(editor.Document.ForSize(k44).FindPiece(front)!.SeamMm[edge] - 20) > 1e-6) Fail("Margen por talla: la 44 no tiene 2 cm.");
        if (Math.Abs(editor.Document.FindPiece(front)!.SeamMm[edge] - 10) > 1e-6) Fail("Margen por talla: cambió la talla base.");
        tools["seam"].Inputs!.Values[1] = "";

        // Línea de casado: clic en el costado izquierdo del delantero.
        Execute("matchLine");
        Click(S(0, 200));
        if (editor.Document.Order?.MatchLines.Count != 1) Fail($"Línea de casado: no se marcó. {MessageText.Text}");
        if (shot("pieza-con-corte.png") is { } p1) SaveScreenshot(p1);

        // Orden: 3 de la 38 y 5 de la 40, a la marcada.
        var order = NewOrderWindow();
        order.ShowActivated = false;
        order.Show();
        order.UpdateLayout();
        order.NumberBox.Text = "OP-1";
        order.Type(0, 0, "40", "5");
        order.Type(0, 0, "38", "3");
        order.Limits("150", "", "", "");
        if (!order.MakeMarkers()) Fail("Orden: no hizo las marcadas. " + order.Says);
        if (shot("orden-sencilla.png") is { } o1) SaveWindowImage(order, o1);
        order.Close();
        var doc = editor.Document;
        if (doc.Order?.Number != "OP-1" || doc.Order.QuantityOf("38") != 3) Fail("Orden: no se guardó.");
        if (doc.Marker.QuantityOf(1) != 3 || doc.Marker.QuantityOf(2) != 5) Fail("Orden: la marcada no tomó las cantidades.");
        if (GebeCAD.Core.Markers.MarkerGeometry.CopiesOf(doc, doc.Marker, front) != 2) Fail("Orden: la marcada no tomó «cortar 2» del delantero.");
        var html = GebeCAD.Core.Production.OrderSheet.Html(doc, doc.Order!, DateTime.Now);
        if (!html.Contains("Orden OP-1", StringComparison.Ordinal)) Fail("Hoja de orden: falta el número.");

        // Costo (0.40): estimado mientras la marcada no está hecha; con todas las piezas puestas, el de verdad.
        Must(new SetModelCommand(editor.Document.Model with { Reference = "313", Fabrics = [.. editor.Document.Model.Fabrics, new GebeCAD.Core.Production.Fabric("Forro", 1400)] }));
        var lining = Piece(new Vec2(900, 0), "Forro delantero");
        Must(new SetModelCommand(editor.Document.Model.WithCut(lining, new GebeCAD.Core.Production.PieceCut("Forro", 2, true, null))));
        var currencyBefore = settings.Currency;
        settings.Currency = "€";
        var costs = NewCostWindow();
        costs.ShowActivated = false;
        costs.Show();
        costs.UpdateLayout();
        costs.Rows[0].Price.Text = "9,50";
        costs.Rows[1].Price.Text = "tres";
        if (!costs.Says.Contains("no es un número", StringComparison.Ordinal) || costs.Apply()) Fail("Costo: dejó pasar un precio que no es un número.");
        costs.Rows[1].Price.Text = "3.2";
        costs.Rows[1].Extra.Text = "5";
        if (!costs.TotalText.Contains('€') || costs.Rows[0].Efficiency.IsReadOnly) Fail($"Costo: no se calculó ({costs.TotalText}).");
        costs.ExpenseRows[0].Amount.Text = "0,85";
        costs.ExpenseRows[2].Amount.Text = "6";
        if (!costs.Apply()) Fail("Costo: no se guardó. " + costs.Says);
        if (editor.Document.Model.Expenses.Count != 2) Fail("Costo: los otros gastos no quedaron en el proyecto.");
        if (shot("costo.png") is { } c1) SaveWindowImage(costs, c1);
        costs.Close();
        if (editor.Document.Model.Fabrics[1].PricePerMetre != 3.2 || editor.Document.Model.Fabrics[1].ExtraPct != 5) Fail("Costo: el precio no quedó en el proyecto.");
        // Cambiar el modelo no pierde los precios.
        var again = new ModelWindow(() => editor.Document, c => editor.TryExecute(c)) { Owner = this, ShowActivated = false };
        again.Show();
        again.Fabrics[1].Name.Text = "Forro raso";
        if (again.Pieces.Single(p => p.PieceId == lining) is var liningRow) liningRow.Fabric.SelectedItem = "Principal";
        again.Apply();
        again.Close();
        if (editor.Document.Model.Fabrics[1] is not { Name: "Forro raso", PricePerMetre: 3.2 } || editor.Document.Model.Expenses.Count != 2) Fail("Modelo: al guardarlo se perdió el precio.");
        editor.Undo.Undo();
        var marker = editor.Document.Marker;
        Must(new SetMarkerCommand(marker with { PieceCopies = new Dictionary<int, int>(marker.PieceCopies) { [lining] = 0 } }, "Marcada"));
        var left = GebeCAD.Core.Markers.MarkerGeometry.RequiredInstances(editor.Document, editor.Document.Marker);
        Must(new SetMarkerCommand(editor.Document.Marker with { Placements = [.. left.Select((x, i) => new GebeCAD.Core.Markers.Placement(x, new Vec2(i / 3 * 440, i % 3 * 480), false, false))] }, "Marcada"));
        costs = NewCostWindow();
        costs.ShowActivated = false;
        costs.Show();
        costs.UpdateLayout();
        if (!costs.Rows[0].Efficiency.IsReadOnly || !costs.Rows[0].Note.Text.StartsWith("De la marcada", StringComparison.Ordinal)) Fail($"Costo: no usó la marcada ({costs.Rows[0].Note.Text}).");
        if (shot("costo-marcada.png") is { } c2) SaveWindowImage(costs, c2);
        costs.Close();
        // En oscuro también se tiene que leer.
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        costs = NewCostWindow();
        costs.ShowActivated = false;
        costs.Show();
        costs.UpdateLayout();
        if (shot("costo-oscuro.png") is { } c3) SaveWindowImage(costs, c3);
        costs.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        settings.Currency = currencyBefore;

        Execute("select");
        editor.Reset(saved);
    }
}
