using System.Runtime.InteropServices;
using System.Windows;
using GebeCAD.App.Chrome;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Verification;

namespace GebeCAD.App;

/// <summary>0.23 Verificar: Terminado, Limpiar y el portapapeles de piezas.</summary>
public partial class MainWindow
{
    /// <summary>Terminado: revisa todas las piezas y dice qué le pasa a cada una.</summary>
    internal IReadOnlyDictionary<int, IReadOnlyList<string>> ReviewPieces(bool showDialog = true)
    {
        var doc = editor.Document;
        var issues = PieceCheck.Issues(doc);
        var count = doc.PiecesOnTable.Count();
        if (issues.Count == 0)
        {
            ShowResult(count == 0 ? "No hay piezas que revisar." : $"Terminado: {count} pieza{(count == 1 ? "" : "s")} revisada{(count == 1 ? "" : "s")}, todo en orden.");
            return issues;
        }
        var lines = issues.Take(15).Select(kv => $"• {doc.FindPiece(kv.Key)!.Name}: {string.Join("; ", kv.Value)}.");
        var text = string.Join("\n", lines) + (issues.Count > 15 ? $"\n… y {issues.Count - 15} piezas más." : "");
        editor.SelectPiece(issues.Keys.First());
        ShowResult($"Terminado: {issues.Count} de {count} piezas tienen algo que revisar.");
        if (showDialog)
            new AppDialog(this, DialogKind.Warning, "Terminado: piezas que revisar", text, ["Cerrar"], 0, 0).ShowDialog();
        return issues;
    }

    /// <summary>Limpiar: quita puntos sueltos y líneas sin largo (Ctrl+Z lo deshace).</summary>
    internal void CleanUp()
    {
        if (Cleanup.Command(editor.Document) is not { } clean)
        {
            ShowResult("Limpiar: no hay nada que quitar.");
            return;
        }
        tools[currentTool].Cancel();
        editor.ClearSelection();
        Run(clean.Command);
        var parts = new List<string>();
        if (clean.Points > 0) parts.Add($"{clean.Points} punto{(clean.Points == 1 ? "" : "s")} suelto{(clean.Points == 1 ? "" : "s")}");
        if (clean.Lines > 0) parts.Add($"{clean.Lines} línea{(clean.Lines == 1 ? "" : "s")} sin largo");
        ShowResult($"Limpiar: quitado{(clean.Points + clean.Lines == 1 ? "" : "s")} {string.Join(" y ", parts)}. Ctrl+Z lo deshace.");
    }

    /// <summary>Texto de las piezas elegidas para el portapapeles (null si no hay ninguna elegida).</summary>
    internal string? CopyPiecesText()
    {
        var ids = ChosenPieces();
        return ids.Count == 0 ? null : PieceClipboard.Copy(editor.Document, ids);
    }

    private void CopyPieces()
    {
        if (CopyPiecesText() is not { } text)
        {
            ShowMessage("Elige la pieza con Seleccionar (clic dentro, o un rectángulo alrededor de varias) y pulsa Ctrl+C.");
            return;
        }
        try
        {
            Clipboard.SetText(text);
            var n = ChosenPieces().Count;
            ShowResult(n == 1 ? "Pieza copiada. Ctrl+V la pega (también en otro proyecto)." : $"{n} piezas copiadas. Ctrl+V las pega.");
        }
        catch (COMException)
        {
            ShowMessage("No se pudo usar el portapapeles de Windows. Prueba otra vez.");
        }
    }

    private void PastePieces()
    {
        string? text = null;
        try
        {
            if (Clipboard.ContainsText()) text = Clipboard.GetText();
        }
        catch (COMException)
        {
        }
        if (!PieceClipboard.IsPieces(text))
        {
            ShowMessage("En el portapapeles no hay piezas de GEBECAD. Copia una pieza con Ctrl+C.");
            return;
        }
        PastePiecesText(text!);
    }

    /// <summary>Pega las piezas a la derecha de lo que ya hay (o en su sitio si el proyecto está vacío) y las deja elegidas.</summary>
    internal void PastePiecesText(string text)
    {
        var doc = editor.Document;
        var (min, _) = PieceClipboard.Extent(text);
        var offset = doc.Bounds() is { } b ? new Vec2(b.Max.X + 50 - min.X, b.Min.Y - min.Y) : Vec2.Zero;
        var before = doc.Pieces.Select(p => p.Id).ToHashSet();
        tools[currentTool].Cancel();
        Run(PieceClipboard.Paste(doc, text, offset));
        var added = editor.Document.Pieces.Where(p => !before.Contains(p.Id)).ToArray();
        if (added.Length == 0) return;
        editor.SelectPiece(added[0].Id);
        Surface.FitToDocument();
        ShowResult(added.Length == 1 ? $"Pegada «{added[0].Name}»." : $"Pegadas {added.Length} piezas.");
    }
}
