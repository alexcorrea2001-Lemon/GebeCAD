namespace GebeCAD.Core.Construction;

/// <summary>Al unir dos piezas (0.54), qué pasa con el escalado de la que se mueve.</summary>
public enum JoinGrading
{
    /// <summary>Cada talla va a su sitio, como si se unieran una a una: la unión casa en todas.</summary>
    SizeBySize,

    /// <summary>Sus reglas giran con ella y nada más: sigue escalando desde el hilo que traía.</summary>
    Turned,

    /// <summary>Los mismos números, contados desde el hilo de la pieza quieta.</summary>
    OtherGrain,
}

/// <summary>Qué escalado se queda en las puntas de la unión, donde las dos piezas pasan a compartir los puntos.</summary>
public enum JoinRule
{
    /// <summary>El de la pieza que no se mueve.</summary>
    Still,

    /// <summary>El de la que se mueve.</summary>
    Moved,

    Average,

    /// <summary>Ninguno: ahí no crece.</summary>
    None,
}

/// <summary>Opciones al unir piezas. Los dos sitios que casan van en mm desde el principio de cada línea; sin ellos, casan por una punta.</summary>
public sealed record JoinOptions(JoinGrading Grading = JoinGrading.SizeBySize, JoinRule Rule = JoinRule.Still, double? FirstAlongMm = null, double? SecondAlongMm = null);
