using MathNet.Numerics.LinearAlgebra;

namespace Soldadura.Core.Analisis;

/// <summary>
/// Ajuste de Fourier por mínimos cuadrados de una serie angular muestreada (uniforme o no,
/// con huecos). Modelo: valor(θ) = r0 + Σ_{k=1..K} [A_k·cos(kθ) + B_k·sin(kθ)].
/// </summary>
public static class AjustadorArmonico
{
    /// <summary>Tolerancia (grados o mm) para considerar que dos ángulos/posiciones son el mismo.</summary>
    public const double ToleranciaPosicion = 1e-6;

    /// <summary>
    /// Cuenta los ángulos DISTINTOS (módulo 360°). Cortes repetidos en el mismo ángulo no aportan
    /// resolución angular.
    /// </summary>
    public static int ContarAngulosDistintos(IReadOnlyList<double> angulosGrados)
    {
        var normalizados = angulosGrados.Select(a => ((a % 360.0) + 360.0) % 360.0).ToList();
        int distintos = ContarPosicionesDistintas(normalizados);
        // 0° y 359.9999999° son el mismo corte.
        if (distintos > 1 && normalizados.Min() + 360.0 - normalizados.Max() <= ToleranciaPosicion)
            distintos--;
        return distintos;
    }

    /// <summary>Cuenta las posiciones distintas a lo largo de un trayecto (sin módulo).</summary>
    public static int ContarPosicionesDistintas(IReadOnlyList<double> posiciones)
    {
        if (posiciones.Count == 0) return 0;
        var orden = posiciones.OrderBy(p => p).ToList();
        int distintas = 1;
        for (int i = 1; i < orden.Count; i++)
            if (orden[i] - orden[i - 1] > ToleranciaPosicion) distintas++;
        return distintas;
    }

    /// <summary>Máximo armónico resoluble: (ángulos distintos − 1) / 2.</summary>
    public static int OrdenResoluble(IReadOnlyList<double> angulosGrados) =>
        Math.Max(0, (ContarAngulosDistintos(angulosGrados) - 1) / 2);

    /// <summary>
    /// Ajusta hasta <paramref name="armonicoMaximo"/> armónicos a los pares (ángulo, valor).
    /// Los ángulos se reciben en GRADOS. K se recorta para no superar la resolución de los datos.
    /// </summary>
    public static AjusteArmonico Ajustar(
        IReadOnlyList<double> angulosGrados,
        IReadOnlyList<double> valores,
        int armonicoMaximo)
    {
        if (angulosGrados.Count != valores.Count)
            throw new ArgumentException("ángulos y valores deben tener la misma longitud.");
        int n = valores.Count;
        if (n == 0)
            return new AjusteArmonico(0, Array.Empty<Armonico>());

        // Para resolver K armónicos se requieren ≥ 2K+1 datos. Se recorta K en consecuencia.
        int k = Math.Max(0, armonicoMaximo);
        k = Math.Min(k, OrdenResoluble(angulosGrados));

        if (k == 0)
            return new AjusteArmonico(valores.Average(), Array.Empty<Armonico>());

        int columnas = 1 + 2 * k; // [1, cos(θ), sin(θ), cos(2θ), sin(2θ), …]
        var diseño = Matrix<double>.Build.Dense(n, columnas);
        var y = Vector<double>.Build.Dense(n);

        for (int i = 0; i < n; i++)
        {
            double theta = angulosGrados[i] * Math.PI / 180.0;
            diseño[i, 0] = 1.0;
            for (int orden = 1; orden <= k; orden++)
            {
                diseño[i, 2 * orden - 1] = Math.Cos(orden * theta);
                diseño[i, 2 * orden] = Math.Sin(orden * theta);
            }
            y[i] = valores[i];
        }

        // Solución por mínimos cuadrados (QR), robusta para muestreo no uniforme.
        Vector<double> coef = diseño.Solve(y);

        var armonicos = new List<Armonico>(k);
        for (int orden = 1; orden <= k; orden++)
            armonicos.Add(new Armonico(orden, coef[2 * orden - 1], coef[2 * orden]));

        return new AjusteArmonico(coef[0], armonicos);
    }
}
