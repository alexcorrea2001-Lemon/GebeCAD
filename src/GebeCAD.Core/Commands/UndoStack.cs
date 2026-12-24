using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

public sealed class UndoStack(PatternDocument document)
{
    private readonly List<ICommand> done = [];
    private readonly Stack<ICommand> undone = new();
    // Posición de la pila en el último guardado; -1 si ya no se puede alcanzar.
    private int savedAt;

    public PatternDocument Document { get; } = document;

    public bool CanUndo => done.Count > 0;
    public bool CanRedo => undone.Count > 0;
    public bool IsDirty => savedAt != done.Count;

    /// <summary>Cuántas operaciones hay hechas (para volver a este punto si algo sale mal a medias).</summary>
    public int Depth => done.Count;

    public string? UndoDescription => CanUndo ? done[^1].Description : null;
    public string? RedoDescription => CanRedo ? undone.Peek().Description : null;

    public event Action? StateChanged;

    /// <summary>Piezas que con el último cambio han dejado de ser simétricas (0.49), para avisar.</summary>
    public event Action<IReadOnlyList<string>>? MirrorLost;

    public void Execute(ICommand command)
    {
        // Los piquetes se quedan en su sitio y el hilo no se queda fuera de su pieza al cambiar el contorno.
        var mirror = new KeepMirror(KeepNotches.Around(command));
        command = new StampPieces(new KeepGradeAxis(new KeepGrainInside(mirror)));
        command.Do(Document);
        if (savedAt > done.Count) savedAt = -1;
        done.Add(command);
        undone.Clear();
        Notify();
        if (mirror.Lost.Count > 0) MirrorLost?.Invoke(mirror.Lost);
    }

    public void Undo()
    {
        if (!CanUndo) return;
        var c = done[^1];
        c.Undo(Document);
        done.RemoveAt(done.Count - 1);
        undone.Push(c);
        Notify();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        var c = undone.Peek();
        c.Do(Document);
        undone.Pop();
        done.Add(c);
        Notify();
    }

    public void MarkSaved()
    {
        savedAt = done.Count;
        StateChanged?.Invoke();
    }

    private void Notify()
    {
        Document.RefreshCrossNotches();
        Document.RaiseChanged();
        StateChanged?.Invoke();
    }
}
