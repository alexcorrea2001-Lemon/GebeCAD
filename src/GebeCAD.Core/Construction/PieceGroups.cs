using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>0.48: grupos de piezas que se mueven, giran y voltean juntas.</summary>
public static class PieceGroups
{
    /// <summary>Junta esas piezas en un grupo. Sin nombre, «Grupo 1», «Grupo 2»… Una pieza está solo en un grupo: sale del que tuviera.</summary>
    public static ICommand Make(PatternDocument doc, string? name, IReadOnlyList<int> pieceIds)
    {
        int[] ids = [.. pieceIds.Distinct().Select(id => doc.PieceOf(id).Id).Order()];
        if (ids.Length < 2) throw new ArgumentException("Un grupo necesita al menos dos piezas.");
        var others = doc.Groups.Select(g => g with { Pieces = [.. g.Pieces.Except(ids)] }).Where(g => g.Pieces.Count > 1).ToArray();
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) name = Enumerable.Range(1, 1000).Select(n => $"Grupo {n}").First(n => others.All(g => g.Name != n));
        if (name.Length > PieceGroup.MaxName) throw new ArgumentException($"El nombre puede tener como mucho {PieceGroup.MaxName} letras.");
        if (others.Any(g => string.Equals(g.Name, name, StringComparison.CurrentCultureIgnoreCase))) throw new ArgumentException($"Ya hay un grupo «{name}».");
        return new SetGroupsCommand("Agrupar piezas", [.. others, new PieceGroup(name, ids)]);
    }

    public static ICommand Remove(PatternDocument doc, string name) => doc.Groups.Any(g => g.Name == name)
        ? new SetGroupsCommand("Deshacer grupo", [.. doc.Groups.Where(g => g.Name != name)]) : throw new ArgumentException("No hay ningún grupo con ese nombre.");

    /// <summary>Esas piezas y las que van con ellas.</summary>
    public static IReadOnlyList<int> WithMates(PatternDocument doc, IEnumerable<int> pieceIds) =>
        [.. pieceIds.SelectMany(id => doc.GroupOf(id)?.Pieces ?? [id]).Distinct()];

    /// <summary>Lo que ese paso mueve, gira o voltea la pieza lo hacen también las de su grupo, como si fueran una sola.</summary>
    public static ICommand Together(PatternDocument doc, int pieceId, ICommand own)
    {
        int[] mates = [.. (doc.GroupOf(pieceId)?.Pieces ?? []).Where(id => id != pieceId)];
        if (mates.Length == 0) return own;
        var start = doc.PoseOf(pieceId);
        return new SequenceCommand(own.Description, [_ => own, .. mates.Select<int, Func<PatternDocument, ICommand>>(id => d =>
        {
            var m = start.Inverse().Then(d.PoseOf(pieceId));
            return PieceMoves.Transform(own.Description, id, _ => new PieceMoves.Affine(m.A, m.B, m.C, m.D, m.T));
        })]);
    }
}
