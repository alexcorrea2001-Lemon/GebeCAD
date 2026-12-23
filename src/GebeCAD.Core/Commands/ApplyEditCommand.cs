using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Aplica un <see cref="EditBatch"/>: lo construye la primera vez (rehacer reutiliza los mismos ids),
/// lo valida entero antes de tocar el documento y se deshace dejando el documento exactamente como estaba.
/// </summary>
public sealed class ApplyEditCommand(string description, Func<PatternDocument, EditBatch> build) : ICommand
{
    private PatternDocument.State? before;

    public string Description => description;

    /// <summary>Cambios aplicados (tras el primer <see cref="Do"/>).</summary>
    public EditBatch? Batch { get; private set; }

    public void Do(PatternDocument doc)
    {
        Batch ??= build(doc);
        Validate(doc, Batch);
        before = doc.CaptureState();
        try
        {
            Apply(doc, Batch);
        }
        catch
        {
            doc.RestoreState(before);
            throw;
        }
    }

    public void Undo(PatternDocument doc) => doc.RestoreState(before!);

    private static void Apply(PatternDocument doc, EditBatch b)
    {
        foreach (var (id, position, grade) in b.AddedPoints)
            doc.InsertPoint(new PointEntity(id, $"P{id}", position) { Grade = grade });
        foreach (var (id, position) in b.MovedPoints) doc.SetPosition(id, position);
        foreach (var (id, grade) in b.Regraded) doc.PointOf(id).Grade = grade;
        doc.TurnAlterations(b.Turned);
        foreach (var l in b.ReplacedLines) doc.ReplaceLine(l);
        foreach (var l in b.AddedLines) doc.InsertLine(l);
        foreach (var id in b.RemovedLines) doc.RemoveLine(id);
        foreach (var p in b.ReplacedPieces) doc.ReplacePiece(p);
        foreach (var p in b.AddedPieces) doc.InsertPiece(p);
        foreach (var id in b.RemovedPieces) doc.RemovePiece(id);
        foreach (var id in b.RemovedPoints) doc.RemovePoint(id);
        foreach (var (id, m) in b.Shrinks) doc.SetShrink(id, m);
        foreach (var (id, m) in b.Poses) doc.SetPose(id, m);
        foreach (var (id, info) in b.PointInfos) doc.SetInfo(id, info);
        foreach (var (id, info) in b.PieceInfos) doc.SetInfo(id, info);
        foreach (var (id, fold) in b.Folds) doc.SetFold(id, fold);
    }

    private static void Validate(PatternDocument doc, EditBatch b)
    {
        const string invalid = "La operación no es válida.";
        var points = doc.Points.Select(p => p.Id).ToHashSet();
        foreach (var (id, position, _) in b.AddedPoints)
        {
            if (!position.IsWithinLimits) throw new ArgumentException("Hay coordenadas no válidas o demasiado lejos.");
            if (!points.Add(id)) throw new ArgumentException(invalid);
        }
        foreach (var (id, position) in b.MovedPoints)
        {
            if (!position.IsWithinLimits) throw new ArgumentException("Hay coordenadas no válidas o demasiado lejos.");
            if (!points.Contains(id)) throw new ArgumentException(invalid);
        }
        foreach (var id in b.Regraded.Keys) if (!points.Contains(id)) throw new ArgumentException(invalid);
        foreach (var id in b.RemovedPoints) if (!points.Remove(id)) throw new ArgumentException(invalid);

        var lines = doc.Lines.ToDictionary(l => l.Id);
        foreach (var l in b.ReplacedLines)
        {
            if (!lines.ContainsKey(l.Id)) throw new ArgumentException(invalid);
            lines[l.Id] = l;
        }
        foreach (var l in b.AddedLines)
            if (!lines.TryAdd(l.Id, l) || doc.FindPoint(l.Id) is not null || doc.FindPiece(l.Id) is not null)
                throw new ArgumentException(invalid);
        foreach (var id in b.RemovedLines) if (!lines.Remove(id)) throw new ArgumentException(invalid);
        foreach (var l in lines.Values)
        {
            if (LineEntity.ValidatePointCount(l.Kind, l.PointIds.Count) is { } error) throw new ArgumentException(error);
            if (l.PointIds.Any(id => !points.Contains(id))) throw new ArgumentException("Una línea usa un punto que no existe.");
            for (var i = 1; i < l.PointIds.Count; i++)
                if (l.PointIds[i] == l.PointIds[i - 1]) throw new ArgumentException("Una línea no puede pasar dos veces seguidas por el mismo punto.");
        }
        foreach (var id in b.RemovedPoints)
            if (lines.Values.Any(l => l.Uses(id))) throw new ArgumentException("No se puede borrar un punto que usa una línea.");

        var pieces = doc.Pieces.ToDictionary(p => p.Id);
        foreach (var p in b.ReplacedPieces)
        {
            if (!pieces.ContainsKey(p.Id)) throw new ArgumentException(invalid);
            pieces[p.Id] = p;
        }
        foreach (var id in b.RemovedPieces) if (!pieces.Remove(id)) throw new ArgumentException(invalid);
        foreach (var p in b.AddedPieces)
            if (!pieces.TryAdd(p.Id, p) || lines.ContainsKey(p.Id) || points.Contains(p.Id)) throw new ArgumentException(invalid);
        foreach (var p in pieces.Values)
        {
            if (p.Edges.Any(e => !lines.ContainsKey(e.LineId)) || p.Internals.Any(i => !lines.ContainsKey(i.LineId)))
                throw new ArgumentException($"La pieza «{p.Name}» se quedaría sin una de sus líneas.");
            if (p.Internals.Select(i => i.LineId).Distinct().Count() != p.Internals.Count || p.Internals.Any(i => p.UsesLine(i.LineId)))
                throw new ArgumentException($"En la pieza «{p.Name}» una línea interna está repetida o también es del contorno.");
        }
    }
}
