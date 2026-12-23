using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Envuelve un comando (0.49) y cuida de las piezas simétricas: si la línea del lomo cambia de número, la busca; si el cambio tuerce el lomo o pasa el
/// contorno al otro lado, no se hace y dice por qué. Así nunca sale media pieza sin que se vea.
/// </summary>
public sealed class KeepMirror(ICommand inner) : ICommand
{
    private readonly List<(int PieceId, SeamStyle Style)> before = [];

    public ICommand Inner => inner;

    /// <summary>Piezas que se han quedado sin su lomo con este cambio: ya no son simétricas.</summary>
    public IReadOnlyList<string> Lost { get; private set; } = [];

    public string Description => inner.Description;

    public void Do(PatternDocument doc)
    {
        var was = doc.Pieces.Where(doc.IsMirrored).Select(p => (p.Id, Line: p.MirrorLineId, Axis: doc.MirrorAxis(p), Fine: doc.MirrorProblem(p) is null)).ToArray();
        inner.Do(doc);
        before.Clear();
        var lost = new List<string>();
        Lost = lost;
        if (was.Length == 0) return;
        foreach (var piece in doc.Pieces.Where(p => p.Style.MirrorLineId != 0 && p.MirrorLineId == 0).ToArray())
        {
            var axis = was.Where(w => w.Line == piece.Style.MirrorLineId).Select(w => w.Axis).FirstOrDefault();
            var found = axis is not { } a ? 0
                : piece.Edges.Select(e => e.LineId).Where(id => doc.RunsAlong(id, a.A, a.B)).OrderByDescending(id => doc.LineLength(doc.LineOf(id))).FirstOrDefault();
            before.Add((piece.Id, piece.Style));
            if (found == 0 && was.Any(w => w.Id == piece.Id)) lost.Add(piece.Name);
            doc.ReplacePiece(piece.WithStyle(piece.Style with { MirrorLineId = found, OneSide = found == 0 ? [] : piece.Style.OneSide }));
        }
        foreach (var w in was.Where(w => w.Fine))
            if (doc.FindPiece(w.Id) is { } piece && doc.MirrorProblem(piece) is { } problem)
            {
                Undo(doc);
                throw new ArgumentException(problem + " Para cambiar solo un lado, sácala entera antes con «Pieza simétrica».");
            }
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var (id, style) in before)
            if (doc.FindPiece(id) is { } piece) doc.ReplacePiece(piece.WithStyle(style));
        inner.Undo(doc);
    }
}
