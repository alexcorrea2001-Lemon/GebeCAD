using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App.Tools;

/// <summary>
/// Herramienta que mide a lo largo de una línea (Punto en línea; más adelante Cortar línea, piquetes…).
/// El pop-up de valores exactos le añade Ini/Fin, valor o % y la flecha de dirección.
/// </summary>
internal interface ILineMeasureTool : ITool
{
    /// <summary>Línea bajo el cursor, o null.</summary>
    LineEntity? LineAt(Vec2 screenPx);

    /// <summary>Extremo desde el que se mide: true = inicio, false = fin, null = el más cercano al clic.</summary>
    bool? FromStartOverride { get; set; }

    /// <summary>Línea sobre la que está abierto el pop-up (para dibujar la flecha), o null.</summary>
    LineEntity? PopupLine { get; set; }

    /// <summary>¿El extremo más cercano a esta posición es el inicio de la línea?</summary>
    bool NearestIsStart(LineEntity line, Vec2 worldMm);

    /// <summary>¿La casilla de la herramienta significa «es un porcentaje»? (el pop-up muestra cm / % y el botón Mitad).</summary>
    bool OptionIsPercent => true;

    /// <summary>Rótulo de la elección Ini/Fin en el pop-up.</summary>
    string EndCaption => "Medir desde";
}
