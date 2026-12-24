using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Texto por una línea (0.54: «Annotation on Line»): las letras siguen el contorno o una línea de dentro, y se mueven con ella.</summary>
internal sealed class TextOnLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<IReadOnlyList<string>> phrases) : StepTool(editor, view, report, note)
{
    private const int What = 0, Phrase = 1, Text = 2, Height = 3;

    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= new("Texto por una línea", ("Qué se hace", "0"), ("Frase", "0"), ("Texto ({pieza}, {talla} y {corte} se rellenan solos)", "COSTURA"), ("Alto de las letras (cm)", "0,8"))
    {
        TextFields = [Text],
        Map = [null, null, null, (DataField.Dist, "alto de las letras")],
        Choices = [(What, () => ["Poner un texto", "Quitar el de una línea"]), (Phrase, () => ["Escribirlo aquí", .. phrases()])],
        ShowIf = [(Phrase, x => x.Choice(What) == 0), (Text, x => x.Choice(What) == 0 && x.Choice(Phrase) == 0), (Height, x => x.Choice(What) == 0)],
        OptionTexts = ["Por el otro lado de la línea"],
        ShowOptionIf = [(0, x => x.Choice(What) == 0)],
    };

    public override bool HasPopup => false;

    private bool Removing => Inputs.Choice(What) == 1;

    private string Words => Inputs.Choice(Phrase) is > 0 and var k && k <= phrases().Count ? phrases()[k - 1] : Inputs.Values[Text];

    public override string Hint => Removing
        ? "Texto por una línea: haz clic en la línea del texto que quieres quitar"
        : "Texto por una línea: haz clic en el sitio de la línea donde va el centro del texto";

    protected override bool IsDrawn => !Removing && Under(MouseScreen, Mouse) is not null;

    /// <summary>La línea bajo el ratón, su pieza y a qué parte de ella (de 0 a 1).</summary>
    private (PieceEntity Piece, LineEntity Line, double At)? Under(Vec2 screenPx, Vec2 worldMm)
    {
        if (Editor.HitLine(screenPx, View, 8) is not { } line) return null;
        var owners = Doc.PiecesInUse.Where(p => p.UsesLine(line.Id) || p.UsesInternal(line.Id)).ToArray();
        if (owners.Length == 0) return null;
        var poly = Doc.LinePolyline(line);
        return (owners.FirstOrDefault(p => p.Id == Editor.SelectedPieceId) ?? owners[0], line, Polyline.Closest(poly, worldMm).Along / Math.Max(Polyline.Length(poly), 1e-9));
    }

    private LineText New(LineEntity line, double at) => new(line.Id, Words, EditRun.Mm(Inputs, Height), at, Inputs.Option);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(screenPx, worldMm) is not { } hit)
        {
            Say("Haz clic en una línea de una pieza.");
            return;
        }
        ICommand Make() => Removing ? LineTexts.Remove(Doc, hit.Piece.Id, hit.Line.Id, hit.At) : LineTexts.Add(Doc, hit.Piece.Id, New(hit.Line, hit.At));
        if (Run(Make)) Editor.SelectPiece(hit.Piece.Id);
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Under(MouseScreen, Mouse) is not { } hit) return;
        Glow(dc, v, hit.Line.Id);
        if (Removing) return;
        try
        {
            Draw(dc, v, Doc, hit.Piece, New(hit.Line, hit.At), Preview.Pen.Brush, Preview.PixelsPerDip);
        }
        catch (ArgumentException)
        {
            // El alto todavía no es un número.
        }
    }

    private static readonly Typeface Letters = new("Segoe UI");

    /// <summary>Dibuja el texto letra a letra. Cada una ocupa lo suyo: una «i», menos que una «M».</summary>
    internal static void Draw(DrawingContext dc, ViewTransform v, PatternDocument doc, PieceEntity piece, LineText text, Brush brush, double dpi)
    {
        var size = text.HeightMm * v.PixelsPerMm;
        if (size < 3) return;
        var words = doc.AnnotationText(piece, new Annotation(default, text.Text, text.HeightMm, 0));
        // El alto de una mayúscula es 0,7 del tamaño de la letra: así mide lo que se ha escrito.
        var made = words.Select(c => new FormattedText(c.ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Letters, Math.Min(size / 0.7, 2000), brush, dpi)).ToArray();
        var places = LineTexts.Place(doc, piece, text, [.. made.Select(m => (m.WidthIncludingTrailingWhitespace + size * 0.06) / v.PixelsPerMm)]);
        for (var i = 0; i < places.Count; i++)
        {
            var at = v.WorldToScreen(places[i].At);
            dc.PushTransform(new RotateTransform(-places[i].AngleDeg, at.X, at.Y));
            // Centrada por su mayúscula, no por la caja entera de la letra.
            dc.DrawText(made[i], new Point(at.X - made[i].Width / 2, at.Y + size / 2 - made[i].Baseline));
            dc.Pop();
        }
    }
}
