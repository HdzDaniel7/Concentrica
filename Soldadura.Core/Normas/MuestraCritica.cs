namespace Soldadura.Core.Normas;

/// <summary>
/// La muestra cuya medida está más comprometida respecto a la tolerancia de la norma.
/// Sustituye, cuando hay norma cargada, a la normalización por σ de <c>ResultadoAnalisis.PuntoMasSensible</c>.
/// </summary>
public sealed class MuestraCritica
{
    public MuestraCritica(
        int numeroMuestra, double anguloOPosicion, MedidaEvaluada medida,
        double valor, double objetivo, double limite,
        ReferenciaLimite referencia = ReferenciaLimite.DesviacionDeObjetivo,
        TipoLimite tipoLimite = TipoLimite.Maximo)
    {
        Referencia = referencia;
        TipoLimite = tipoLimite;
        NumeroMuestra = numeroMuestra;
        AnguloOPosicion = anguloOPosicion;
        Medida = medida;
        Valor = valor;
        Objetivo = objetivo;
        Limite = limite;
    }

    public int NumeroMuestra { get; }

    public double AnguloOPosicion { get; }

    public MedidaEvaluada Medida { get; }

    /// <summary>Valor medido en esa muestra (mm).</summary>
    public double Valor { get; }

    /// <summary>Si el límite aplica al valor absoluto o a la desviación respecto al objetivo.</summary>
    public ReferenciaLimite Referencia { get; }

    public TipoLimite TipoLimite { get; }

    /// <summary>Objetivo de la medida (mm). En límites absolutos coincide con <see cref="Limite"/>.</summary>
    public double Objetivo { get; }

    /// <summary>Tolerancia aplicable (límite de la regla para el espesor del estudio, mm).</summary>
    public double Limite { get; }

    /// <summary>Desviación absoluta respecto al objetivo (mm).</summary>
    public double Desviacion => Math.Abs(Valor - Objetivo);

    /// <summary>
    /// Severidad normalizada a la tolerancia: |Valor − Objetivo| / Límite en desviaciones;
    /// en límites absolutos, Valor / Límite (máximo) o Límite / Valor (mínimo). &gt;1 = fuera.
    /// </summary>
    public double Severidad => Referencia == ReferenciaLimite.DesviacionDeObjetivo
        ? ResultadoRegla.CalcularSeveridad(Desviacion, Limite, TipoLimite.Maximo)
        : ResultadoRegla.CalcularSeveridad(Valor, Limite, TipoLimite);
}
