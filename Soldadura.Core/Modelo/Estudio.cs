using System.Globalization;
using System.Text.Json.Serialization;

namespace Soldadura.Core.Modelo;

/// <summary>
/// Un estudio = una puesta de soldadura sobre una pieza, con sus muestras.
/// Identidad = IdPieza + NumeroPuesta + Fecha.
/// </summary>
public sealed class Estudio
{
    /// <summary>Identificador de la pieza física (puede repetirse entre estudios).</summary>
    public string IdPieza { get; set; } = "";

    /// <summary>Distingue cada puesta/corrida de soldadura sobre la misma pieza.</summary>
    public int NumeroPuesta { get; set; }

    public DateTime Fecha { get; set; } = DateTime.Now;

    /// <summary>Carpeta del estudio en disco (ruta).</summary>
    public string Carpeta { get; set; } = "";

    /// <summary>Nombre del perfil usado (referencia; los perfiles se guardan aparte).</summary>
    public string PerfilNombre { get; set; } = "";

    /// <summary>Zona física por defecto; las muestras la heredan si no la sobrescriben.</summary>
    public string? ZonaPieza { get; set; }

    /// <summary>Geometría objetivo usada en este estudio (snapshot; trazabilidad).</summary>
    public GeometriaObjetivo? Objetivo { get; set; }

    /// <summary>Tolerancias de aceptación aplicadas en este estudio (snapshot; trazabilidad).</summary>
    public Especificaciones Especificaciones { get; set; } = new();

    public List<Muestra> Muestras { get; set; } = new();

    // ── Snapshot del perfil usado (null en estudios guardados por versiones anteriores) ──
    public TipoSoldadura? Tipo { get; set; }

    public ModeloReferencia? ModeloReferencia { get; set; }

    public bool? TieneMarcaCero { get; set; }

    public EjesRobot? Ejes { get; set; }

    public double? CoefFocoZ { get; set; }

    /// <summary>
    /// Ajuste del robot efectivamente aplicado para esta puesta (snapshot; trazabilidad).
    /// Permite cerrar el lazo: aprender CoefFocoZ comparando Z aplicado vs profundidad obtenida
    /// a lo largo de las puestas. null si el técnico no lo registró.
    /// </summary>
    public AjusteAplicado? AjusteAplicado { get; set; }

    /// <summary>Nombre de carpeta sugerido: Puesta&lt;n&gt;_AAAA-MM-DD.</summary>
    [JsonIgnore]
    public string NombreCarpetaSugerido =>
        string.Create(CultureInfo.InvariantCulture, $"Puesta{NumeroPuesta}_{Fecha:yyyy-MM-dd}");

    /// <summary>
    /// Arma el perfil para <c>MotorAnalisis</c> a partir del snapshot guardado, con los valores por
    /// defecto de la captura para lo que no esté registrado.
    /// </summary>
    public PerfilSoldadura ConstruirPerfil() => new()
    {
        Nombre = PerfilNombre,
        Tipo = Tipo ?? TipoSoldadura.Circular,
        ModeloReferencia = ModeloReferencia ?? Modelo.ModeloReferencia.DatumPlanoExterno,
        GeometriaObjetivo = Objetivo ?? new GeometriaObjetivo { ProfundidadObjetivo = 1.0, Espesor = 3.0 },
        Nivel = Especificaciones?.Nivel ?? NivelNorma.B,
        CoefFocoZ = CoefFocoZ,
        ConfigMuestreo = new ConfigMuestreo
        {
            NumeroMuestras = Muestras.Count,
            TieneMarcaCero = TieneMarcaCero ?? true
        }
    };

    /// <summary>Zona efectiva de una muestra: su override o, si null, la del estudio.</summary>
    public string? ZonaEfectiva(Muestra m) => m.ZonaPieza ?? ZonaPieza;
}
