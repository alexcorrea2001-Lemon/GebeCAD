using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Commands;

/// <summary>Cambia la tabla de medidas de la prenda (0.47).</summary>
public sealed class SetMeasuresCommand(IReadOnlyList<GarmentMeasure> measures, string description = "Medidas de la prenda") : ICommand
{
    private readonly GarmentMeasure[] now = [.. measures.Select(m => m with { Name = m.Name.Trim() })];
    private IReadOnlyList<GarmentMeasure> before = [];

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        if (MeasureTable.Validate(now) is { } error) throw new ArgumentException(error);
        before = doc.Measures;
        doc.SetMeasures(now);
    }

    public void Undo(PatternDocument doc) => doc.SetMeasures(before);
}
