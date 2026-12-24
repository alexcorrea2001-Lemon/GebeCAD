using GebeCAD.Core.Commands;

namespace GebeCAD.App;

/// <summary>Tabla de piquetes (0.29).</summary>
public partial class MainWindow
{
    private void EditNotchTable()
    {
        var window = new NotchTableWindow(editor.Document.NotchTypes) { Owner = this };
        if (window.ShowDialog() != true) return;
        Run(new SetNotchTypesCommand(window.Types));
        if (window.UseForNew)
        {
            settings.NotchTable = window.Types.Select(t => t.Clean.ToText()).ToArray();
            settings.Save();
        }
        // La lista de números de la herramienta de piquete.
        BuildToolInputs(tools[currentTool].Inputs);
    }
}

/// <summary>Tabla de costuras (0.31).</summary>
public partial class MainWindow
{
    /// <summary>Los colores elegidos (0.54), al dibujo.</summary>
    private void ShowColors(UiSettings s)
    {
        Drawing.Inks.Use(s.SizeColors, s.NotchColors);
        Surface.FillMode = s.PieceFill;
        Surface.InvalidateVisual();
    }

    /// <summary>Colores de piezas, tallas y piquetes (0.54). La ventana se queda abierta mientras se trabaja.</summary>
    private ColorsWindow EditColors()
    {
        var window = OwnedWindows.OfType<ColorsWindow>().FirstOrDefault() ?? new ColorsWindow(settings, () => editor.Document, c => Run(c), () => ShowColors(settings)) { Owner = this };
        window.Show();
        window.Activate();
        return window;
    }

    /// <summary>Frases hechas para los textos (0.54).</summary>
    private void EditPhrases()
    {
        var window = new PhrasesWindow(settings.TextPhrases) { Owner = this };
        if (window.ShowDialog() != true) return;
        settings.Phrases = window.Phrases;
        settings.Save();
        BuildToolInputs(tools[currentTool].Inputs);
    }

    private void EditSeamTable()
    {
        var doc = editor.Document;
        var names = doc.Pieces.SelectMany(p => p.Edges).Select(e => doc.FindLine(e.LineId)?.Name).OfType<string>().Distinct(StringComparer.CurrentCultureIgnoreCase).Order().ToArray();
        var window = new SeamTableWindow(doc.SeamTable, names) { Owner = this };
        if (window.ShowDialog() != true) return;
        SaveSeamTable(window.Rows, window.ApplyNow);
        if (!window.UseForNew) return;
        settings.SeamTable = window.Rows.Select(r => r.ToText()).ToArray();
        settings.Save();
    }

    /// <summary>Guarda la tabla y, si se pide, pone sus márgenes en todas las piezas (en un solo paso de deshacer).</summary>
    private void SaveSeamTable(IReadOnlyList<GebeCAD.Core.Model.SeamRow> rows, bool applyNow)
    {
        var pieces = editor.Document.Pieces.Select(p => p.Id).ToArray();
        var set = new SetSeamTableCommand(rows);
        if (!applyNow || pieces.Length == 0 || rows.Count == 0)
        {
            Run(set);
            return;
        }
        Tools.EditRun.Run(editor, () => new SequenceCommand("Tabla de costuras", _ => set, d => GebeCAD.Core.Construction.SeamTable.Apply(d, pieces)), ShowMessage, ShowResult);
    }
}
