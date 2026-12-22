using GebeCAD.App.Chrome;
using GebeCAD.App.Tools;
using GebeCAD.Core.Geometry;

namespace GebeCAD.App;

/// <summary>0.37: panel de datos de punto, línea y pieza, y abrirlo desde el botón derecho.</summary>
public partial class MainWindow
{
    private InfoPanel? infoPanel;

    /// <summary>Pone el panel de datos si la herramienta es una de ellas. True si lo es.</summary>
    private bool BuildInfoPanel()
    {
        infoPanel?.Stop();
        infoPanel = null;
        if (tools[currentTool] is not InfoTool info) return false;
        ToolInputsBox.Visibility = System.Windows.Visibility.Visible;
        ToolInputsTitle.Text = info.Title;
        ToolInputsPanel.Children.Add(infoPanel = new InfoPanel(info));
        return true;
    }

    /// <summary>Botón derecho › Ver y cambiar sus datos: los de lo que está elegido.</summary>
    private void ShowInfoOfSelection()
    {
        var (point, line, piece) = (editor.SelectedPoint?.Id, editor.SelectedLine?.Id, editor.SelectedPiece?.Id);
        if (point is int p)
        {
            Execute("pointInfo");
            ((PointInfoTool)tools["pointInfo"]).Show(p);
        }
        else if (line is int l)
        {
            Execute("lineInfo");
            ((LineInfoTool)tools["lineInfo"]).Show(l);
        }
        else if (piece is int id)
        {
            Execute("pieceInfo");
            ((PieceInfoTool)tools["pieceInfo"]).Show(id);
        }
    }

    /// <summary>Mueve la vista si ese sitio no se ve (al pasar de un punto a otro).</summary>
    private void Reveal(Vec2 at)
    {
        var (s, w, h) = (Surface.View.WorldToScreen(at), Surface.ActualWidth, Surface.ActualHeight);
        if (w > 200 && h > 200 && (s.X < 40 || s.Y < 80 || s.X > w - 40 || s.Y > h - 40)) Surface.View.OffsetPx += new Vec2(w / 2 - s.X, h / 2 - s.Y);
        UpdateHint();
        Surface.InvalidateVisual();
    }
}
