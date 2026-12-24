using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>Un pantalón corto, con otras tallas y otros tejidos, para cortarlo con el patrón de las pruebas.</summary>
    private static PatternDocument TrousersPattern()
    {
        var doc = new PatternDocument(new SizeTable(["S", "M", "L"], 1));
        var undo = new UndoStack(doc);
        int Piece(string name, Vec2[] p, int[][] lines, double x)
        {
            var draw = AddGeometryCommand.WithCorners([.. p.Select(q => q + new Vec2(x, 0))], [.. lines.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], name);
            undo.Execute(draw);
            undo.Execute(PieceEdits.CreateTrace(doc, draw.CreatedLineIds, [], null, 10, name));
            var id = doc.Pieces[^1].Id;
            undo.Execute(new SetGrainCommand(id, new Vec2(x + 90, 60), new Vec2(x + 90, 300)));
            foreach (var i in Enumerable.Range(0, p.Length).Where(i => p[i].X > 150)) undo.Execute(new SetGradeCommand(draw.CreatedPointIds[i], [new Vec2(8, 0), new Vec2(8, 0)]));
            return id;
        }
        var front = Piece("Pernera delantera", [new(0, 0), new(230, 0), new(250, 210), new(215, 240), new(205, 270), new(190, 470), new(0, 480), new(-12, 240)], [[0, 1], [1, 2], [2, 3, 4, 5], [5, 6], [6, 7, 0]], 0);
        var back = Piece("Pernera trasera", [new(0, 0), new(250, 0), new(300, 200), new(240, 250), new(222, 290), new(200, 505), new(0, 480), new(-14, 240)], [[0, 1], [1, 2], [2, 3, 4, 5], [5, 6], [6, 7, 0]], 420);
        var pocket = Piece("Bolsillo", [new(0, 0), new(170, 0), new(170, 190), new(85, 215), new(0, 190)], [[0, 1], [1, 2], [2, 3], [3, 4], [4, 0]], 840);
        undo.Execute(new SetModelCommand(new GarmentModel("Bermuda", "", [new Fabric("Tela", 1400), new Fabric("Forro", 1200)],
            new Dictionary<int, PieceCut> { [front] = new("Tela", 2, true, null), [back] = new("Tela", 2, true, null), [pocket] = new("Forro", 4, true, null) }, [])));
        undo.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker with { SizeQuantities = [0, 1, 0] }, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        return doc;
    }

    /// <summary>La barra de la marcada, con sus tres pestañas, en pantallas de varios anchos: para ver que nada queda apretado.</summary>
    private void MarkerBars(Func<string, string?> shot)
    {
        foreach (var width in new[] { 980, 1360, 1900 })
        {
            if (shot($"marcada-barra-{width}.png") is not { } path) continue;
            var all = new System.Windows.Controls.StackPanel { Width = width };
            foreach (var tab in GebeCAD.Core.Ui.MarkerLayout.Tabs)
            {
                var bar = NewMarkerBar();
                ShowFabricsIn(bar);
                bar.SelectedTab = tab.Name;
                all.Children.Add(bar.TabsBar);
                all.Children.Add(bar.Body);
            }
            var holder = new System.Windows.Controls.Border { Child = all, Background = DialogParts.Res("ChromeBackBrush") };
            System.Windows.Documents.TextElement.SetFontFamily(holder, FontFamily);
            System.Windows.Documents.TextElement.SetForeground(holder, DialogParts.Res("TextBrush"));
            for (var i = 0; i < 2; i++)
            {
                holder.Measure(new Size(width, double.PositiveInfinity));
                holder.Arrange(new Rect(holder.DesiredSize));
                holder.UpdateLayout();
            }
            SaveElementImage(holder, path);
        }
    }

    /// <summary>0.51: varios modelos en la misma tela, líneas de guía, medir, dar la vuelta, hueco por lado, retocar, encoger y qué se escribe en cada pieza.</summary>
    private void RunMarkerModelsSmokeTest(Func<string, string?> shot)
    {
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Marcada con modelos: " + what);
        }
        void Settle()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            UpdateLayout();
        }
        void Picture(string name)
        {
            Settle();
            toast.Hide();
            Settle();
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) Expect(false, error);
        }
        PatternDocument Doc() => editor.Document;
        Marker Now() => Doc().Marker;
        int Pending() => MarkerGeometry.Unplaced(Doc(), Now()).Count;
        string Wrong() => string.Join("; ", MarkerGeometry.Issues(Doc(), Now()).Values.Distinct());

        var (saved, savedBump, savedLabels) = (Doc(), MarkerArea.AutoBump, MarkerArea.Labels);
        editor.Reset(ReviewPattern());
        var ids = Doc().Pieces.ToDictionary(p => p.Name, p => p.Id);
        Must(new SetModelCommand(new GarmentModel("Blusa", "", [new Fabric("Principal", 1400), new Fabric("Forro", 1200)], new Dictionary<int, PieceCut>
        {
            [ids["Delantero"]] = new("Principal", 2, true, null), [ids["Espalda"]] = new("Principal", 2, true, null),
        }, [])));
        MarkerModeButton.IsChecked = true;
        Settle();

        // La ventana, con un patrón a punto de añadir.
        var trousers = TrousersPattern();
        var window = NewModelsWindow();
        window.ShowActivated = false;
        window.Show();
        Expect(window.Listed == 1, "la ventana no enseña el patrón abierto.");
        window.Offer(new PatternDocument(), "vacio.gbc");
        Expect(window.Says.Contains("ninguna pieza"), "deja añadir un patrón vacío.");
        window.Offer(trousers, "bermuda.gbc");
        window.Type(0, 0, 0);
        Expect(!window.Add() && window.Says.Length > 0, "deja añadir un modelo sin ninguna prenda.");
        window.Type(1, 1, 0);
        window.UpdateLayout();
        Expect(window.OnCloth(0) == 4 && window.OnCloth(1) == 8, $"en la tela de la ventana hay {window.OnCloth(0)} y {window.OnCloth(1)} piezas, y son 4 y 8.");
        if (shot("modelos-anadir.png") is { } adding) SaveWindowImage(window, adding);
        Expect(window.Add(), "no añadió el modelo. " + window.Says);
        Expect(window.Listed == 2 && Doc().Guests.Count == 1, "el modelo no sale en la lista.");
        window.UpdateLayout();
        if (shot("modelos.png") is { } both) SaveWindowImage(window, both);
        window.ToEnd();
        if (shot("modelos-final.png") is { } bottom) SaveWindowImage(window, bottom);
        // Al pasar a otro modelo, lo cambiado se guarda; y las prendas del nuestro se cambian igual.
        window.Type(2, 1, 0);
        window.Pick(0);
        Expect(Doc().Guests[0].Quantities.SequenceEqual([2, 1, 0]) && window.OnCloth(1) == 12, "al pasar a otro modelo se pierde lo escrito. " + window.Says);
        window.Type(0, 0, 2, 0, 0);
        window.UpdateLayout();
        if (shot("modelos-nuestro.png") is { } own) SaveWindowImage(window, own);
        Expect(window.Save() && Now().QuantityOf(2) == 2, "no cambia las prendas de nuestro patrón. " + window.Says);
        window.Type(0, 0, 1, 0, 0);
        window.Pick(1);
        window.Type(1, 1, 0);
        Expect(window.Save() && window.Reread(trousers, "bermuda.gbc"), "no guarda los cambios o no vuelve a leer el archivo. " + window.Says);
        window.Close();
        Expect(Pending() == 4 + 8, $"en la bandeja hay {Pending()} piezas y son 12.");
        Picture("modelos-bandeja.png");

        // Se colocan las de los dos, y se guardan y se abren.
        Execute("mkAllDown");
        MarkerArea.SelectAll();
        MarkerArea.Slide(-1, -1);
        Expect(Pending() == 0 && Wrong().Length == 0, "al bajar las de los dos modelos algo queda mal. " + Wrong());
        var reopened = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc()));
        Expect(reopened.Guests.Count == 1 && reopened.Marker == Now(), "al guardar y abrir se pierde el otro modelo.");
        MarkerArea.ResetSelection();
        MarkerArea.FitToFabric();
        Picture("modelos-tela.png");

        // Medir.
        MarkerArea.PressKey(Key.M, ModifierKeys.None);
        Expect(MarkerArea.Measuring, "la tecla M no empieza a medir.");
        var (low, high) = MarkerGeometry.BoxOf(Doc(), Now(), [Now().Placements[0]]);
        MarkerArea.MeasureBetween(new Vec2(0, 0), new Vec2(MarkerGeometry.Length(Doc(), Now()), Now().LayWidthMm - 1));
        Expect(MarkerArea.Measured is { } line && Math.Abs(line.To.Y - Now().LayWidthMm) < 0.01, "al medir no se engancha al orillo.");
        Expect(high.X > low.X, "la primera pieza no ocupa nada.");
        Picture("modelos-medir.png");
        MarkerArea.PressKey(Key.Escape, ModifierKeys.None);
        Expect(!MarkerArea.Measuring, "Esc no deja de medir.");

        // Dar la vuelta: de punta a punta y otra vez, como estaba.
        var before = Now();
        Execute("mkMirrorEnds");
        Expect(Now() != before && Wrong().Length == 0, "no dio la vuelta, o la estropeó. " + Wrong());
        Execute("mkMirrorEnds");
        Expect(Now().Placements.Zip(before.Placements).All(p => p.First.Offset.NearlyEquals(p.Second.Offset, 0.01) && p.First.Flipped == p.Second.Flipped), "dándole la vuelta dos veces no queda como estaba.");

        // Líneas de guía: con la medida, con el ratón y arrastrándola.
        Point Screen(double x, double y)
        {
            var p = MarkerArea.View.WorldToScreen(new Vec2(x, y));
            return new Point(p.X, p.Y);
        }
        var length = MarkerGeometry.Length(Doc(), Now());
        Execute("mkGuideAcross");
        Expect(MarkerArea.PlacingGuide == GuideKind.Across, "no empieza a poner la línea.");
        Settle();
        MarkerArea.GuideText = "Tono 2";
        MarkerArea.Press(Screen(length + 200, 500), add: false);
        Expect(Now().Guides.Count == 1 && Now().Guides[0].Text == "Tono 2" && MarkerArea.SelectedGuide == 0, "no puso la línea de guía.");
        var at = Now().Guides[0].From.X;
        MarkerArea.Press(Screen(at, 300), add: false);
        MarkerArea.Drag(Screen(at + 20, 300));
        MarkerArea.Drag(Screen(at + 100, 300));
        MarkerArea.Release();
        Expect(Math.Abs(Now().Guides[0].From.X - at - 100) < 1, $"al arrastrar la línea pasa de {at:0} a {Now().Guides[0].From.X:0}.");
        MarkerArea.FitToFabric();
        Picture("modelos-guia-elegida.png");
        Execute("mkGuideAlong");
        Picture("modelos-guia-nueva.png");
        MarkerArea.AddGuide(new MarkerGuide(GuideKind.Along, new Vec2(0, 20), default, ""));
        Expect(Pending() > 0, "las piezas que cruza la línea no van a la bandeja.");
        MarkerArea.ReturnSelectedToTray();
        Expect(Now().Guides.Count == 1, "no se quita la línea de guía con Supr.");
        while (Pending() > 0) editor.Undo.Undo();
        MarkerArea.AutoBump = true;
        MarkerArea.Choose([Now().Placements[^1].Instance], add: false);
        MarkerArea.FitToFabric();
        Picture("modelos-guia.png");

        // Hueco por lado y en bloque.
        var sides = NewSidesWindow()!;
        sides.ShowActivated = false;
        sides.Show();
        sides.Type("nada", "", "", "", false);
        Expect(!sides.Apply() && sides.Says.Length > 0, "deja guardar un hueco que no es un número.");
        sides.Type("2", "2", "0,5", "3", true);
        sides.UpdateLayout();
        if (shot("modelos-bloque.png") is { } block) SaveWindowImage(sides, block);
        sides.Type("2", "", "", "1,5", false);
        sides.UpdateLayout();
        if (shot("modelos-hueco.png") is { } gap) SaveWindowImage(sides, gap);
        Expect(sides.Apply(), "no guardó el hueco. " + sides.Says);
        sides.Close();
        var padded = Now().Placements[^1];
        Expect(MarkerGeometry.SpaceOf(Doc(), Now(), padded) is not null, "la pieza no lleva su hueco.");

        // Retocar: sin arreglos lo dice; con uno, solo cambia esa.
        MarkerArea.Choose([Now().Placements[0].Instance], add: false);
        Expect(NewRetouchWindow() is null && MessageText.Text.Contains("arreglo"), "sin arreglos no dice qué hacer.");
        var front = Doc().FindPiece(ids["Delantero"])!;
        var hem = front.Edges.SelectMany(e => Doc().FindLine(e.LineId)!.PointIds).Distinct().Where(id => Doc().FindPoint(id)!.Position.Y < 30).ToDictionary(id => id, _ => new Vec2(0, -1));
        Must(new SetSpecialSizesCommand([new Alteration("Largo", hem)], []));
        MarkerArea.Choose([Now().Placements.First(p => p.Instance.PieceId == ids["Delantero"]).Instance], add: false);
        var retouch = NewRetouchWindow()!;
        retouch.ShowActivated = false;
        retouch.Show();
        retouch.Type(0, "4");
        retouch.UpdateLayout();
        if (shot("modelos-retocar.png") is { } rt) SaveWindowImage(retouch, rt);
        Expect(retouch.Apply(), "no retocó la pieza. " + retouch.Says);
        retouch.Close();
        Expect(Now().Placements.Count(p => p.Retouch is not null) == 1, "el retoque no quedó en una sola pieza.");
        editor.Undo.Undo();

        // La tela encoge.
        var cloth = NewFabricWindow();
        cloth.ShowActivated = false;
        cloth.Show();
        cloth.Shrink("tres", "");
        Expect(cloth.Says.Contains("tanto por ciento") && !cloth.Apply(), "deja escribir cualquier cosa en lo que encoge.");
        cloth.Shrink("3", "1,5");
        cloth.UpdateLayout();
        if (shot("modelos-encoge.png") is { } sh) SaveWindowImage(cloth, sh);
        Expect(cloth.Apply(), "no guardó lo que encoge. " + cloth.Says);
        cloth.Close();
        Expect(Now().Options.ShrinkLengthPct == 3, "la tela no quedó encogida.");
        MarkerArea.SelectAll();
        MarkerArea.Slide(-1, 0);
        while (Now().Options.ShrinkLengthPct != 0) editor.Undo.Undo();

        // Qué se escribe en cada pieza, en el papel y en la pantalla.
        var savedPlot = settings.MarkerPlot;
        var plot = NewPlotWindow(false);
        plot.ShowActivated = false;
        plot.Show();
        plot.Write(MarkerData.Name | MarkerData.Size | MarkerData.Garment | MarkerData.Side | MarkerData.Model, "");
        plot.UpdateLayout();
        Expect(plot.Sheet.Texts.Any(t => t.Text == "Bermuda") && plot.Sheet.Texts.Any(t => t.Text.StartsWith("Prenda ", StringComparison.Ordinal)), "en el papel no sale lo elegido.");
        if (shot("modelos-papel.png") is { } pp) SaveWindowImage(plot, pp);
        plot.Close();
        Execute("mkLabelsPaper");
        Expect(MarkerArea.Labels == MarkerLabels.AsPaper, "no cambian los rótulos.");
        MarkerArea.ResetSelection();
        MarkerArea.FitToFabric();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        Picture("modelos-oscuro.png");
        window = NewModelsWindow();
        window.ShowActivated = false;
        window.Show();
        window.UpdateLayout();
        if (shot("modelos-ventana-oscuro.png") is { } wd) SaveWindowImage(window, wd);
        Expect(window.Remove() && Doc().Guests.Count == 0 && Now().Placements.All(p => p.Instance.PieceId < GuestModel.Step), "no quitó el modelo. " + window.Says);
        // Traer su marcada hecha: detrás de la nuestra.
        window.Offer(trousers, "bermuda.gbc");
        Expect(window.CanBring, "no deja traer su marcada.");
        var mine = MarkerGeometry.Length(Doc(), Now());
        window.Bring();
        window.UpdateLayout();
        if (shot("modelos-traer.png") is { } br) SaveWindowImage(window, br);
        Expect(window.Add() && MarkerGeometry.Length(Doc(), Now()) > mine + 100 && Pending() == 0, "no trajo su marcada detrás. " + window.Says);
        window.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        Execute("mkLabelsBasic");

        settings.MarkerPlot = savedPlot;
        (MarkerArea.AutoBump, MarkerArea.Labels) = (savedBump, savedLabels);
        PatternModeButton.IsChecked = true;
        editor.Reset(saved);
    }
}
