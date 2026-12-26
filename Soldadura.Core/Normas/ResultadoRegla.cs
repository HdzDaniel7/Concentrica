namespace Soldadura.Core.Normas;

/// <summary>Resultado de evaluar una <see cref="ReglaNorma"/> contra el análisis de un estudio.</summary>
public sealed class ResultadoRegla
{
    public ResultadoRegla(
        ReglaNorma regla, double valorEvaluado, double limite, Veredicto veredicto, double holgura)
    {
        Regla = regla;
        ValorEvaluado = valorEvaluado;
        Limite = limite;
        Veredicto = veredicto;
        Holgura = holgura;
    }

    public ReglaNorma Regla { get; }

    /// <summary>Valor que se comparó (medida cruda o desviación respecto al objetivo, mm).</summary>
    public double ValorEvaluado { get; }

    /// <summary>Límite calculado para el espesor del estudio (mm).</summary>
    public double Limite { get; }

    public Veredicto Veredicto { get; }

    /// <summary>
    /// Holgura con signo respecto al límite (mm): positiva = del lado seguro.
    /// Maximo ⇒ límite − valor; Minimo ⇒ valor − límite.
    /// </summary>
    public double Holgura { get; }

    /// <summary>
    /// Severidad normalizada (&gt;1 indica violación) para ordenar qué criterio está más
    /// comprometido. Ver <see cref="CalcularSeveridad"/>.
    /// </summary>
    public double Severidad => CalcularSeveridad(ValorEvaluado, Limite, Regla.TipoLimite);

    /// <summary>
    /// Maximo ⇒ valor / límite; Minimo ⇒ límite / valor. Nunca devuelve NaN: los casos sin
    /// cociente finito valen 0 o +∞.
    /// </summary>
    public static double CalcularSeveridad(double valor, double limite, TipoLimite tipo)
    {
        if (double.IsNaN(valor) || double.IsNaN(limite)) return double.PositiveInfinity;
        if (tipo == TipoLimite.Minimo)
            return valor <= 0 ? double.PositiveInfinity : limite / valor;
        if (limite == 0)
            return valor <= 0 ? 0 : double.PositiveInfinity;
        return valor / limite;
    }
}
