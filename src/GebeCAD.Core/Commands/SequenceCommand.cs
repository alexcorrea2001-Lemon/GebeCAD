using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Varios comandos seguidos que se hacen y deshacen como uno solo. Cada paso se crea con el documento
/// ya cambiado por los anteriores (la primera vez; al rehacer se reutilizan). Si uno falla, se
/// deshacen los ya hechos y el documento queda como estaba.
/// </summary>
public sealed class SequenceCommand(string description, params Func<PatternDocument, ICommand>[] steps) : ICommand
{
    private readonly List<ICommand> created = [];

    /// <summary>Cada paso, con sus piquetes en su sitio: un paso puede partir una línea y el siguiente cambiarla.</summary>
    private readonly List<ICommand> kept = [];

    public string Description => description;

    public IReadOnlyList<ICommand> Steps => created;

    public void Do(PatternDocument doc)
    {
        var done = new List<ICommand>();
        try
        {
            for (var i = 0; i < steps.Length; i++)
            {
                if (created.Count <= i)
                {
                    created.Add(steps[i](doc));
                    kept.Add(KeepNotches.Around(created[i]));
                }
                kept[i].Do(doc);
                done.Add(kept[i]);
            }
        }
        catch
        {
            for (var i = done.Count - 1; i >= 0; i--) done[i].Undo(doc);
            if (done.Count < steps.Length)
            {
                created.RemoveRange(done.Count, created.Count - done.Count);
                kept.RemoveRange(done.Count, kept.Count - done.Count);
            }
            throw;
        }
    }

    public void Undo(PatternDocument doc)
    {
        for (var i = created.Count - 1; i >= 0; i--) kept[i].Undo(doc);
    }
}
