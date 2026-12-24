using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Sacar una talla (0.54): clic en una pieza y sale al lado otra con la forma de esa talla, que ya no crece.</summary>
internal sealed class SizePieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : OnePieceTool(editor, view, report, note)
{
    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= new("Sacar una talla", ("Talla", $"{Doc.CutSizes.BaseIndex}"))
    {
        Choices = [(0, () => Doc.CutSizes.Names)],
    };

    protected override bool ShowsCut => false;

    private int Size => Math.Min(Inputs.Choice(0), Doc.CutSizes.Count - 1);

    public override string Hint => $"Sacar una talla: haz clic en la pieza; sale al lado una pieza suelta con la forma de la {Doc.CutSizes.Names[Size]}";

    protected override ICommand Make(PatternDocument doc, PieceEntity piece) => PieceMaking.SizeAsPiece(doc, piece.Id, Size);
}
