using Soldadura.Core.Modelo;

namespace Soldadura.Core.Herramientas;

/// <summary>
/// Cómo quedó la puesta actual frente a la comparada. Subio/Bajo se usan cuando no hay un sentido
/// que sea claramente «mejor».
/// </summary>
public enum Cambio { SinDato, Igual, Mejoro, Empeoro, Subio, Bajo }

/// <summary>Una magnitud comparada. Diferencia = actual − comparada.</summary>
public sealed record FilaComparacion(string Nombre, double? Actual, double? Otra, Cambio Cambio, bool EsFraccion = false)
{
    public double? Diferencia => Actual - Otra;
}

/// <summary>Comparación de dos puestas (solo informativa).</summary>
public static class ComparadorPuestas
{
    /// <summary>Diferencias menores a media milésima de mm son iguales (se muestran 3 decimales).</summary>
    private const double Igualdad = 0.0005;

    public static IReadOnlyList<FilaComparacion> Comparar(EstudioAnalizado actual, EstudioAnalizado otra)
    {
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(otra);
        var a = actual.Analisis;
        var b = otra.Analisis;
        var objetivo = actual.Estudio.ConstruirPerfil().GeometriaObjetivo;
        var filas = new List<FilaComparacion>();

        bool lineal = actual.Estudio.ConstruirPerfil().Tipo == TipoSoldadura.Lineal;
        if (lineal)
        {
            // La ordenada se mide desde el datum: subir o bajar no es en sí mejor ni peor.
            filas.Add(Neutra("Desplazamiento medio", a.Lineal?.Ordenada, b.Lineal?.Ordenada));
            filas.Add(MasCerca("Deriva (mm/mm)", a.Lineal?.Pendiente, b.Lineal?.Pendiente, 0));
        }
        else
        {
            filas.Add(MasCerca("Descentrado", a.Radial?.Ajuste.AmplitudDescentrado, b.Radial?.Ajuste.AmplitudDescentrado, 0));
            filas.Add(MasCerca("Runout", a.Radial?.Runout, b.Radial?.Runout, 0));
            filas.Add(Neutra("Fracción corregible", a.Radial?.FraccionCorregible, b.Radial?.FraccionCorregible, 0.005)
                with { EsFraccion = true });
        }

        filas.Add(MasCerca("Penetración media", a.Axial.EstadisticaProfundidad.Media,
            b.Axial.EstadisticaProfundidad.Media, objetivo.ProfundidadObjetivo));
        filas.Add(MasCerca("Penetración mínima", a.Axial.EstadisticaProfundidad.Min,
            b.Axial.EstadisticaProfundidad.Min, objetivo.ProfundidadObjetivo));
        filas.Add(objetivo.AnchoObjetivo is double ancho
            ? MasCerca("Ancho de cordón", a.EstadisticaAncho?.Media, b.EstadisticaAncho?.Media, ancho)
            : Neutra("Ancho de cordón", a.EstadisticaAncho?.Media, b.EstadisticaAncho?.Media));
        filas.Add(MasCerca("Exceso de cordón (peor corte)", a.Axial.EstadisticaExceso.Max, b.Axial.EstadisticaExceso.Max, 0));
        return filas;
    }

    public static Cambio CompararVeredicto(EstudioAnalizado actual, EstudioAnalizado otra)
    {
        // El enum va de mejor a peor: Pasa, Revisar, NoPasa.
        int d = actual.Normas.VeredictoGlobal.CompareTo(otra.Normas.VeredictoGlobal);
        return d == 0 ? Cambio.Igual : d < 0 ? Cambio.Mejoro : Cambio.Empeoro;
    }

    /// <summary>Mejora quien queda más cerca de <paramref name="ideal"/>.</summary>
    private static FilaComparacion MasCerca(string nombre, double? a, double? b, double ideal)
    {
        var cambio = Cambio.SinDato;
        if (a is double x && b is double y)
        {
            double d = Math.Abs(x - ideal) - Math.Abs(y - ideal);
            cambio = Math.Abs(d) < Igualdad ? Cambio.Igual : d < 0 ? Cambio.Mejoro : Cambio.Empeoro;
        }
        return new FilaComparacion(nombre, a, b, cambio);
    }

    private static FilaComparacion Neutra(string nombre, double? a, double? b, double igualdad = Igualdad)
    {
        var cambio = a is double x && b is double y
            ? Math.Abs(x - y) < igualdad ? Cambio.Igual : x > y ? Cambio.Subio : Cambio.Bajo
            : Cambio.SinDato;
        return new FilaComparacion(nombre, a, b, cambio);
    }
}
