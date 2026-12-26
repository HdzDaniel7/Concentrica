using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;
using Soldadura.Core.Normas;

namespace Soldadura.Core.Herramientas;

/// <summary>Un estudio con su análisis y veredicto, calculados como en la pantalla de resultados.</summary>
public sealed record EstudioAnalizado(Estudio Estudio, ResultadoAnalisis Analisis, ResultadoNormas Normas)
{
    /// <summary>
    /// Analiza un estudio guardado. Quita de él los cortes sin ninguna medida (modifica la lista
    /// recibida, no el archivo). null si no queda ningún corte.
    /// </summary>
    public static EstudioAnalizado? Calcular(Estudio estudio)
    {
        ArgumentNullException.ThrowIfNull(estudio);
        estudio.Muestras.RemoveAll(m => m.DistanciaBordeCercano == 0 && m.DistanciaBordeLejano == 0 && m.Profundidad == 0);
        if (estudio.Muestras.Count == 0) return null;

        var perfil = estudio.ConstruirPerfil();
        var analisis = MotorAnalisis.Analizar(estudio, perfil);
        var spec = estudio.Especificaciones;
        var normas = MotorNormas.Evaluar(ReglasDeEspecificaciones.Construir(spec), spec.Nivel,
            perfil.GeometriaObjetivo, analisis, analisis.CalidadGlobal, estudio.Muestras);
        return new EstudioAnalizado(estudio, analisis, normas);
    }
}
