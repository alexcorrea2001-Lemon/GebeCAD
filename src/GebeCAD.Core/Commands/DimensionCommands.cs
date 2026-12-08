using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Base de los cambios en las cotas: guarda la lista de antes para deshacer.</summary>
public abstract class DimensionsCommand : ICommand
{
    private IReadOnlyList<Dimension>? before;

    public abstract string Description { get; }

    protected abstract IReadOnlyList<Dimension> Change(PatternDocument doc);

    public void Do(PatternDocument doc)
    {
        var after = Change(doc);
        before = doc.Dimensions;
        doc.SetDimensions(after);
    }

    public void Undo(PatternDocument doc) => doc.SetDimensions(before!);
}

/// <summary>Deja una cota dibujada.</summary>
public sealed class AddDimensionCommand(Dimension dimension) : DimensionsCommand
{
    public override string Description => "Cota";

    protected override IReadOnlyList<Dimension> Change(PatternDocument doc)
    {
        var (s, e, _) = doc.DimensionEnds(dimension);
        if (!s.IsWithinLimits || !e.IsWithinLimits || s.DistanceTo(e) <= 1e-6)
            throw new ArgumentException("La cota necesita dos sitios distintos.");
        return [.. doc.Dimensions, dimension];
    }
}

/// <summary>Quita una cota.</summary>
public sealed class RemoveDimensionCommand(int index) : DimensionsCommand
{
    public override string Description => "Quitar cota";

    protected override IReadOnlyList<Dimension> Change(PatternDocument doc)
    {
        if (index < 0 || index >= doc.Dimensions.Count) throw new ArgumentException("Esa cota ya no existe.");
        return doc.Dimensions.Where((_, i) => i != index).ToArray();
    }
}

/// <summary>Quita las cotas elegidas (por su posición en la lista).</summary>
public sealed class RemoveDimensionsCommand(IReadOnlyCollection<int> indices) : DimensionsCommand
{
    private readonly HashSet<int> chosen = [.. indices];

    public override string Description => "Quitar cotas";

    protected override IReadOnlyList<Dimension> Change(PatternDocument doc)
    {
        if (chosen.Count == 0 || chosen.Any(i => i < 0 || i >= doc.Dimensions.Count)) throw new ArgumentException("Elige las cotas que quieres quitar.");
        return doc.Dimensions.Where((_, i) => !chosen.Contains(i)).ToArray();
    }
}

/// <summary>Borra todas las cotas.</summary>
public sealed class ClearDimensionsCommand : DimensionsCommand
{
    public override string Description => "Borrar cotas";

    protected override IReadOnlyList<Dimension> Change(PatternDocument doc)
    {
        if (doc.Dimensions.Count == 0) throw new ArgumentException("No hay cotas que borrar.");
        return [];
    }
}
