using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Nombres de línea (0.30): ponerlos, y copiarlos de una línea a otra o de un contorno a otro.</summary>
public static class LineNames
{
    private static ApplyEditCommand Put(IReadOnlyDictionary<int, string?> names, string description) => new(description, d =>
    {
        var batch = new EditBatch();
        foreach (var (id, name) in names) batch.ReplacedLines.Add(d.LineOf(id).WithName(name));
        return batch;
    });

    /// <summary>Pone el nombre (vacío = lo quita).</summary>
    public static ApplyEditCommand Set(PatternDocument doc, int lineId, string? name)
    {
        if (LineEntity.ValidateName(name) is { } error) throw new ArgumentException(error);
        var clean = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (doc.LineOf(lineId).Name == clean) throw new ArgumentException(clean is null ? "Esa línea no tiene nombre." : "La línea ya se llama así.");
        return Put(new Dictionary<int, string?> { [lineId] = clean }, "Nombre de línea");
    }

    public static ApplyEditCommand Copy(PatternDocument doc, int fromLineId, int toLineId)
    {
        if (doc.LineOf(fromLineId).Name is not { } name) throw new ArgumentException("Esa línea no tiene nombre que copiar.");
        return Set(doc, toLineId, name);
    }

    /// <summary>
    /// Copia los nombres de todo el contorno: la línea de inicio de una pieza con la de la otra y las demás en orden, dando la
    /// vuelta en el mismo sentido.
    /// </summary>
    public static ApplyEditCommand CopyContour(PatternDocument doc, int fromPieceId, int fromStartLineId, int toPieceId, int toStartLineId)
    {
        if (fromPieceId == toPieceId) throw new ArgumentException("Elige otra pieza a la que copiar los nombres.");
        var (from, to) = (Around(doc, fromPieceId, fromStartLineId), Around(doc, toPieceId, toStartLineId));
        if (from.Length != to.Length)
            throw new ArgumentException($"Una pieza tiene {from.Length} líneas en el contorno y la otra {to.Length}: tienen que ser las mismas. Copia los nombres de uno en uno.");
        if (from.All(id => doc.LineOf(id).Name is null)) throw new ArgumentException("Las líneas de esa pieza no tienen nombre.");
        return Put(to.Select((id, i) => (id, doc.LineOf(from[i]).Name)).ToDictionary(x => x.id, x => x.Name), "Copiar nombres de línea");
    }

    /// <summary>Líneas del contorno desde esa, siempre en sentido antihorario.</summary>
    private static int[] Around(PatternDocument doc, int pieceId, int startLineId)
    {
        var piece = doc.PieceOf(pieceId);
        var ids = piece.Edges.Select(e => e.LineId).ToList();
        if (Geometry.Polygon.SignedArea(doc.PieceSewLine(piece)) < 0) ids.Reverse();
        var k = ids.IndexOf(startLineId);
        if (k < 0) throw new ArgumentException("Haz clic en una línea del contorno de la pieza.");
        return [.. ids.Skip(k), .. ids.Take(k)];
    }
}
