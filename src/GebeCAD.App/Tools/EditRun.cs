using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Ayudas comunes de las herramientas de Modificar: ejecutar, leer valores y vista previa.</summary>
internal static class EditRun
{
    /// <summary>Crea y ejecuta el comando. Muestra el error o el aviso del lote. True si fue bien.</summary>
    public static bool Run(Editor editor, Func<ICommand> make, Action<string> report, Action<string> note)
    {
        ICommand command;
        try
        {
            command = make();
        }
        catch (ArgumentException e)
        {
            report(e.Message);
            return false;
        }
        if (editor.TryExecute(command) is { } error)
        {
            report(error);
            return false;
        }
        if (NoteOf(command) is { } text) note(text);
        return true;
    }

    private static string? NoteOf(ICommand command) => command switch
    {
        ApplyEditCommand { Batch: { } b } => b.Note,
        SequenceCommand s => s.Steps.Select(NoteOf).FirstOrDefault(n => n is not null),
        _ => null,
    };

    /// <summary>Número entero de copias (vacío = 1).</summary>
    public static int Copies(ToolInputs inputs, int index)
    {
        if (inputs.IsEmpty(index)) return 1;
        var n = Number(inputs, index);
        return n is >= 1 and <= 100 && Math.Abs(n - Math.Round(n)) < 1e-9 ? (int)Math.Round(n)
            : throw new ArgumentException("El número de copias debe ser un número entero entre 1 y 100.");
    }

    /// <summary>Campo en cm como mm, o null si está vacío.</summary>
    public static double? OptionalMm(ToolInputs inputs, int index) => inputs.IsEmpty(index) ? null : Mm(inputs, index);

    /// <summary>Campo en cm como mm; si no es válido lanza ArgumentException con el mensaje para el usuario.</summary>
    public static double Mm(ToolInputs inputs, int index)
    {
        string? error = null;
        return inputs.TryGetMm(index, m => error = m, out var mm) ? mm : throw new ArgumentException(error);
    }

    /// <summary>Campo como número sin unidades (grados, porcentaje, mm…).</summary>
    public static double Number(ToolInputs inputs, int index)
    {
        string? error = null;
        return inputs.TryGetNumber(index, m => error = m, out var n) ? n : throw new ArgumentException(error);
    }
}

/// <summary>
/// Vista previa de una operación: la aplica a una copia del documento y guarda las líneas que cambian.
/// Solo se recalcula si cambia el documento o la clave (línea, lado, valores…), no en cada repintado.
/// </summary>
internal sealed class PreviewCache
{
    private PatternDocument? source;
    private int version;
    private string? key;
    private PatternDocument? copy;
    private LineEntity[] lines = [];

    public void Draw(DrawingContext dc, ViewTransform view, PatternDocument doc, string key, Func<PatternDocument, ICommand> make)
    {
        if (!ReferenceEquals(doc, source) || doc.Version != version || key != this.key)
        {
            source = doc;
            version = doc.Version;
            this.key = key;
            (copy, lines) = Build(doc, make);
        }
        if (copy is null) return;
        foreach (var l in lines) Preview.Polyline(dc, view, copy.LinePolyline(l), Preview.Pen);
    }

    public void Clear() => key = null;

    private static (PatternDocument?, LineEntity[]) Build(PatternDocument doc, Func<PatternDocument, ICommand> make)
    {
        try
        {
            var copy = doc.CloneForPreview();
            var command = make(copy);
            command.Do(copy);
            var ids = new HashSet<int>();
            Collect(command);
            return (copy, copy.Lines.Where(l => ids.Contains(l.Id)).ToArray());

            void Collect(ICommand one)
            {
            switch (one)
            {
                case SequenceCommand s:
                    foreach (var step in s.Steps) Collect(step);
                    break;
                case ApplyEditCommand { Batch: { } b }:
                    foreach (var l in b.ReplacedLines) ids.Add(l.Id);
                    foreach (var l in b.AddedLines) ids.Add(l.Id);
                    foreach (var l in copy.Lines)
                        if (l.PointIds.Any(b.MovedPoints.ContainsKey)) ids.Add(l.Id);
                    break;
                case AddGeometryCommand add:
                    foreach (var id in add.CreatedLineIds) ids.Add(id);
                    break;
            }
            }
        }
        catch (ArgumentException)
        {
            return (null, []);
        }
    }
}
