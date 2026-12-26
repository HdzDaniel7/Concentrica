using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Analisis;
using Soldadura.Core.Herramientas;
using Soldadura.Core.Modelo;
using Soldadura.Core.Persistencia;
using static System.FormattableString;

namespace Soldadura.App.ViewModels;

/// <summary>
/// Utilidades de consulta: leen el estudio en pantalla y el historial, pero nunca cambian
/// medidas, veredicto ni recomendación.
/// </summary>
public sealed partial class HerramientasViewModel : ObservableObject
{
    public HerramientasViewModel(MainViewModel main, IDialogos dialogos)
    {
        Comparar = new CompararViewModel(main);
        Capacidad = new CapacidadViewModel(main);
        Inclinacion = new InclinacionViewModel(main, dialogos);
        Estimar = new EstimarViewModel(main, dialogos);
        Lista = [Comparar, Capacidad, Inclinacion, Estimar];
        _actual = Comparar;
    }

    public CompararViewModel Comparar { get; }
    public CapacidadViewModel Capacidad { get; }
    public InclinacionViewModel Inclinacion { get; }
    public EstimarViewModel Estimar { get; }
    public IReadOnlyList<UtilidadViewModel> Lista { get; }

    [ObservableProperty] private UtilidadViewModel _actual;

    partial void OnActualChanged(UtilidadViewModel value) => value.Actualizar();

    /// <summary>Recalcula la herramienta visible con los datos de este momento.</summary>
    public void Actualizar() => Actual.Actualizar();
}

/// <summary>Base de cada herramienta.</summary>
public abstract class UtilidadViewModel(MainViewModel main) : ObservableObject
{
    protected MainViewModel Main { get; } = main;

    public abstract string Titulo { get; }

    public abstract void Actualizar();

    /// <summary>Acepta coma o punto decimal; null si no es un número.</summary>
    protected static double? Numero(string? texto) =>
        double.TryParse((texto ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
        && double.IsFinite(v) ? v : null;

    protected static string Mm(double? v) => v is double d ? Invariant($"{d:0.000}") : "—";

    /// <summary>El estudio en pantalla tal como se analizó; null si todavía no hay resultados.</summary>
    protected EstudioAnalizado? EstudioEnPantalla()
    {
        if (Main.Resultados is not { Analisis: { } analisis, Normas: { } normas }) return null;
        var estudio = Main.ConstruirEstudioActual();
        estudio.Muestras.RemoveAll(m => m.DistanciaBordeCercano == 0 && m.DistanciaBordeLejano == 0 && m.Profundidad == 0);
        return new EstudioAnalizado(estudio, analisis, normas);
    }

    protected string SinResultados() =>
        $"Primero completa las medidas del estudio en Medir. {Main.Resultados.MensajeSinResultados}".Trim();

    protected void Copiar(IDialogos dialogos, string texto)
    {
        try
        {
            dialogos.CopiarAlPortapapeles(texto);
            Main.Notificar("Tabla copiada al portapapeles.", NivelMensaje.Ok);
        }
        catch (Exception ex) { Main.Notificar($"No se pudo copiar: {MainViewModel.Explicar(ex)}", NivelMensaje.Error); }
    }
}

// ── Comparar puestas ─────────────────────────────────────────────────────────────

/// <summary>Una fila ya escrita de la comparación.</summary>
public sealed record FilaTabla(string Nombre, string Actual, string Otra, string Diferencia, string Palabra, Cambio Cambio);

public sealed partial class CompararViewModel : UtilidadViewModel
{
    private readonly EstudioRepositorio _repo = new();
    private string? _carpetaElegida;
    private string _estudioAnterior = "";
    private int _peticion;

    public CompararViewModel(MainViewModel main) : base(main)
    {
        Candidatos = new ListCollectionView(main.Historial) { Filter = Coincide };
        main.PropertyChanged += AlCambiarPrincipal;
    }

    public override string Titulo => "Comparar puestas";

    /// <summary>Estudios guardados (menos el actual), filtrables.</summary>
    public ICollectionView Candidatos { get; }

    [ObservableProperty] private string _filtro = "";
    [ObservableProperty] private ResumenEstudio? _elegido;
    [ObservableProperty] private string _mensaje = "";
    [ObservableProperty] private string _aviso = "";
    [ObservableProperty] private IReadOnlyList<FilaTabla> _filas = [];
    [ObservableProperty] private string _etiquetaActual = "";
    [ObservableProperty] private string _etiquetaOtra = "";
    [ObservableProperty] private bool _hayCurvas;
    [ObservableProperty] private AjusteArmonico? _ajusteActual;
    [ObservableProperty] private AjusteArmonico? _ajusteOtro;
    [ObservableProperty] private double _tolerancia;

    partial void OnFiltroChanged(string value) => Candidatos.Refresh();

    partial void OnElegidoChanged(ResumenEstudio? value)
    {
        // La lista deselecciona sola al filtrar o recargar: la comparación se conserva.
        if (value is null || value.Carpeta == _carpetaElegida) return;
        _carpetaElegida = value.Carpeta;
        _ = CompararAsync();
    }

    private void AlCambiarPrincipal(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CargandoHistorial) && !Main.CargandoHistorial
            && Main.PaginaActual == Pagina.Herramientas && Main.Herramientas.Actual == this)
            Actualizar();
    }

    private bool EsActual(ResumenEstudio r) =>
        string.Equals(r.Carpeta, Main.CarpetaActual, StringComparison.OrdinalIgnoreCase)
        || r.IdPieza == Main.IdPieza && r.NumeroPuesta == Main.NumeroPuesta && r.Fecha.Date == Main.Fecha.Date;

    private bool Coincide(object item)
    {
        if (item is not ResumenEstudio r || EsActual(r)) return false;
        string texto = Invariant($"{r.IdPieza} {r.ZonaPieza} puesta {r.NumeroPuesta} {r.Fecha:yyyy-MM-dd}");
        return Filtro.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(p => texto.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>La puesta anterior de la pieza actual.</summary>
    private ResumenEstudio? Anterior() => Main.Historial
        .Where(r => r.IdPieza == Main.IdPieza && r.NumeroPuesta < Main.NumeroPuesta && !EsActual(r))
        .OrderByDescending(r => r.NumeroPuesta).ThenByDescending(r => r.Fecha)
        .FirstOrDefault();

    public override void Actualizar()
    {
        string actual = $"{Main.IdPieza}|{Main.NumeroPuesta}|{Main.CarpetaActual}";
        if (actual != _estudioAnterior)
        {
            _estudioAnterior = actual;
            _carpetaElegida = null;
        }
        Candidatos.Refresh();

        var elegido = Main.Historial.FirstOrDefault(r => r.Carpeta == _carpetaElegida && !EsActual(r)) ?? Anterior();
        _carpetaElegida = elegido?.Carpeta;
        Elegido = elegido;
        _ = CompararAsync();
    }

    private void Vaciar(string mensaje)
    {
        Mensaje = mensaje;
        Aviso = "";
        Filas = [];
        HayCurvas = false;
        AjusteActual = AjusteOtro = null;
    }

    internal async Task CompararAsync()
    {
        int peticion = ++_peticion;
        if (EstudioEnPantalla() is not { } actual) { Vaciar(SinResultados()); return; }
        if (_carpetaElegida is not { } carpeta)
        {
            Vaciar(string.IsNullOrWhiteSpace(Main.RaizHistorial)
                ? "Elige en Estudios la carpeta del historial para poder comparar."
                : "No hay una puesta anterior de esta pieza. Elige un estudio de la lista.");
            return;
        }

        try
        {
            var otra = await Task.Run(() => EstudioAnalizado.Calcular(_repo.Cargar(carpeta)));
            if (peticion != _peticion) return;
            if (otra is null) { Vaciar("El estudio elegido no tiene medidas."); return; }
            Mostrar(actual, otra);
        }
        catch (Exception ex)
        {
            if (peticion == _peticion) Vaciar($"No se pudo comparar: {MainViewModel.Explicar(ex)}");
        }
    }

    private void Mostrar(EstudioAnalizado actual, EstudioAnalizado otra)
    {
        Mensaje = "";
        EtiquetaActual = Etiqueta(actual.Estudio);
        EtiquetaOtra = Etiqueta(otra.Estudio);

        var pa = actual.Estudio.ConstruirPerfil();
        var po = otra.Estudio.ConstruirPerfil();
        var avisos = new List<string>();
        if (actual.Estudio.IdPieza != otra.Estudio.IdPieza) avisos.Add("Son piezas distintas.");
        if (pa.Tipo != po.Tipo) avisos.Add("Una es circular y la otra lineal: solo son comparables algunas medidas.");
        if (Math.Abs(pa.GeometriaObjetivo.ProfundidadObjetivo - po.GeometriaObjetivo.ProfundidadObjetivo) > 1e-9)
            avisos.Add("Tienen distinta profundidad objetivo; se usa la del estudio actual.");
        Aviso = string.Join(" ", avisos);

        var filas = ComparadorPuestas.Comparar(actual, otra).Select(Escribir).ToList();
        var cambio = ComparadorPuestas.CompararVeredicto(actual, otra);
        filas.Add(new FilaTabla("Veredicto", ResultadosViewModel.Titulo(actual.Normas.VeredictoGlobal),
            ResultadosViewModel.Titulo(otra.Normas.VeredictoGlobal), "", Palabra(cambio), cambio));
        Filas = filas;

        AjusteActual = actual.Analisis.Radial?.Ajuste;
        AjusteOtro = otra.Analisis.Radial?.Ajuste;
        HayCurvas = pa.Tipo == TipoSoldadura.Circular && AjusteActual is not null && AjusteOtro is not null;
        Tolerancia = Main.EvaluarDescentrado ? Main.DescentradoMaximo : 0;
    }

    private static string Etiqueta(Estudio e) =>
        Invariant($"{(string.IsNullOrWhiteSpace(e.IdPieza) ? "Sin nombre" : e.IdPieza)} · puesta {e.NumeroPuesta} · {e.Fecha:yyyy-MM-dd}");

    private static FilaTabla Escribir(FilaComparacion f)
    {
        string Valor(double? v) => f.EsFraccion && v is double x ? Invariant($"{x * 100:0} %") : Mm(v);
        string diferencia = f.Diferencia is not double d ? "—"
            : (f.Cambio == Cambio.Igual || d == 0 ? "= " : d > 0 ? "▲ " : "▼ ")
              + (f.EsFraccion ? Invariant($"{Math.Abs(d) * 100:0} puntos") : Invariant($"{Math.Abs(d):0.000}"));
        return new FilaTabla(f.Nombre, Valor(f.Actual), Valor(f.Otra), diferencia, Palabra(f.Cambio), f.Cambio);
    }

    private static string Palabra(Cambio c) => c switch
    {
        Cambio.Mejoro => "mejoró",
        Cambio.Empeoro => "empeoró",
        Cambio.Igual => "igual",
        Cambio.Subio => "subió",
        Cambio.Bajo => "bajó",
        _ => "—"
    };
}

// ── Capacidad (Cp / Cpk) ─────────────────────────────────────────────────────────

public sealed partial class CapacidadViewModel(MainViewModel main) : UtilidadViewModel(main)
{
    private readonly EstudioRepositorio _repo = new();
    private int _peticion;

    public override string Titulo => "Capacidad (Cp / Cpk)";

    [ObservableProperty] private bool _todasLasPuestas;
    [ObservableProperty] private string _origen = "";
    [ObservableProperty] private string _limites = "";
    [ObservableProperty] private IReadOnlyList<Metrica> _valores = [];
    [ObservableProperty] private string _clasificacion = "";
    [ObservableProperty] private string _explicacion = "";
    [ObservableProperty] private bool _orientativo;

    partial void OnTodasLasPuestasChanged(bool value) => Actualizar();

    public override void Actualizar() => _ = CalcularAsync();

    internal async Task CalcularAsync()
    {
        int peticion = ++_peticion;
        double? minimo = Main.EvaluarProfundidadMin ? Main.ProfundidadMinima : null;
        double? maximo = Main.EvaluarProfundidadMax ? Main.ProfundidadMaxima : null;
        Limites = $"Límites del estudio actual: mínima {Mm(minimo)} mm · máxima {Mm(maximo)} mm";

        var valores = Main.Muestras.Where(m => !m.Bloqueante && m.Profundidad > 0).Select(m => m.Profundidad).ToList();
        string origen = "Cortes del estudio actual.";

        if (TodasLasPuestas)
        {
            string raiz = Main.RaizHistorial, pieza = Main.IdPieza, carpeta = Main.CarpetaActual ?? "";
            var (puesta, fecha) = (Main.NumeroPuesta, Main.Fecha.Date);
            if (string.IsNullOrWhiteSpace(raiz) || string.IsNullOrWhiteSpace(pieza))
                origen = "Falta la carpeta del historial o el Id de pieza: solo se usa el estudio actual.";
            else
            {
                try
                {
                    var (guardados, puestas, omitidos) = await Task.Run(() =>
                    {
                        var lista = new List<double>();
                        int leidas = 0, fallidas = 0;
                        foreach (var r in _repo.Listar(raiz).Where(r => r.IdPieza == pieza))
                        {
                            // La versión guardada del estudio en pantalla no se cuenta dos veces.
                            if (string.Equals(r.Carpeta, carpeta, StringComparison.OrdinalIgnoreCase)
                                || r.NumeroPuesta == puesta && r.Fecha.Date == fecha) continue;
                            try
                            {
                                var medidas = _repo.Cargar(r.Carpeta).Muestras.Where(m => m.Profundidad > 0).ToList();
                                if (medidas.Count == 0) continue;
                                lista.AddRange(medidas.Select(m => m.Profundidad));
                                leidas++;
                            }
                            catch (Exception) { fallidas++; }
                        }
                        return (lista, leidas, fallidas);
                    });
                    if (peticion != _peticion) return;
                    int total = puestas + (valores.Count > 0 ? 1 : 0);
                    valores.AddRange(guardados);
                    origen = $"Pieza «{pieza}»: {total} puesta(s), incluida la actual."
                             + (omitidos > 0 ? $" {omitidos} no se pudieron leer." : "");
                }
                catch (Exception ex) { origen = $"No se pudo leer el historial: {MainViewModel.Explicar(ex)}"; }
            }
        }
        if (peticion != _peticion) return;

        var r = CapacidadProceso.Calcular(valores, minimo, maximo);
        Origen = origen;
        Valores =
        [
            new("Mediciones (n)", r.N.ToString(), ""),
            new("Penetración media (mm)", Mm(r.Media), ""),
            new("Sigma muestral (mm)", Mm(r.Sigma), "Cuánto varían las mediciones."),
            new("Cp", r.Cp is double cp ? Invariant($"{cp:0.00}") : "—", "Cabría dentro de los límites si estuviera centrado."),
            new("Cpk", r.Cpk is double cpk ? Invariant($"{cpk:0.00}") : "—", "Además toma en cuenta si está corrido hacia un límite.")
        ];
        Clasificacion = r.Clasificacion;
        Explicacion = r.Explicacion;
        Orientativo = r.Cpk is not null && r.Orientativo;
    }
}

// ── Corrección por inclinación ───────────────────────────────────────────────────

/// <summary>Valores «medido → corregido» de un corte.</summary>
public sealed record FilaInclinacion(int Corte, string Cercano, string Lejano, string Profundidad, string Ancho, string Exceso);

public sealed partial class InclinacionViewModel(MainViewModel main, IDialogos dialogos) : UtilidadViewModel(main)
{
    public override string Titulo => "Corrección por inclinación";

    [ObservableProperty] private string _tamanoReal = "";
    [ObservableProperty] private string _tamanoMedido = "";
    [ObservableProperty] private string _resultado = "";
    [ObservableProperty] private string _error = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopiarTablaCommand))]
    private IReadOnlyList<FilaInclinacion> _filas = [];

    private string _texto = "";

    partial void OnTamanoRealChanged(string value) => Actualizar();
    partial void OnTamanoMedidoChanged(string value) => Actualizar();

    public override void Actualizar()
    {
        Resultado = Error = _texto = "";
        Filas = [];
        if (string.IsNullOrWhiteSpace(TamanoReal) || string.IsNullOrWhiteSpace(TamanoMedido)) return;
        if (Numero(TamanoReal) is not double real || Numero(TamanoMedido) is not double medido)
        {
            Error = "Escribe los dos tamaños como números (en mm).";
            return;
        }
        var r = CorreccionInclinacion.Calcular(real, medido);
        if (!r.Valido) { Error = r.Explicacion; return; }

        Resultado = Invariant($"Inclinación θ = {r.ThetaGrados:0.0}° · factor cos θ = {r.Factor:0.0000}");
        var cortes = Main.Muestras.Where(m => !m.EstaVacia).ToList();
        if (cortes.Count == 0) { Error = "El estudio actual no tiene cortes medidos para corregir."; return; }

        string Par(double v) => Invariant($"{v:0.000} → {r.Corregir(v):0.000}");
        Filas = cortes.Select(m => new FilaInclinacion(m.NumeroMuestra, Par(m.DistanciaBordeCercano),
            Par(m.DistanciaBordeLejano), Par(m.Profundidad), Par(m.AnchoCordon), Par(m.ExcesoCordon))).ToList();

        var lineas = cortes.Select(m => string.Join("\t", new[]
            {
                m.DistanciaBordeCercano, m.DistanciaBordeLejano, m.Profundidad, m.AnchoCordon, m.ExcesoCordon
            }.SelectMany(v => new[] { Invariant($"{v:0.000}"), Invariant($"{r.Corregir(v):0.000}") })
             .Prepend(m.NumeroMuestra.ToString())));
        _texto = string.Join(Environment.NewLine, lineas.Prepend(
            "Corte\tCercano\tCercano corregido\tLejano\tLejano corregido\tProfundidad\tProfundidad corregida\t"
            + "Ancho\tAncho corregido\tExceso\tExceso corregido").Prepend(Resultado));
    }

    private bool HayTabla() => Filas.Count > 0;

    [RelayCommand(CanExecute = nameof(HayTabla))]
    private void CopiarTabla() => Copiar(dialogos, _texto);
}

// ── Estimar entre cortes ─────────────────────────────────────────────────────────

public sealed record FilaEstimacion(string Donde, string Posicion, string Profundidad, string Nota);

public sealed partial class EstimarViewModel(MainViewModel main, IDialogos dialogos) : UtilidadViewModel(main)
{
    private EstimadorEntreCortes? _estimador;
    private bool _lineal;

    public override string Titulo => "Estimar entre cortes";

    [ObservableProperty] private string _entrada = "";
    [ObservableProperty] private string _etiquetaEntrada = "Ángulo (grados)";
    [ObservableProperty] private string _encabezadoDonde = "Ángulo";
    [ObservableProperty] private string _posicion = "—";
    [ObservableProperty] private string _profundidad = "—";
    [ObservableProperty] private string _aviso = "";
    [ObservableProperty] private string _mensaje = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopiarListaCommand))]
    private IReadOnlyList<FilaEstimacion> _filas = [];

    partial void OnEntradaChanged(string value) => Estimar();

    public override void Actualizar()
    {
        var estudio = EstudioEnPantalla();
        _lineal = Main.Tipo == TipoSoldadura.Lineal;
        EtiquetaEntrada = _lineal ? "Posición a lo largo del cordón (mm)" : "Ángulo (grados)";
        EncabezadoDonde = _lineal ? "Posición (mm)" : "Ángulo";
        _estimador = estudio is null ? null : new EstimadorEntreCortes(estudio);

        Mensaje = _estimador is null ? SinResultados()
            : string.Join(" ", new[] { _estimador.AvisoPosicion, _estimador.AvisoProfundidad }
                .Where(a => a.Length > 0).Distinct());
        Filas = _estimador is { HayDatos: true }
            ? _estimador.Lista().Select(e => new FilaEstimacion(Donde(e.AnguloOPosicion), Mm(e.PosicionCentral),
                Mm(e.Profundidad), "estimado, no medido")).ToList()
            : [];
        Estimar();
    }

    private string Donde(double v) => _lineal ? Invariant($"{v:0.###}") : Invariant($"{v:0.#}°");

    private void Estimar()
    {
        Posicion = Profundidad = "—";
        Aviso = "";
        if (_estimador is not { HayDatos: true } || string.IsNullOrWhiteSpace(Entrada)) return;
        if (Numero(Entrada) is not double x) { Aviso = "Escribe un número."; return; }

        var e = _estimador.Estimar(x);
        if (e.PosicionCentral is double p) Posicion = Invariant($"{p:0.000} mm (estimado, no medido)");
        if (e.Profundidad is double d) Profundidad = Invariant($"{d:0.000} mm (estimado, no medido)");
        if (e.Extrapolado)
            Aviso = Invariant($"Fuera del tramo medido ({_estimador.DesdeMedido:0.###} a {_estimador.HastaMedido:0.###} mm): es una extrapolación, poco fiable.");
    }

    private bool HayLista() => Filas.Count > 0;

    [RelayCommand(CanExecute = nameof(HayLista))]
    private void CopiarLista() => Copiar(dialogos, string.Join(Environment.NewLine, Filas
        .Select(f => $"{f.Donde}\t{f.Posicion}\t{f.Profundidad}\t{f.Nota}")
        .Prepend($"{EncabezadoDonde}\tPosición central (mm)\tPenetración (mm)\tNota")));
}
