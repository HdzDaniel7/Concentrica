using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;
using Soldadura.Core.Normas;
using static System.FormattableString;

namespace Soldadura.App.ViewModels;

/// <summary>Recomendación de un eje del robot, ya expresada en sus ejes físicos.</summary>
public sealed record AjusteEje(string Nombre, string Texto, string Detalle, bool Aplica);

/// <summary>Un criterio de aceptación evaluado (valores en mm; Margen positivo = lado seguro).</summary>
public sealed record CriterioFila(
    string Nombre, double Valor, double Limite, double Margen, bool EsMinimo, Veredicto Veredicto, string Texto);

/// <summary>Indicador con su explicación en palabras sencillas.</summary>
public sealed record Metrica(string Etiqueta, string Valor, string Explicacion);

/// <summary>Resultado estructurado del análisis para la página de resultados y los diagramas.</summary>
public sealed class ResultadosViewModel : ObservableObject
{
    public bool HayResultados => Analisis is not null;
    public string MensajeSinResultados { get; private set; } = "";
    public Veredicto? Veredicto { get; private set; }
    public string VeredictoTitulo { get; private set; } = "";
    public string VeredictoExplicacion { get; private set; } = "";
    public AjusteEje? AjusteX { get; private set; }
    public AjusteEje? AjusteY { get; private set; }
    public AjusteEje? AjusteZ { get; private set; }
    public bool AjusteFinoPermitido { get; private set; }
    public string MotivoNoAjuste { get; private set; } = "";
    public IReadOnlyList<CriterioFila> Criterios { get; private set; } = [];
    public IReadOnlyList<string> NoEvaluados { get; private set; } = [];
    public IReadOnlyList<Metrica> Metricas { get; private set; } = [];
    public IReadOnlyList<string> Avisos { get; private set; } = [];
    public string MuestraCritica { get; private set; } = "";
    public ResultadoAnalisis? Analisis { get; private set; }
    public ResultadoNormas? Normas { get; private set; }

    /// <summary>Borra todo: nunca se deja a la vista un resultado que ya no corresponde a los datos.</summary>
    public void Limpiar(string mensaje)
    {
        MensajeSinResultados = mensaje;
        Veredicto = null;
        VeredictoTitulo = VeredictoExplicacion = MotivoNoAjuste = MuestraCritica = "";
        AjusteX = AjusteY = AjusteZ = null;
        AjusteFinoPermitido = false;
        Criterios = [];
        NoEvaluados = [];
        Metricas = [];
        Avisos = [];
        Analisis = null;
        Normas = null;
        OnPropertyChanged(string.Empty);
    }

    /// <param name="estudio">Estudio ya filtrado: solo las muestras que se analizaron.</param>
    /// <param name="avisosCaptura">Avisos de captura (cortes excluidos, advertencias).</param>
    public void Mostrar(Estudio estudio, ResultadoAnalisis analisis, ResultadoNormas normas,
        IReadOnlyList<string> avisosCaptura)
    {
        MensajeSinResultados = "";
        Analisis = analisis;
        Normas = normas;
        Veredicto = normas.VeredictoGlobal;
        VeredictoTitulo = Titulo(normas.VeredictoGlobal);
        VeredictoExplicacion = Explicar(analisis, normas);

        ConstruirAjustes(estudio, analisis);

        Criterios = normas.Reglas.Select(Fila).ToList();
        NoEvaluados = normas.ReglasNoEvaluadas.Select(r => r.Defecto).ToList();
        Metricas = ConstruirMetricas(analisis, estudio.Muestras.Count);
        Avisos = avisosCaptura.Concat(analisis.Avisos).ToList();
        MuestraCritica = normas.MuestraMasCritica is { } mc
            ? Invariant($"Corte #{mc.NumeroMuestra} ({mc.AnguloOPosicion:0.###}{(estudio.Tipo == TipoSoldadura.Lineal ? " mm" : "°")}): {NombreMedida(mc.Medida)}, severidad {mc.Severidad:0.00}× la tolerancia.")
            : "";
        OnPropertyChanged(string.Empty);
    }

    public static string Titulo(Veredicto v) => v switch
    {
        Core.Normas.Veredicto.Pasa => "PASA",
        Core.Normas.Veredicto.Revisar => "REVISAR",
        _ => "NO PASA"
    };

    /// <summary>Texto plano del resultado (para copiar y pegar).</summary>
    public string ATexto()
    {
        if (!HayResultados) return MensajeSinResultados;

        var sb = new StringBuilder();
        sb.AppendLine($"VEREDICTO: {VeredictoTitulo}");
        sb.AppendLine(VeredictoExplicacion);
        if (Normas is { } n)
            sb.AppendLine($"Especificación: {n.NormaId}{(string.IsNullOrWhiteSpace(n.Edicion) ? "" : $" ({n.Edicion})")}");

        sb.AppendLine().AppendLine("— Recomendación de ajuste —");
        foreach (var eje in new[] { AjusteX, AjusteY, AjusteZ })
            if (eje is not null)
                sb.AppendLine($"{eje.Nombre}: {eje.Texto}{(eje.Detalle.Length == 0 ? "" : $" ({eje.Detalle})")}");
        if (MotivoNoAjuste.Length > 0) sb.AppendLine("→ " + MotivoNoAjuste);

        sb.AppendLine().AppendLine("— Criterios —");
        foreach (var c in Criterios) sb.AppendLine(c.Texto);
        foreach (var c in NoEvaluados) sb.AppendLine($"{c}: no evaluado");

        sb.AppendLine().AppendLine("— Medidas —");
        foreach (var m in Metricas) sb.AppendLine($"{m.Etiqueta}: {m.Valor}");
        if (MuestraCritica.Length > 0) sb.AppendLine().AppendLine(MuestraCritica);

        if (Avisos.Count > 0)
        {
            sb.AppendLine().AppendLine("— Avisos —");
            foreach (var a in Avisos) sb.AppendLine("• " + a);
        }
        return sb.ToString();
    }

    private void ConstruirAjustes(Estudio estudio, ResultadoAnalisis a)
    {
        var ejes = estudio.Ejes ?? new EjesRobot();
        bool circular = (estudio.Tipo ?? TipoSoldadura.Circular) == TipoSoldadura.Circular;
        bool indicativa = a.CalidadGlobal == CalidadMedicion.Indicativa;
        bool conDatum = ModelosReferencia.TieneDatumExterno(estudio.ModeloReferencia ?? ModeloReferencia.DatumPlanoExterno);

        string motivo =
            !conDatum ? "Centrado: no aplica, el modelo «solo geometría del cordón» no tiene datum externo."
            : indicativa ? "Hay cortes de calidad indicativa: no se recomienda ajuste fino."
            : a.CentradoNoResuelto ? "Centrado no resuelto: se necesitan al menos 3 ángulos distintos."
            : circular && !(estudio.TieneMarcaCero ?? true) ? "Sin marca de 0°: la dirección del descentrado no es válida para los ejes del robot."
            : a.Radial is { } r && r.FraccionCorregible < MotorAnalisis.UmbralCorregible
                ? "Predomina el error mecánico (ovalidad o vibración): un offset del robot no lo corrige."
                : "";

        AjusteFinoPermitido = motivo.Length == 0;
        MotivoNoAjuste = motivo;

        // Único punto donde el vector del análisis se lleva a los ejes físicos del robot.
        var (x, y) = ejes.AEjesRobot(a.Recomendacion.AjusteX, a.Recomendacion.AjusteY);

        AjusteEje Lateral(string nombre, double valor) => AjusteFinoPermitido
            ? new AjusteEje(nombre, Invariant($"{valor:+0.000;-0.000;0.000} mm"), "", true)
            : new AjusteEje(nombre, "No aplica", motivo, false);

        AjusteX = !circular && Math.Abs(x) < 1e-9 && AjusteFinoPermitido
            ? new AjusteEje(ejes.NombreX, "No aplica", "En soldadura lineal solo se corrige el desplazamiento lateral.", false)
            : Lateral(ejes.NombreX, x);
        AjusteY = Lateral(ejes.NombreY, y);

        var rec = a.Recomendacion;
        string direccion = rec.DireccionZ switch
        {
            DireccionZ.AumentarPenetracion => "Aumentar penetración",
            DireccionZ.ReducirPenetracion => "Reducir penetración",
            _ => "Sin cambio"
        };
        AjusteZ = indicativa
            ? new AjusteEje(ejes.NombreZ, "No aplica", "Hay cortes de calidad indicativa: no se recomienda ajuste fino.", false)
            : rec.AjusteZ is double z
                ? new AjusteEje(ejes.NombreZ, Invariant($"{z:+0.000;-0.000;0.000} mm"), direccion, true)
                : new AjusteEje(ejes.NombreZ, direccion, "Solo dirección: falta el coeficiente foco↔Z.", true);
    }

    private static CriterioFila Fila(ResultadoRegla r)
    {
        bool minimo = r.Regla.TipoLimite == TipoLimite.Minimo;
        return new CriterioFila(r.Regla.Defecto, r.ValorEvaluado, r.Limite, r.Holgura, minimo, r.Veredicto,
            Invariant($"{r.Regla.Defecto}: {r.ValorEvaluado:0.000} mm ({(minimo ? "mín." : "máx.")} {r.Limite:0.000} mm) — {Titulo(r.Veredicto)}"));
    }

    private static string Explicar(ResultadoAnalisis a, ResultadoNormas n)
    {
        var peor = n.ReglaMasCritica;
        if (peor is null)
            return "No hay ningún criterio que evaluar: activa al menos una tolerancia.";

        string detalle = Invariant($"{peor.Regla.Defecto}: {peor.ValorEvaluado:0.000} mm frente a un {(peor.Regla.TipoLimite == TipoLimite.Minimo ? "mínimo" : "máximo")} de {peor.Limite:0.000} mm");

        if (n.VeredictoGlobal == Core.Normas.Veredicto.Revisar && a.CentradoNoResuelto)
            return $"No se puede aprobar sin resolver el centrado; lo más ajustado es {detalle}.";
        if (n.VeredictoGlobal == Core.Normas.Veredicto.Revisar && a.CalidadGlobal == CalidadMedicion.Indicativa)
            return $"Con medición indicativa no se concede aprobación firme; lo más ajustado es {detalle}.";

        return n.VeredictoGlobal switch
        {
            Core.Normas.Veredicto.Pasa => $"Todo dentro de tolerancia; lo más ajustado es {detalle}.",
            Core.Normas.Veredicto.Revisar => $"Está en el límite: {detalle}.",
            _ => $"Fuera de tolerancia en {detalle}."
        };
    }

    private static List<Metrica> ConstruirMetricas(ResultadoAnalisis a, int cortes)
    {
        var lista = new List<Metrica>();
        if (a.Radial is { } r)
        {
            lista.Add(new("Descentrado", Invariant($"{r.Ajuste.AmplitudDescentrado:0.000} mm"),
                "Cuánto está desplazado el centro del cordón respecto al centro ideal. Se corrige moviendo el robot."));
            lista.Add(new("Ovalidad",
                a.ArmonicoMaximoResoluble < 2 ? $"no resoluble con {cortes} cortes" : Invariant($"{r.Ajuste.Ovalidad:0.000} mm"),
                "Cuánto se aparta el cordón de un círculo, con forma de óvalo. No se corrige moviendo el robot."));
            lista.Add(new("Runout", Invariant($"{r.Runout:0.000} mm"),
                "Diferencia entre la posición más alejada y la más cercana del cordón al girar la pieza."));
            lista.Add(new("Fracción corregible", Invariant($"{r.FraccionCorregible * 100:0} %"),
                "Parte del error que sí se puede quitar ajustando el robot; el resto es mecánico."));
        }
        if (a.Lineal is { } l)
        {
            lista.Add(new("Desplazamiento medio", Invariant($"{l.Ordenada:0.000} mm"),
                "Posición del centro del cordón respecto al datum al inicio del trayecto."));
            lista.Add(new("Deriva", Invariant($"{l.Pendiente:+0.000;-0.000;0.000} mm/mm"),
                "Cuánto se va desviando el cordón a lo largo del trayecto."));
        }
        var p = a.Axial.EstadisticaProfundidad;
        lista.Add(new("Penetración media ± sigma", Invariant($"{p.Media:0.000} ± {p.Sigma:0.000} mm"),
            "Profundidad promedio de la soldadura y cuánto varía entre cortes."));
        if (a.EstadisticaAncho is { } w)
            lista.Add(new("Ancho de cordón", Invariant($"{w.Media:0.000} mm"), "Ancho promedio del cordón."));
        lista.Add(new("Exceso de cordón", Invariant($"{a.Axial.EstadisticaExceso.Max:0.000} mm"),
            "Material que sobresale de la superficie en el peor corte."));
        return lista;
    }

    private static string NombreMedida(MedidaEvaluada m) => m switch
    {
        MedidaEvaluada.AnchoCordon => "ancho del cordón",
        MedidaEvaluada.ExcesoCordon => "exceso de cordón",
        _ => "penetración"
    };
}
