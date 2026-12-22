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
