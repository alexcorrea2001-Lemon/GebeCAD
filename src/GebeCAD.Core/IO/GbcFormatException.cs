namespace GebeCAD.Core.IO;

/// <summary>El archivo no es un proyecto GEBECAD válido. El mensaje está pensado para el usuario.</summary>
public sealed class GbcFormatException(string message, Exception? inner = null) : Exception(message, inner);
