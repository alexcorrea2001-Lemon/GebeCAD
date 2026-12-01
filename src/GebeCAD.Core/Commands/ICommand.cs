using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Operación reversible. <see cref="Do"/> debe validar antes de modificar nada:
/// si lanza una excepción, el documento queda sin cambios.
/// </summary>
public interface ICommand
{
    string Description { get; }
    void Do(PatternDocument doc);
    void Undo(PatternDocument doc);
}
