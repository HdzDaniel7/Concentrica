using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;

namespace Soldadura.Core.Herramientas;

/// <summary>Valores ESTIMADOS (no medidos) en un ángulo o posición. null = no se puede estimar.</summary>
public sealed record Estimacion(double AnguloOPosicion, double? PosicionCentral, double? Profundidad, bool Extrapolado);

/// <summary>Estima entre cortes a partir del ajuste del análisis (circular) o de una regresión (lineal).</summary>
public sealed class EstimadorEntreCortes
{
    private readonly bool _circular;
    private readonly AjusteArmonico? _posicion;
    private readonly AjusteArmonico? _profundidad;
    private readonly (double Pendiente, double Ordenada)? _linealPosicion;
    private readonly (double Pendiente, double Ordenada)? _linealProfundidad;

    public double DesdeMedido { get; }
    public double HastaMedido { get; }
    public string AvisoPosicion { get; } = "";
    public string AvisoProfundidad { get; } = "";

    /// <param name="analizado">Estudio ya sin cortes vacíos.</param>
    public EstimadorEntreCortes(EstudioAnalizado analizado)
    {
        ArgumentNullException.ThrowIfNull(analizado);
        var muestras = analizado.Estudio.Muestras;
        var analisis = analizado.Analisis;
        var x = muestras.Select(m => m.AnguloOPosicion).ToList();
        var profundidades = muestras.Select(m => m.Profundidad).ToList();
        _circular = analizado.Estudio.ConstruirPerfil().Tipo == TipoSoldadura.Circular;
        DesdeMedido = x.Count > 0 ? x.Min() : 0;
        HastaMedido = x.Count > 0 ? x.Max() : 0;

        if (_circular)
        {
            _posicion = analisis.Radial?.Ajuste;
            // Mismo 1er armónico que Axial.Cabeceo, con el término constante del ajuste: con cortes
            // repartidos de forma desigual la media simple quedaría sesgada.
            if (analisis.Axial.Cabeceo is not null)
                _profundidad = AjustadorArmonico.Ajustar(x, profundidades, 1);
            else
                AvisoProfundidad = "La penetración necesita al menos 3 cortes en ángulos distintos.";
            if (_posicion is null)
                AvisoPosicion = analisis.CentradoNoResuelto
                    ? "La posición necesita al menos 3 cortes en ángulos distintos."
                    : "El modelo de referencia no tiene datum: no hay posición del cordón.";
        }
        else if (AjustadorArmonico.ContarPosicionesDistintas(x) >= 2)
        {
            if (analisis.Lineal is { } l) _linealPosicion = (l.Pendiente, l.Ordenada);
            else AvisoPosicion = "El modelo de referencia no tiene datum: no hay posición del cordón.";
            _linealProfundidad = Estadistica.RegresionLineal(x, profundidades);
        }
        else
        {
            AvisoPosicion = AvisoProfundidad = "Se necesitan al menos 2 posiciones distintas a lo largo del cordón.";
        }
    }

    public bool HayDatos => _posicion is not null || _profundidad is not null
        || _linealPosicion is not null || _linealProfundidad is not null;

    public Estimacion Estimar(double anguloOPosicion)
    {
        if (_circular)
        {
            double rad = anguloOPosicion * Math.PI / 180;
            return new Estimacion(anguloOPosicion, _posicion?.Evaluar(rad), _profundidad?.Evaluar(rad), false);
        }

        double? Recta((double Pendiente, double Ordenada)? r) => r is { } v ? v.Pendiente * anguloOPosicion + v.Ordenada : null;
        bool fuera = anguloOPosicion < DesdeMedido - AjustadorArmonico.ToleranciaPosicion
                     || anguloOPosicion > HastaMedido + AjustadorArmonico.ToleranciaPosicion;
        return new Estimacion(anguloOPosicion, Recta(_linealPosicion), Recta(_linealProfundidad), fuera);
    }

    /// <summary>Circular: cada 15°. Lineal: 11 puntos repartidos en el tramo medido.</summary>
    public IReadOnlyList<Estimacion> Lista() => _circular
        ? Enumerable.Range(0, 24).Select(i => Estimar(i * 15.0)).ToList()
        : Enumerable.Range(0, 11).Select(i => Estimar(DesdeMedido + (HastaMedido - DesdeMedido) * i / 10.0)).ToList();
}
