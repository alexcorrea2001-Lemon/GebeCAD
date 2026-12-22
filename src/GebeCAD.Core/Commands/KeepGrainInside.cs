using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Envuelve un comando: si al hacerlo la línea de hilo de una pieza queda fuera de ella (estaba dentro y el comando
/// no la tocó, como al mover o alargar líneas del contorno), la vuelve a meter dentro con el mismo ángulo.
/// Se deshace con el comando.
/// </summary>
public sealed class KeepGrainInside(ICommand inner) : ICommand
{
    private readonly List<(int PieceId, Vec2 Start, Vec2 End)> moved = [];

    public ICommand Inner => inner;

    public string Description => inner.Description;

    public void Do(PatternDocument doc)
    {
        // Solo se miran las piezas cuyo contorno cambia de verdad (0.37.2): mirarlas todas era casi todo lo que tardaba un cambio.
        var before = doc.Pieces.ToDictionary(p => p.Id, p => (Sew: SewOf(doc, p), Start: p.GrainStart, End: p.GrainEnd));
        inner.Do(doc);
        moved.Clear();
        foreach (var piece in doc.Pieces.ToArray())
        {
            if (!before.TryGetValue(piece.Id, out var old) || old.Start != piece.GrainStart || old.End != piece.GrainEnd) continue;
            if (old.Sew is not { } sew || ReferenceEquals(sew, SewOf(doc, piece)) || !SegmentInside(sew, old.Start, old.End)) continue;
            if (IsInside(doc, piece) || Fit(doc, piece) is not { } fit) continue;
            moved.Add((piece.Id, piece.GrainStart, piece.GrainEnd));
            doc.ReplacePiece(piece.WithGrain(fit.Start, fit.End));
        }
    }

    public void Undo(PatternDocument doc)
    {
        for (var i = moved.Count - 1; i >= 0; i--)
            if (doc.FindPiece(moved[i].PieceId) is { } p) doc.ReplacePiece(p.WithGrain(moved[i].Start, moved[i].End));
        inner.Undo(doc);
    }

    /// <summary>¿La línea de hilo está entera dentro de la pieza?</summary>
    public static bool IsInside(PatternDocument doc, PieceEntity piece) =>
        SewOf(doc, piece) is { } sew && SegmentInside(sew, piece.GrainStart, piece.GrainEnd);

    private static IReadOnlyList<Vec2>? SewOf(PatternDocument doc, PieceEntity piece)
    {
        try
        {
            return doc.PieceSewLine(piece);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// El hilo con el mismo ángulo, centrado en la pieza; si no cabe entero, más corto (hasta el 10 %).
    /// Null si no hay sitio.
    /// </summary>
    public static (Vec2 Start, Vec2 End)? Fit(PatternDocument doc, PieceEntity piece)
    {
        IReadOnlyList<Vec2> sew;
        try
        {
            sew = doc.PieceSewLine(piece);
        }
        catch (ArgumentException)
        {
            return null;
        }
        var d = piece.GrainEnd - piece.GrainStart;
        var length = d.Length;
        if (length < 1e-9 || sew.Count < 3) return null;
        var u = d * (1 / length);
        var box = new Vec2((sew.Min(p => p.X) + sew.Max(p => p.X)) / 2, (sew.Min(p => p.Y) + sew.Max(p => p.Y)) / 2);
        foreach (var c in new[] { Polygon.Centroid(sew), box })
        {
            if (!c.IsFinite || !Polygon.Contains(sew, c)) continue;
            for (var k = 10; k >= 1; k--)
            {
                var half = u * (length * k / 10 / 2);
                if (SegmentInside(sew, c - half, c + half)) return (c - half, c + half);
            }
        }
        return null;
    }

    private static bool SegmentInside(IReadOnlyList<Vec2> sew, Vec2 a, Vec2 b)
    {
        const int samples = 20;
        for (var i = 0; i <= samples; i++)
            if (!Polygon.Contains(sew, a + (b - a) * ((double)i / samples))) return false;
        return true;
    }
}
