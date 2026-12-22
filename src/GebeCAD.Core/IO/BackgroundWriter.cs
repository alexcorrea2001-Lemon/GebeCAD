namespace GebeCAD.Core.IO;

/// <summary>
/// Guarda en disco sin parar la ventana (0.37.2): los guardados van en orden, por detrás. Si uno se pide otra vez antes de hacerse, solo se hace
/// el último. Al cerrar, <see cref="Flush"/> espera a que terminen.
/// </summary>
public sealed class BackgroundWriter(Action<Exception> onError)
{
    private readonly object gate = new();
    private readonly List<(string Key, Action Write)> pending = [];
    private Task? worker;

    /// <summary>Apunta un guardado. <paramref name="write"/> se ejecuta en otro hilo: no puede tocar nada que se siga cambiando.</summary>
    public void Enqueue(string key, Action write)
    {
        lock (gate)
        {
            pending.RemoveAll(p => p.Key == key);
            pending.Add((key, write));
            worker ??= Task.Run(Drain);
        }
    }

    /// <summary>Quita lo apuntado con esa clave y espera a lo que se esté guardando ahora.</summary>
    public void Cancel(string key)
    {
        lock (gate) pending.RemoveAll(p => p.Key == key);
        Flush();
    }

    /// <summary>Espera a que esté todo guardado.</summary>
    public void Flush()
    {
        while (true)
        {
            Task? running;
            lock (gate) running = worker;
            if (running is null) return;
            running.Wait();
        }
    }

    private void Drain()
    {
        while (true)
        {
            Action write;
            lock (gate)
            {
                if (pending.Count == 0)
                {
                    worker = null;
                    return;
                }
                write = pending[0].Write;
                pending.RemoveAt(0);
            }
            try
            {
                write();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                onError(e);
            }
        }
    }
}
