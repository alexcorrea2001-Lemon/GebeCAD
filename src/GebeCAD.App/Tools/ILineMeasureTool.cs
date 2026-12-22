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

    /// <summary>¿Se mide ahora desde el inicio? (lo elegido o, si no, el extremo más cercano al ratón).</summary>
    bool MeasuresFromStart { get; }

    /// <summary>Línea sobre la que está abierto el pop-up (para dibujar la flecha), o null.</summary>
    LineEntity? PopupLine { get; set; }

    /// <summary>¿El extremo más cercano a esta posición es el inicio de la línea?</summary>
    bool NearestIsStart(LineEntity line, Vec2 worldMm);

    /// <summary>¿La casilla de la herramienta significa «es un porcentaje»? (el pop-up muestra cm / % y el botón Mitad).</summary>
    bool OptionIsPercent => true;

    /// <summary>Rótulo de la elección Ini/Fin en el pop-up.</summary>
    string EndCaption => "Medir desde";
}

/// <summary>Lo que mide el ratón sobre una línea, para Ini, Fin y Dist (el largo entero) de la caja de datos.</summary>
internal static class LineLive
{
    public static double? Of(PatternDocument doc, LineEntity? line, bool fromStart, ToolInputs inputs, Vec2? mouse, GebeCAD.Core.Input.DataField field)
    {
        if (line is null || doc.FindLine(line.Id) is not { } l) return null;
        var poly = doc.LinePolyline(l);
        var length = Polyline.Length(poly);
        if (field == GebeCAD.Core.Input.DataField.Dist) return length;
        if (field is not (GebeCAD.Core.Input.DataField.Ini or GebeCAD.Core.Input.DataField.Fin)) return null;
        double value;
        if (!inputs.IsEmpty(0))
        {
            if (inputs.Option)
            {
                if (!inputs.TryGetNumber(0, _ => { }, out var percent)) return null;
                value = length * percent / 100;
            }
            else if (!inputs.TryGetMm(0, _ => { }, out value)) return null;
        }
        else if (mouse is { } m)
        {
            var along = Polyline.Closest(poly, m).Along;
            value = fromStart ? along : length - along;
        }
        else return null;
        return fromStart == (field == GebeCAD.Core.Input.DataField.Ini) ? value : GebeCAD.Core.Input.DataEntry.Other(value, length);
    }
}
