using System.Globalization;

namespace Soldadura.App.ViewModels;

/// <summary>Una fila pegada desde el portapapeles.</summary>
public sealed record FilaPegada(double Angulo, double Cercano, double Lejano, double Profundidad, double? Exceso);

/// <summary>Lógica de captura sin interfaz: reparto de ángulos y lectura de texto pegado.</summary>
public static class LogicaMuestras
{
    /// <summary>Punto medio del mayor hueco angular (0 si no hay ángulos).</summary>
    public static double SiguienteAngulo(IEnumerable<double> angulos)
    {
        var a = angulos.Select(Normalizar).Distinct().Order().ToList();
        if (a.Count == 0) return 0;

        double mejorInicio = a[0], mejorHueco = -1;
        for (int i = 0; i < a.Count; i++)
        {
            double siguiente = i + 1 < a.Count ? a[i + 1] : a[0] + 360;
            double hueco = siguiente - a[i];
            if (hueco > mejorHueco + 1e-9) { mejorHueco = hueco; mejorInicio = a[i]; }
        }
        return Math.Round(Normalizar(mejorInicio + mejorHueco / 2), 3);
    }

    /// <summary>Soldadura lineal: última posición + el paso anterior (o +10).</summary>
    public static double SiguientePosicion(IReadOnlyList<double> posiciones)
    {
        if (posiciones.Count == 0) return 0;
        double paso = posiciones.Count >= 2 ? posiciones[^1] - posiciones[^2] : 10;
        if (Math.Abs(paso) < 1e-9) paso = 10;
        return posiciones[^1] + paso;
    }

    public static double Normalizar(double grados)
    {
        double r = grados % 360;
        if (r < 0) r += 360;
        return r >= 360 - 1e-9 ? 0 : r;
    }

    /// <summary>Número con coma o punto decimal; rechaza NaN e infinito.</summary>
    public static bool TryNumero(string texto, out double valor) =>
        double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor)
        && double.IsFinite(valor);

    /// <summary>
    /// Filas separadas por tabulador o punto y coma: ángulo, cercano, lejano, profundidad y
    /// exceso (opcional). Devuelve además los números de línea omitidos.
    /// </summary>
    public static (IReadOnlyList<FilaPegada> Filas, IReadOnlyList<int> Omitidas) LeerTexto(string texto)
    {
        var filas = new List<FilaPegada>();
        var omitidas = new List<int>();
        var lineas = texto.Replace("\r", "").Split('\n');

        for (int i = 0; i < lineas.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lineas[i])) continue;

            var celdas = lineas[i].Split('\t', ';').Select(c => c.Trim()).ToList();
            while (celdas.Count > 0 && celdas[^1].Length == 0) celdas.RemoveAt(celdas.Count - 1);

            var numeros = new double[celdas.Count];
            bool valida = celdas.Count is 4 or 5;
            for (int j = 0; valida && j < celdas.Count; j++)
                valida = TryNumero(celdas[j], out numeros[j]);

            if (!valida) { omitidas.Add(i + 1); continue; }
            filas.Add(new FilaPegada(numeros[0], numeros[1], numeros[2], numeros[3],
                celdas.Count == 5 ? numeros[4] : null));
        }
        return (filas, omitidas);
    }
}
