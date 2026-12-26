namespace Soldadura.Core.Modelo;

/// <summary>
/// Nombres de los ejes del robot y giro del marco analítico (marca 0°) al marco físico del robot.
/// </summary>
public sealed record EjesRobot
{
    public string NombreX { get; init; } = "X";

    public string NombreY { get; init; } = "Y";

    public string NombreZ { get; init; } = "Z";

    /// <summary>Ángulo horario (visto desde arriba) del eje X del robot respecto a la marca de 0°.</summary>
    public double AnguloGrados { get; init; }

    /// <summary>Rota el vector de ajuste (X, Y) del análisis a los ejes del robot.</summary>
    public (double X, double Y) AEjesRobot(double ajusteX, double ajusteY)
    {
        double rad = AnguloGrados * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        return (ajusteX * cos + ajusteY * sin, -ajusteX * sin + ajusteY * cos);
    }
}
