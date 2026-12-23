using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// 0.48: qué se ve y qué se deja tocar (en AccuMark, «Current Pieces» y «Hide/Ignore Lines»). Es solo de la pantalla: no se guarda en el
/// archivo, no se deshace y no cambia la marcada, la orden ni lo que se imprime.
/// </summary>
public sealed partial class PatternDocument
{
    private HashSet<int> focus = [];
    private bool othersHidden;
    private HashSet<int> hiddenLines = [];
    private (int Version, IReadOnlySet<int> Lines, IReadOnlySet<int> Points)? untouchable;

    /// <summary>Ha cambiado lo que se ve, no el patrón: no hay nada que guardar ni que deshacer.</summary>
    public event Action? ViewChange;

    private void ViewChanged()
    {
        // Las copias de cada talla llevan lo que se ve.
        sizeCopies.Clear();
        Version++;
        ViewChange?.Invoke();
    }

    /// <summary>Piezas en las que se trabaja; vacío, todas.</summary>
    public IReadOnlyList<int> FocusPieces => focus.Count == 0 ? [] : [.. focus.Where(id => FindPiece(id) is not null && !IsStored(id)).Order()];

    /// <summary>¿Las demás no se ven? Si no, se ven en claro y no se dejan tocar.</summary>
    public bool OthersHidden => othersHidden && FocusPieces.Count > 0;

    public bool IsOutOfFocus(int pieceId) => focus.Count > 0 && FocusPieces is { Count: > 0 } now && !now.Contains(pieceId);

    /// <summary>Trabajar solo en esas piezas (ninguna = en todas); <paramref name="hideOthers"/>: que las demás ni se vean.</summary>
    public void FocusOn(IReadOnlyCollection<int> pieceIds, bool hideOthers)
    {
        (focus, othersHidden) = ([.. pieceIds.Where(id => FindPiece(id) is not null)], hideOthers);
        ViewChanged();
    }

    /// <summary>Piezas que se ven en la mesa.</summary>
    public IEnumerable<PieceEntity> PiecesShown => OthersHidden ? PiecesOnTable.Where(p => !IsOutOfFocus(p.Id)) : PiecesOnTable;

    /// <summary>Piezas de la mesa que se dejan tocar.</summary>
    public IEnumerable<PieceEntity> PiecesInUse => focus.Count == 0 ? PiecesOnTable : PiecesOnTable.Where(p => !IsOutOfFocus(p.Id));

    /// <summary>Líneas ocultas a mano.</summary>
    public IReadOnlyList<int> HiddenLines => hiddenLines.Count == 0 ? [] : [.. hiddenLines.Where(id => FindLine(id) is not null).Order()];

    /// <summary>Oculta esas líneas además de las que ya lo están. De cada pieza queda a la vista al menos una línea del contorno.</summary>
    public void HideLines(IEnumerable<int> lineIds)
    {
        var all = hiddenLines.Union(lineIds.Where(id => FindLine(id) is not null)).ToHashSet();
        if (pieces.FirstOrDefault(p => p.Edges.All(e => all.Contains(e.LineId))) is { } whole)
            throw new ArgumentException($"De «{whole.Name}» tiene que quedar a la vista al menos una línea del contorno. Para no ver la pieza, usa «Ver solo estas» con las demás.");
        hiddenLines = all;
        ViewChanged();
    }

    public void ShowHiddenLines()
    {
        hiddenLines = [];
        ViewChanged();
    }

    /// <summary>Líneas y puntos que no se dejan tocar: los que no se ven y los que solo son de piezas en las que no se está trabajando.</summary>
    public (IReadOnlySet<int> Lines, IReadOnlySet<int> Points) UntouchableGeometry()
    {
        if (untouchable is { } u && u.Version == Version) return (u.Lines, u.Points);
        var (lines, points) = focus.Count == 0 ? HiddenGeometry() : Only(p => storedPieces.Contains(p.Id) || IsOutOfFocus(p.Id));
        untouchable = (Version, lines, points);
        return (lines, points);
    }

    /// <summary>Lo que solo es de esas piezas (las líneas que también usa otra se quedan), y las líneas ocultas a mano.</summary>
    private (IReadOnlySet<int> Lines, IReadOnlySet<int> Points) Only(Func<PieceEntity, bool> away)
    {
        var lines = new HashSet<int>(HiddenLines);
        var points = new HashSet<int>();
        static IEnumerable<int> Own(PieceEntity p) => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId));
        var gone = pieces.Where(away).ToArray();
        if (gone.Length > 0)
        {
            var kept = pieces.Except(gone).SelectMany(Own).ToHashSet();
            lines.UnionWith(gone.SelectMany(Own).Where(id => !kept.Contains(id)));
        }
        if (lines.Count > 0)
        {
            var shown = this.lines.Where(l => !lines.Contains(l.Id)).SelectMany(l => l.PointIds).ToHashSet();
            points.UnionWith(lines.Select(FindLine).OfType<LineEntity>().SelectMany(l => l.PointIds).Where(id => !shown.Contains(id)));
        }
        foreach (var p in gone) points.UnionWith(MarksOf(p));
        return (lines, points);
    }

    /// <summary>Una pieza que se acaba de hacer se ve, aunque se esté trabajando solo en otras.</summary>
    private void SeeNew(int pieceId)
    {
        if (focus.Count > 0) focus.Add(pieceId);
    }

    // ---------- Grupos y cómo estaban (0.48) ----------

    private PieceGroup[] groups = [];

    /// <summary>Grupos de piezas, con las que siguen estando. Con menos de dos no hay grupo.</summary>
    public IReadOnlyList<PieceGroup> Groups => groups.Length == 0 ? []
        : [.. groups.Select(g => g with { Pieces = [.. g.Pieces.Where(id => FindPiece(id) is not null)] }).Where(g => g.Pieces.Count > 1)];

    public PieceGroup? GroupOf(int pieceId) => Groups.FirstOrDefault(g => g.Pieces.Contains(pieceId));

    internal IReadOnlyList<PieceGroup> AllGroups => groups;

    internal void SetGroups(IReadOnlyList<PieceGroup> all)
    {
        groups = [.. all];
        Version++;
    }

    private System.Collections.Immutable.ImmutableDictionary<int, PieceSnapshot> snapshots = System.Collections.Immutable.ImmutableDictionary<int, PieceSnapshot>.Empty;

    /// <summary>Cómo estaba la pieza cuando se guardó para comparar, o null.</summary>
    public PieceSnapshot? SnapshotOf(int pieceId) => FindPiece(pieceId) is null ? null : snapshots.GetValueOrDefault(pieceId);

    internal void SetSnapshot(int pieceId, PieceSnapshot? snapshot)
    {
        snapshots = snapshot is null ? snapshots.Remove(pieceId) : snapshots.SetItem(pieceId, snapshot);
        Version++;
    }
}
