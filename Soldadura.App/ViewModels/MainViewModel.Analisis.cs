using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;
using Soldadura.Core.Normas;

namespace Soldadura.App.ViewModels;

/// <summary>Análisis automático, resultados y estado de los pasos.</summary>
public partial class MainViewModel
{
    /// <summary>Resultado en texto plano (para copiar).</summary>
    [ObservableProperty] private string _resultado = "";

    // --- Badge de veredicto ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayVeredicto))]
    private string _veredictoTexto = "";

    [ObservableProperty] private Brush _veredictoFondo = Brushes.Transparent;
    [ObservableProperty] private Brush _veredictoTextColor = Brushes.Transparent;

    public bool HayVeredicto => !string.IsNullOrEmpty(VeredictoTexto);

    [RelayCommand]
    private void Analizar() => AnalizarAhora();

    [RelayCommand]
    private void CopiarResumen()
    {
        try
        {
            _dialogos.CopiarAlPortapapeles(Resultado);
            Notificar("Resumen copiado al portapapeles.", NivelMensaje.Ok);
        }
        catch (Exception ex) { Notificar($"No se pudo copiar: {Explicar(ex)}", NivelMensaje.Error); }
    }

    /// <summary>Recalcula ya. Si faltan datos, borra los resultados y explica qué falta.</summary>
    private void AnalizarAhora()
    {
        _relojAnalisis.Stop();
        try
        {
            string falta = QueFalta();
            if (falta.Length > 0)
            {
                SinResultados(falta);
                return;
            }

            var (estudio, analisis, veredicto, avisos) = CalcularAnalisis();
            Resultados.Mostrar(estudio, analisis, veredicto, avisos);
            Resultado = Resultados.ATexto();
            ActualizarBadge(veredicto.VeredictoGlobal);
            Visor3D.Actualizar(estudio.Muestras, analisis, estudio.Objetivo!, estudio.Especificaciones,
                Resultados.AjusteFinoPermitido);
        }
        catch (Exception ex)
        {
            SinResultados($"No se pudo analizar: {Explicar(ex)}");
            Notificar($"No se pudo analizar: {Explicar(ex)}", NivelMensaje.Error);
        }
        finally { ActualizarPasos(); }
    }

    private void SinResultados(string mensaje)
    {
        Resultados.Limpiar(mensaje);
        Resultado = mensaje;
        VeredictoTexto = "";
        Visor3D.Limpiar();
    }

    private string ErrorDeDatos()
    {
        if (!(ProfundidadObjetivo > 0)) return "La profundidad objetivo debe ser mayor que 0.";
        if (!(Espesor > 0)) return "El espesor debe ser mayor que 0.";
        if (EvaluarProfundidadMin && !(ProfundidadMinima > 0)) return "La profundidad mínima debe ser mayor que 0.";
        if (EvaluarProfundidadMax && !(ProfundidadMaxima > 0)) return "La profundidad máxima debe ser mayor que 0.";
        if (EvaluarProfundidadMin && EvaluarProfundidadMax && ProfundidadMaxima < ProfundidadMinima)
            return "La profundidad máxima es menor que la mínima.";
        if (EvaluarDescentrado && !(DescentradoMaximo > 0)) return "El descentrado máximo debe ser mayor que 0.";
        if (EvaluarRunout && !(RunoutMaximo > 0)) return "El runout máximo debe ser mayor que 0.";
        if (EvaluarAncho && !(AnchoObjetivo > 0 && ToleranciaAncho > 0)) return "El ancho objetivo y su tolerancia deben ser mayores que 0.";
        if (EvaluarExceso && !(ExcesoCordonMaximo > 0)) return "El exceso de cordón máximo debe ser mayor que 0.";
        return MargenRevision < 0 ? "El margen de revisión no puede ser negativo." : "";
    }

    /// <summary>Lo que impide analizar; vacío si se puede.</summary>
    private string QueFalta()
    {
        if (ErrorDeDatos() is { Length: > 0 } error) return error;
        if (Muestras.Count == 0) return "Agrega los cortes medidos para ver el resultado.";
        if (Muestras.All(m => m.EstaVacia))
            return "Captura borde cercano, borde lejano y profundidad de al menos un corte.";

        var malos = Muestras.Where(m => m.Bloqueante).ToList();
        return malos.Count == 0 ? ""
            : "Corrige antes de analizar: " + string.Join(" · ", malos.Select(m => $"corte #{m.NumeroMuestra}: {m.Problema}"));
    }

    /// <summary>Analiza solo los cortes con datos. Requiere que <see cref="QueFalta"/> esté vacío.</summary>
    private (Estudio, ResultadoAnalisis, ResultadoNormas, List<string>) CalcularAnalisis()
    {
        var estudio = ConstruirEstudioActual();
        var vacios = Muestras.Where(m => m.EstaVacia).Select(m => m.NumeroMuestra).ToList();
        estudio.Muestras.RemoveAll(m => m.DistanciaBordeCercano == 0 && m.DistanciaBordeLejano == 0 && m.Profundidad == 0);

        var avisos = new List<string>();
        if (vacios.Count > 0)
            avisos.Add($"Sin medidas, no entran en el análisis: corte {string.Join(", ", vacios.Select(n => "#" + n))}.");
        avisos.AddRange(Muestras.Where(m => m.TieneProblema && !m.EstaVacia)
            .Select(m => $"Corte #{m.NumeroMuestra}: {m.Problema}."));

        var analisis = MotorAnalisis.Analizar(estudio, estudio.ConstruirPerfil());
        var spec = estudio.Especificaciones;
        var veredicto = MotorNormas.Evaluar(ReglasDeEspecificaciones.Construir(spec), spec.Nivel,
            estudio.Objetivo!, analisis, analisis.CalidadGlobal, estudio.Muestras);
        return (estudio, analisis, veredicto, avisos);
    }

    private void ActualizarPasos()
    {
        ErrorPreparar = NumeroPuesta < 1 ? "El número de puesta debe ser 1 o mayor." : ErrorDeDatos();
        PrepararCompleto = !string.IsNullOrWhiteSpace(IdPieza) && ErrorPreparar.Length == 0;
        ResumenPreparar = string.IsNullOrWhiteSpace(IdPieza) ? "" : $"{IdPieza} · Puesta {NumeroPuesta}";

        int conDatos = Muestras.Count(m => !m.EstaVacia);
        MedirCompleto = conDatos >= (Circular ? 3 : 2) && !Muestras.Any(m => m.Bloqueante);
        int incompletos = Muestras.Count(m => m.EstaVacia || m.Bloqueante);
        ResumenMedir = Muestras.Count == 0 ? ""
            : $"{Muestras.Count} {(Muestras.Count == 1 ? "corte" : "cortes")}"
              + (incompletos == 0 ? "" : $", {incompletos} {(incompletos == 1 ? "incompleto" : "incompletos")}");

        ResultadosListos = Resultados.HayResultados;
        ResumenResultados = Resultados.VeredictoTitulo;
        ActualizarDiagramas();
    }

    private void ActualizarBadge(Veredicto veredicto)
    {
        (VeredictoTexto, VeredictoFondo, VeredictoTextColor) = veredicto switch
        {
            Veredicto.Pasa    => ("✔  PASA",    Pincel(0x27, 0xAE, 0x60), Brushes.White),
            Veredicto.Revisar => ("⚠  REVISAR", Pincel(0xF3, 0x9C, 0x12), Brushes.White),
            _                 => ("✖  NO PASA", Pincel(0xC0, 0x39, 0x2B), Brushes.White)
        };

        static Brush Pincel(byte r, byte g, byte b)
        {
            var p = new SolidColorBrush(Color.FromRgb(r, g, b));
            p.Freeze();
            return p;
        }
    }
}
