using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;

namespace Soldadura.Core.Normas;

/// <summary>
/// Evalúa el resultado de un análisis contra una norma declarativa y emite veredictos
/// pasa/revisar/no-pasa por regla y un veredicto global.
/// </summary>
public static class MotorNormas
{
    /// <param name="muestras">
    /// Opcional. Si se pasan, se calcula la muestra individual más comprometida respecto a la
    /// tolerancia (normalización por-muestra, no por σ).
    /// </param>
    public static ResultadoNormas Evaluar(
        Norma norma,
        NivelNorma nivel,
        GeometriaObjetivo geometria,
        ResultadoAnalisis analisis,
        CalidadMedicion calidadGlobal,
        IReadOnlyList<Muestra>? muestras = null)
    {
        ArgumentNullException.ThrowIfNull(norma);
        ArgumentNullException.ThrowIfNull(geometria);
        ArgumentNullException.ThrowIfNull(analisis);

        var resultados = new List<ResultadoRegla>();
        var noEvaluadas = new List<ReglaNorma>();

        foreach (var regla in norma.Reglas.Where(r => r.Nivel == nivel))
        {
            if (!TryMedida(regla.Medida, analisis, out double valor))
            {
                noEvaluadas.Add(regla); // medida no disponible (p. ej. descentrado en lineal)
                continue;
            }

            double comparand;
            if (regla.Referencia == ReferenciaLimite.DesviacionDeObjetivo)
            {
                if (!TryObjetivo(regla.Medida, geometria, out double objetivo))
                {
                    noEvaluadas.Add(regla); // objetivo no definido (p. ej. AnchoObjetivo nulo)
                    continue;
                }
                comparand = Math.Abs(valor - objetivo);
            }
            else
            {
                comparand = valor;
            }

            double limite = regla.Limite.Evaluar(geometria.Espesor);
            var (veredicto, holgura) = Clasificar(regla, comparand, limite);

            // Calidad indicativa: no se concede aprobación firme (sección 7).
            if (calidadGlobal == CalidadMedicion.Indicativa && veredicto == Veredicto.Pasa)
                veredicto = Veredicto.Revisar;

            resultados.Add(new ResultadoRegla(regla, comparand, limite, veredicto, holgura));
        }

        // Sin ningún criterio evaluado no hay nada que aprobar.
        var global = resultados.Count == 0
            ? Veredicto.Revisar
            : resultados.Max(r => r.Veredicto);
        if (analisis.CentradoNoResuelto && global == Veredicto.Pasa)
            global = Veredicto.Revisar;

        var muestraCritica = muestras is null
            ? null
            : MuestraMasComprometida(norma, nivel, geometria, muestras);

        return new ResultadoNormas(
            norma.Id, norma.Edicion, norma.Verificada, global, resultados, muestraCritica, noEvaluadas);
    }

    /// <summary>
    /// Veredicto de un corte con las reglas que se pueden evaluar corte a corte (penetración,
    /// ancho y exceso). null si ninguna aplica. Calidad indicativa degrada Pasa a Revisar.
    /// </summary>
    public static Veredicto? EvaluarCorte(Norma norma, NivelNorma nivel, GeometriaObjetivo geometria, Muestra muestra)
    {
        ArgumentNullException.ThrowIfNull(norma);
        ArgumentNullException.ThrowIfNull(geometria);
        ArgumentNullException.ThrowIfNull(muestra);

        Veredicto? peor = null;
        foreach (var regla in norma.Reglas.Where(r => r.Nivel == nivel))
        {
            if (LectorPorCorte(regla.Medida) is not { } leer) continue;
            double valor = leer(muestra);
            if (regla.Referencia == ReferenciaLimite.DesviacionDeObjetivo)
            {
                if (!TryObjetivo(regla.Medida, geometria, out double objetivo)) continue;
                valor = Math.Abs(valor - objetivo);
            }
            var (veredicto, _) = Clasificar(regla, valor, regla.Limite.Evaluar(geometria.Espesor));
            if (muestra.CalidadMedicion == CalidadMedicion.Indicativa && veredicto == Veredicto.Pasa)
                veredicto = Veredicto.Revisar;
            if (peor is null || veredicto > peor) peor = veredicto;
        }
        return peor;
    }

    private static Func<Muestra, double>? LectorPorCorte(MedidaEvaluada medida) => medida switch
    {
        MedidaEvaluada.Profundidad or MedidaEvaluada.ProfundidadMinima
            or MedidaEvaluada.ProfundidadMaxima => m => m.Profundidad,
        MedidaEvaluada.AnchoCordon => m => m.AnchoCordon,
        MedidaEvaluada.ExcesoCordon => m => m.ExcesoCordon,
        _ => null // descentrado / runout son del estudio completo
    };

    /// <summary>
    /// Recorre las muestras y devuelve la de mayor severidad entre las reglas que se pueden
    /// evaluar corte a corte (penetración, penetración mínima/máxima, ancho y exceso de cordón).
    /// </summary>
    private static MuestraCritica? MuestraMasComprometida(
        Norma norma, NivelNorma nivel, GeometriaObjetivo geometria, IReadOnlyList<Muestra> muestras)
    {
        MuestraCritica? mejor = null;

        foreach (var regla in norma.Reglas.Where(r => r.Nivel == nivel))
        {
            if (LectorPorCorte(regla.Medida) is not { } leer) continue;

            double limite = regla.Limite.Evaluar(geometria.Espesor);
            double objetivo = limite;
            if (regla.Referencia == ReferenciaLimite.DesviacionDeObjetivo
                && !TryObjetivo(regla.Medida, geometria, out objetivo))
                continue;

            foreach (var m in muestras)
            {
                var candidata = new MuestraCritica(
                    m.NumeroMuestra, m.AnguloOPosicion, regla.Medida, leer(m), objetivo, limite,
                    regla.Referencia, regla.TipoLimite);
                if (mejor is null || candidata.Severidad > mejor.Severidad)
                    mejor = candidata;
            }
        }

        return mejor;
    }

    private static (Veredicto, double) Clasificar(ReglaNorma regla, double comparand, double limite)
    {
        double margen = regla.MargenRevision;
        if (regla.TipoLimite == TipoLimite.Maximo)
        {
            double holgura = limite - comparand;
            if (comparand <= limite - margen) return (Veredicto.Pasa, holgura);
            if (comparand <= limite + margen) return (Veredicto.Revisar, holgura);
            return (Veredicto.NoPasa, holgura);
        }
        else
        {
            double holgura = comparand - limite;
            if (comparand >= limite + margen) return (Veredicto.Pasa, holgura);
            if (comparand >= limite - margen) return (Veredicto.Revisar, holgura);
            return (Veredicto.NoPasa, holgura);
        }
    }

    private static bool TryMedida(MedidaEvaluada medida, ResultadoAnalisis a, out double valor)
    {
        switch (medida)
        {
            case MedidaEvaluada.Profundidad:
                valor = a.Axial.EstadisticaProfundidad.Media;
                return true;
            case MedidaEvaluada.ProfundidadMinima:
                valor = a.Axial.EstadisticaProfundidad.Min;
                return true;
            case MedidaEvaluada.ProfundidadMaxima:
                valor = a.Axial.EstadisticaProfundidad.Max;
                return true;
            case MedidaEvaluada.AnchoCordon:
                if (a.Radial is not null) { valor = a.Radial.EstadisticaAncho.Media; return true; }
                if (a.Lineal is not null) { valor = a.Lineal.EstadisticaAncho.Media; return true; }
                // El ancho no depende del ángulo: se evalúa aunque el centrado no se resuelva.
                if (a.CentradoNoResuelto && a.EstadisticaAncho is { } ancho) { valor = ancho.Media; return true; }
                break;
            case MedidaEvaluada.Descentrado:
                if (a.Radial is not null) { valor = a.Radial.Ajuste.AmplitudDescentrado; return true; }
                break;
            case MedidaEvaluada.Runout:
                if (a.Radial is not null) { valor = a.Radial.Runout; return true; }
                break;
            case MedidaEvaluada.ExcesoCordon:
                // Peor corte (más fiel a ISO): cualquier muestra que supere el límite reprueba.
                valor = a.Axial.EstadisticaExceso.Max;
                return true;
        }
        valor = 0;
        return false;
    }

    private static bool TryObjetivo(MedidaEvaluada medida, GeometriaObjetivo g, out double objetivo)
    {
        switch (medida)
        {
            case MedidaEvaluada.Profundidad:
            case MedidaEvaluada.ProfundidadMinima:
            case MedidaEvaluada.ProfundidadMaxima:
                objetivo = g.ProfundidadObjetivo;
                return true;
            case MedidaEvaluada.AnchoCordon:
                if (g.AnchoObjetivo is double a) { objetivo = a; return true; }
                break;
            case MedidaEvaluada.Descentrado:
            case MedidaEvaluada.Runout:
                // El objetivo es cero (perfectamente centrado): la desviación coincide con el valor.
                objetivo = 0;
                return true;
        }
        objetivo = 0;
        return false;
    }
}
