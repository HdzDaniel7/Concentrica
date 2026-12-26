using Soldadura.Core.Analisis;

namespace Soldadura.Core.Herramientas;

/// <summary>Capacidad de un proceso. Cp y Cpk son null cuando no se pueden calcular.</summary>
public sealed record ResultadoCapacidad(
    int N, double? Media, double? Sigma, double? Cp, double? Cpk, string Clasificacion, string Explicacion)
{
    /// <summary>Con menos de 30 datos el índice es poco fiable.</summary>
    public bool Orientativo => N < CapacidadProceso.MuestrasFiables;
}

/// <summary>Índices Cp / Cpk con sigma muestral.</summary>
public static class CapacidadProceso
{
    public const int MuestrasFiables = 30;

    /// <param name="minimo">Límite inferior; null si no hay.</param>
    /// <param name="maximo">Límite superior; null si no hay.</param>
    public static ResultadoCapacidad Calcular(IReadOnlyList<double> valores, double? minimo, double? maximo)
    {
        ArgumentNullException.ThrowIfNull(valores);
        int n = valores.Count;
        var est = Estadistica.Resumir(valores);
        double? media = n > 0 ? est.Media : null;
        double? sigma = n > 1 ? est.Sigma : null;

        ResultadoCapacidad Sin(string porque) => new(n, media, sigma, null, null, "", porque);

        if (n < 2) return Sin("Se necesitan al menos 2 mediciones de penetración.");
        if (minimo is null && maximo is null)
            return Sin("No hay límites: activa la profundidad mínima o la máxima en Preparar.");
        if (minimo is double a && maximo is double b && b <= a)
            return Sin("La profundidad máxima debe ser mayor que la mínima.");
        if (est.Sigma < 1e-9)
            return Sin("Todas las mediciones son iguales (sigma 0): el índice no se puede calcular.");

        double tres = 3 * est.Sigma;
        double? cp = (maximo - minimo) / (2 * tres);
        double cpk = Math.Min(
            maximo is double s ? (s - est.Media) / tres : double.MaxValue,
            minimo is double i ? (est.Media - i) / tres : double.MaxValue);

        // Se clasifica con los mismos 2 decimales que se muestran.
        cpk = Math.Round(cpk, 2);
        string clase = cpk < 1 ? "No capaz" : cpk < 1.33 ? "Justo" : "Capaz";
        string explicacion = cpk < 1
            ? "La variación no cabe con holgura dentro de los límites: es de esperar piezas fuera."
            : cpk < 1.33
                ? "Cabe dentro de los límites, pero con poco margen."
                : "Cabe dentro de los límites con buen margen.";
        if (cp is null)
            explicacion += " Con un solo límite no existe Cp; se usa Cpk hacia ese lado.";

        return new ResultadoCapacidad(n, media, sigma, cp, cpk, clase, explicacion);
    }
}
