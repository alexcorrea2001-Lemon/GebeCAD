using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Commands;

namespace GebeCAD.App;

/// <summary>
/// 0.20 «Enviar al menú»: piezas guardadas aparte, fuera de la mesa. Se ven en la tarjeta «Piezas aparte» del panel
/// derecho, de donde se sacan cuando hacen falta.
/// </summary>
public partial class MainWindow
{
    /// <summary>Piezas elegidas: la pieza seleccionada y las que tienen todo su contorno dentro del rectángulo de selección.</summary>
    internal IReadOnlyList<int> ChosenPieces()
    {
        var doc = editor.Document;
        var ids = new List<int>();
        if (editor.SelectedPieceId is int id && doc.FindPiece(id) is not null && !doc.IsStored(id)) ids.Add(id);
        if (editor.SelectedLines.Count > 0)
            ids.AddRange(doc.PiecesOnTable.Where(p => !ids.Contains(p.Id) && p.Edges.All(e => editor.SelectedLines.Contains(e.LineId))).Select(p => p.Id));
        return ids;
    }

    private void StoreSelectedPieces()
    {
        var ids = ChosenPieces();
        if (ids.Count == 0)
        {
            ShowMessage("Elige la pieza con Seleccionar (clic dentro, o un rectángulo alrededor de varias) y pulsa «Enviar al menú».");
            return;
        }
        tools[currentTool].Cancel();
        editor.ClearSelection();
        Run(new StorePiecesCommand(ids, store: true));
        // 0.26 nota 4: que se vea que no se ha borrado y dónde está.
        var names = string.Join(", ", ids.Select(i => $"«{editor.Document.FindPiece(i)?.Name}»"));
        ShowResult(ids.Count == 1
            ? $"{names} está guardada aparte (no se ha borrado): sale de la mesa, de la marcada y de la orden. Para volver a ponerla, «Sacar» en «Piezas aparte», a la derecha. Ctrl+Z lo deshace."
            : $"{ids.Count} piezas guardadas aparte ({names}), no se han borrado. Para volver a ponerlas, «Sacar» en «Piezas aparte», a la derecha. Ctrl+Z lo deshace.");
    }

    /// <summary>Saca una pieza del menú y la deja elegida en la mesa.</summary>
    internal void TakeOutPiece(int pieceId)
    {
        tools[currentTool].Cancel();
        Run(new StorePiecesCommand([pieceId], store: false));
        if (!editor.Document.IsStored(pieceId)) editor.SelectPiece(pieceId);
    }

    private void RefreshStoredCard()
    {
        var doc = editor.Document;
        var stored = doc.Pieces.Where(p => doc.IsStored(p.Id)).ToArray();
        StoredBox.Visibility = stored.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        StoredPanel.Children.Clear();
        if (stored.Length == 0) return;
        StoredPanel.Children.Add(new TextBlock { Text = $"Piezas aparte ({stored.Length})", Style = (Style)FindResource("CardTitle") });
        foreach (var piece in stored)
        {
            var id = piece.Id;
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Tag = "aparte" };
            var take = new Button { Content = "Sacar", Padding = new Thickness(8, 2, 8, 2), ToolTip = "Volver a poner la pieza en la mesa" };
            take.Click += (_, _) => TakeOutPiece(id);
            DockPanel.SetDock(take, Dock.Right);
            row.Children.Add(take);
            row.Children.Add(new TextBlock { Text = piece.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            StoredPanel.Children.Add(row);
        }
    }
}
