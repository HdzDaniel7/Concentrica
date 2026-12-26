using Soldadura.Core.Modelo;

namespace Soldadura.Core.Analisis;

/// <summary>
/// Un eje del robot tal como se le presenta al usuario. <paramref name="Valor"/> null significa
/// «no aplica» y <paramref name="Detalle"/> explica por qué.
/// </summary>
public sealed record EjeRecomendado(double? Valor, string Detalle);

/// <summary>
/// Decide qué se puede recomendar. La usan la pantalla y el PDF para que digan lo mismo.
/// </summary>
/// <param name="Motivo">Por qué no hay ajuste fino en X/Y; vacío si se permite.</param>
public sealed record AjusteRecomendado(string Motivo, EjeRecomendado X, EjeRecomendado Y, string MotivoZ)
{
    public const string DetalleLineal = "medido desde el datum (posición objetivo 0)";

    public bool LateralPermitido => Motivo.Length == 0;

    public static AjusteRecomendado Evaluar(
        ResultadoAnalisis a, ModeloReferencia? modelo, bool circular, bool tieneMarcaCero, EjesRobot? ejes)
    {
        ArgumentNullException.ThrowIfNull(a);

        bool indicativa = a.CalidadGlobal == CalidadMedicion.Indicativa;
        bool conDatum = ModelosReferencia.TieneDatumExterno(modelo ?? ModeloReferencia.DatumPlanoExterno);

        string motivo =
            !conDatum ? "Centrado: no aplica, el modelo «solo geometría del cordón» no tiene datum externo."
            : indicativa ? "Hay cortes de calidad indicativa: no se recomienda ajuste fino."
            : a.CentradoNoResuelto ? "Centrado no resuelto: se necesitan al menos 3 ángulos distintos."
            : circular && !tieneMarcaCero ? "Sin marca de 0°: la dirección del descentrado no es válida para los ejes del robot."
            : a.Radial is { } r && r.FraccionCorregible < MotorAnalisis.UmbralCorregible
                ? "Predomina el error mecánico (ovalidad o vibración): un offset del robot no lo corrige."
                : "";

        string motivoZ = indicativa ? "Hay cortes de calidad indicativa: no se recomienda ajuste fino." : "";

        // Único punto donde el vector del análisis se lleva a los ejes físicos del robot.
        var (x, y) = (ejes ?? new EjesRobot()).AEjesRobot(a.Recomendacion.AjusteX, a.Recomendacion.AjusteY);

        if (motivo.Length > 0)
            return new(motivo, new(null, motivo), new(null, motivo), motivoZ);

        string detalle = circular ? "" : DetalleLineal;
        var ejeX = !circular && Math.Abs(x) < 1e-9
            ? new EjeRecomendado(null, "En soldadura lineal solo se corrige el desplazamiento lateral.")
            : new EjeRecomendado(x, detalle);
        return new(motivo, ejeX, new(y, detalle), motivoZ);
    }
}
