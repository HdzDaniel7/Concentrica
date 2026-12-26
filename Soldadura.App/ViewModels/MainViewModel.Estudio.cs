using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Modelo;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.ViewModels;

/// <summary>Datos del estudio, seguimiento de cambios, borrador de recuperación y ciclo de vida.</summary>
public partial class MainViewModel
{
    private const string AvisoVersionAnterior =
        "El estudio es de una versión anterior: se usaron los valores por defecto (circular, plano externo, con marca de 0°, ejes X/Y/Z).";

    private string? _carpetaActual;
    private string _perfilCargado = "";
    private double? _radioObjetivo;
    private NivelNorma _nivel = NivelNorma.B;
    private bool _especificacionesEditadas;
    private long _version;
    private readonly List<MuestraViewModel> _observadas = new();

    // --- Identidad del estudio ---
    [ObservableProperty] private string _idPieza = "";
    [ObservableProperty] private int _numeroPuesta = 1;
    [ObservableProperty] private DateTime _fecha = DateTime.Today;
    [ObservableProperty] private string _zonaPieza = "";

    // --- Geometría objetivo ---
    [ObservableProperty] private TipoSoldadura _tipo = TipoSoldadura.Circular;
    [ObservableProperty] private ModeloReferencia _modeloReferencia = ModeloReferencia.DatumPlanoExterno;
    [ObservableProperty] private double _profundidadObjetivo = 1.0;
    [ObservableProperty] private double _espesor = 3.0;
    [ObservableProperty] private bool _tieneMarcaCero = true;
    [ObservableProperty] private bool _evaluarAncho;
    [ObservableProperty] private double _anchoObjetivo = 1.0;

    // --- Especificaciones ---
    [ObservableProperty] private string _especNombre = "Especificación interna";
    [ObservableProperty] private string _especFuente = "";
    [ObservableProperty] private bool _evaluarProfundidadMin = true;
    [ObservableProperty] private double _profundidadMinima = 0.80;
    [ObservableProperty] private bool _evaluarProfundidadMax;
    [ObservableProperty] private double _profundidadMaxima = 1.50;
    [ObservableProperty] private bool _evaluarDescentrado = true;
    [ObservableProperty] private double _descentradoMaximo = 0.20;
    [ObservableProperty] private bool _evaluarRunout = true;
    [ObservableProperty] private double _runoutMaximo = 0.30;
    [ObservableProperty] private double _toleranciaAncho = 0.20;
    [ObservableProperty] private bool _evaluarExceso;
    [ObservableProperty] private double _excesoCordonMaximo = 0.20;
    [ObservableProperty] private double _margenRevision = 0.03;

    // --- Ejes del robot ---
    [ObservableProperty] private string _nombreEjeX = "X";
    [ObservableProperty] private string _nombreEjeY = "Y";
    [ObservableProperty] private string _nombreEjeZ = "Z";
    [ObservableProperty] private double _anguloEjesGrados = 0;
    /// <summary>true si el eje Y del robot está a 90° antihorario de X.</summary>
    [ObservableProperty] private bool _ejeYAntihorario;

    // --- Ajuste aplicado (robot) y coeficiente foco↔Z ---
    // El ajuste aplicado se guarda con el estudio (trazabilidad y aprendizaje); CoefFocoZ vive en
    // el perfil/plantilla y, una vez aprendido, hace que la recomendación en Z dé una magnitud.
    [ObservableProperty] private double? _ajusteXAplicado;
    [ObservableProperty] private double? _ajusteYAplicado;
    [ObservableProperty] private double? _ajusteZAplicado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CoefFocoZTexto))]
    private double? _coefFocoZ;

    public string CoefFocoZTexto => CoefFocoZ is double c
        ? $"CoefFocoZ del perfil: {c:0.000} mm/mm (la recomendación en Z dará magnitud)."
        : "CoefFocoZ del perfil: sin aprender (la recomendación en Z es solo direccional).";

    // --- Cambios sin guardar ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloEstudio))]
    private bool _hayCambios;

    public string TituloEstudio =>
        (string.IsNullOrWhiteSpace(IdPieza) ? "Estudio sin nombre" : $"{IdPieza} · Puesta {NumeroPuesta}")
        + (HayCambios ? " (sin guardar)" : "");

    private static readonly HashSet<string> Tolerancias =
    [
        nameof(EspecNombre), nameof(EspecFuente),
        nameof(EvaluarProfundidadMin), nameof(ProfundidadMinima),
        nameof(EvaluarProfundidadMax), nameof(ProfundidadMaxima),
        nameof(EvaluarDescentrado), nameof(DescentradoMaximo),
        nameof(EvaluarRunout), nameof(RunoutMaximo),
        nameof(EvaluarAncho), nameof(ToleranciaAncho),
        nameof(EvaluarExceso), nameof(ExcesoCordonMaximo), nameof(MargenRevision)
    ];

    private static readonly HashSet<string> DatosDelEstudio =
    [
        .. Tolerancias,
        nameof(IdPieza), nameof(NumeroPuesta), nameof(Fecha), nameof(ZonaPieza),
        nameof(Tipo), nameof(ModeloReferencia), nameof(ProfundidadObjetivo), nameof(Espesor),
        nameof(TieneMarcaCero), nameof(AnchoObjetivo),
        nameof(NombreEjeX), nameof(NombreEjeY), nameof(NombreEjeZ), nameof(AnguloEjesGrados), nameof(EjeYAntihorario),
        nameof(AjusteXAplicado), nameof(AjusteYAplicado), nameof(AjusteZAplicado), nameof(CoefFocoZ)
    ];

    private static readonly HashSet<string> DatosDeMuestra =
    [
        nameof(MuestraViewModel.NumeroMuestra), nameof(MuestraViewModel.AnguloOPosicion),
        nameof(MuestraViewModel.DistanciaBordeCercano), nameof(MuestraViewModel.DistanciaBordeLejano),
        nameof(MuestraViewModel.Profundidad), nameof(MuestraViewModel.ExcesoCordon),
        nameof(MuestraViewModel.CalidadMedicion), nameof(MuestraViewModel.ModoCaptura),
        nameof(MuestraViewModel.ZonaPieza), nameof(MuestraViewModel.RutaImagen),
        nameof(MuestraViewModel.EscalaMmPorPixel), nameof(MuestraViewModel.MarcasMedicion)
    ];

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        string nombre = e.PropertyName ?? "";
        if (nombre is nameof(IdPieza) or nameof(NumeroPuesta))
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(TituloEstudio)));
        if (_suprimir > 0 || !DatosDelEstudio.Contains(nombre)) return;
        if (Tolerancias.Contains(nombre)) _especificacionesEditadas = true;
        MarcarCambio();
    }

    private void AlCambiarColeccion(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Se resincronizan todas: Clear() no informa qué elementos salieron.
        foreach (var m in _observadas) m.PropertyChanged -= AlCambiarMuestra;
        _observadas.Clear();
        _observadas.AddRange(Muestras);
        foreach (var m in _observadas) m.PropertyChanged += AlCambiarMuestra;

        if (_suprimir > 0) return;
        // El visor llena la muestra antes de agregarla: aquí se anota con qué escala se midió.
        // Solo las que aún no lo tienen, para que reordenar no lo recalcule.
        if (e.Action == NotifyCollectionChangedAction.Add)
            foreach (MuestraViewModel m in e.NewItems!)
                if (m.MarcasMedicion is not null && m.EscalaSinConfirmar is null) AnotarEscala(m);
        MarcarCambio();
    }

    private void AlCambiarMuestra(object? sender, PropertyChangedEventArgs e)
    {
        if (_suprimir > 0 || !DatosDeMuestra.Contains(e.PropertyName ?? "")) return;
        if (e.PropertyName == nameof(MuestraViewModel.MarcasMedicion)) AnotarEscala((MuestraViewModel)sender!);
        MarcarCambio();
    }

    private void AnotarEscala(MuestraViewModel m) =>
        m.EscalaSinConfirmar = m.MarcasMedicion is null ? null : !Visor.EscalaConfirmada;

    private void MarcarCambio()
    {
        _version++;
        HayCambios = true;
        ValidarMuestras();
        ActualizarPasos();
        Reiniciar(_relojAnalisis);
        Reiniciar(_relojBorrador);
    }

    /// <summary>Recalcula validación, pasos y resultados tras cargar datos.</summary>
    private void RefrescarTodo()
    {
        ValidarMuestras();
        AnalizarAhora();
    }

    private void DarPorGuardado()
    {
        _relojBorrador.Stop();
        HayCambios = false;
        try { _borrador.EliminarPropio(); }
        catch (Exception ex) { Notificar($"No se pudo borrar el borrador: {Explicar(ex)}", NivelMensaje.Aviso); }
    }

    /// <summary>true si se puede perder lo que hay en pantalla (se guardó o el usuario lo descarta).</summary>
    public bool ConfirmarDescartarCambios()
    {
        if (!HayCambios) return true;

        switch (_dialogos.PreguntarSiNoCancelar(
            "Hay cambios sin guardar.\n\nSí = guardar\nNo = descartarlos\nCancelar = seguir editando", "Cambios sin guardar"))
        {
            case RespuestaDialogo.Si:
                // Sin segundo plano la tarea termina antes de devolver: no bloquea la interfaz.
                return GuardarEstudioAsync(enSegundoPlano: false).GetAwaiter().GetResult() && !HayCambios;
            case RespuestaDialogo.No:
                DarPorGuardado();
                return true;
            default:
                return false;
        }
    }

    private bool EstaOcupado()
    {
        if (Ocupado) Notificar("Espera a que termine la operación en curso.", NivelMensaje.Aviso);
        return Ocupado;
    }

    // ── Borrador de recuperación ─────────────────────────────────────────────────

    [ObservableProperty] private bool _hayBorrador;

    private async Task GuardarBorradorAsync()
    {
        if (!HayCambios) return;
        try
        {
            string json = EstudioJson.Guardar(ConstruirEstudioActual());
            long generacion = _borrador.Generacion;
            await Task.Run(() => _borrador.Escribir(json, generacion));
        }
        catch (Exception ex)
        {
            Notificar($"No se pudo guardar el borrador de recuperación: {Explicar(ex)}", NivelMensaje.Aviso);
        }
    }

    /// <summary>Escritura inmediata, para cuando la aplicación acaba de fallar.</summary>
    internal void GuardarBorradorYa()
    {
        if (HayCambios)
            _borrador.Escribir(EstudioJson.Guardar(ConstruirEstudioActual()), _borrador.Generacion);
    }

    [RelayCommand]
    private void RecuperarBorrador()
    {
        if (EstaOcupado() || _borrador.Pendiente is not { } ruta) return;
        try
        {
            var estudio = EstudioJson.Cargar(File.ReadAllText(ruta));
            if (!ConfirmarDescartarCambios()) return;

            AplicarEstudio(estudio, string.IsNullOrWhiteSpace(estudio.Carpeta) ? null : estudio.Carpeta);
            _version++;
            HayCambios = true;
            _borrador.EliminarPendiente();
            HayBorrador = _borrador.Pendiente is not null;
            GuardarBorradorYa();
            PaginaActual = Pagina.Medir;
            Notificar("Borrador recuperado. Guárdalo para conservarlo.", NivelMensaje.Ok);
        }
        catch (Exception ex)
        {
            Notificar($"No se pudo recuperar el borrador: {Explicar(ex)}", NivelMensaje.Error);
        }
    }

    [RelayCommand]
    private void DescartarBorrador()
    {
        try
        {
            _borrador.EliminarPendiente();
            HayBorrador = _borrador.Pendiente is not null;
            Notificar("Borrador descartado.", NivelMensaje.Info);
        }
        catch (Exception ex) { Notificar($"No se pudo descartar el borrador: {Explicar(ex)}", NivelMensaje.Error); }
    }

    // ── Instantánea del estudio ──────────────────────────────────────────────────

    private GeometriaObjetivo ConstruirObjetivo() => new()
    {
        RadioObjetivo = _radioObjetivo,
        ProfundidadObjetivo = ProfundidadObjetivo,
        Espesor = Espesor,
        AnchoObjetivo = EvaluarAncho ? AnchoObjetivo : null
    };

    private Especificaciones ConstruirEspecificaciones() => new()
    {
        Nombre = EspecNombre, Fuente = EspecFuente, Nivel = _nivel,
        ProfundidadMinima = EvaluarProfundidadMin ? ProfundidadMinima : null,
        ProfundidadMaxima = EvaluarProfundidadMax ? ProfundidadMaxima : null,
        DescentradoMaximo = EvaluarDescentrado ? DescentradoMaximo : null,
        RunoutMaximo = EvaluarRunout ? RunoutMaximo : null,
        ToleranciaAncho = EvaluarAncho ? ToleranciaAncho : null,
        ExcesoCordonMaximo = EvaluarExceso ? ExcesoCordonMaximo : null,
        MargenRevision = MargenRevision
    };

    private EjesRobot ConstruirEjes() => new()
    {
        NombreX = NombreEjeX, NombreY = NombreEjeY, NombreZ = NombreEjeZ,
        AnguloGrados = AnguloEjesGrados, YAntihorario = EjeYAntihorario
    };

    private AjusteAplicado? ConstruirAjusteAplicado()
    {
        var ajuste = new AjusteAplicado { X = AjusteXAplicado, Y = AjusteYAplicado, Z = AjusteZAplicado };
        return ajuste.Vacio ? null : ajuste;
    }

    internal Estudio ConstruirEstudioActual()
    {
        var estudio = new Estudio
        {
            IdPieza = IdPieza, NumeroPuesta = NumeroPuesta, Fecha = Fecha,
            ZonaPieza = string.IsNullOrWhiteSpace(ZonaPieza) ? null : ZonaPieza,
            Carpeta = _carpetaActual ?? "",
            PerfilNombre = _perfilCargado,
            Objetivo = ConstruirObjetivo(),
            Especificaciones = ConstruirEspecificaciones(),
            Tipo = Tipo,
            ModeloReferencia = this.ModeloReferencia,
            TieneMarcaCero = TieneMarcaCero,
            Ejes = ConstruirEjes(),
            CoefFocoZ = CoefFocoZ,
            AjusteAplicado = ConstruirAjusteAplicado()
        };
        int orden = 1;
        foreach (var vm in Muestras) { var m = vm.AModelo(); m.Orden = orden++; estudio.Muestras.Add(m); }
        return estudio;
    }

    /// <summary>Carga un estudio completo en pantalla sin marcarlo como modificado.</summary>
    internal void AplicarEstudio(Estudio e, string? carpeta)
    {
        using (SinMarcarCambios())
        {
            _carpetaActual = carpeta;
            IdPieza = e.IdPieza;
            NumeroPuesta = e.NumeroPuesta;
            Fecha = e.Fecha;
            ZonaPieza = e.ZonaPieza ?? "";

            Tipo = e.Tipo ?? TipoSoldadura.Circular;
            ModeloReferencia = e.ModeloReferencia ?? Soldadura.Core.Modelo.ModeloReferencia.DatumPlanoExterno;
            TieneMarcaCero = e.TieneMarcaCero ?? true;
            AplicarEjes(e.Ejes ?? new EjesRobot());
            CoefFocoZ = e.CoefFocoZ;
            _perfilCargado = e.PerfilNombre == "Captura" ? "" : e.PerfilNombre ?? "";

            var geo = e.Objetivo ?? new GeometriaObjetivo { ProfundidadObjetivo = 1.0, Espesor = 3.0 };
            _radioObjetivo = geo.RadioObjetivo;
            ProfundidadObjetivo = geo.ProfundidadObjetivo;
            Espesor = geo.Espesor;
            if (geo.AnchoObjetivo is double ancho) AnchoObjetivo = ancho;

            AplicarEspecificaciones(e.Especificaciones, geo.AnchoObjetivo.HasValue);

            AjusteXAplicado = e.AjusteAplicado?.X;
            AjusteYAplicado = e.AjusteAplicado?.Y;
            AjusteZAplicado = e.AjusteAplicado?.Z;

            Visor.ReiniciarMarcas();
            _deshacer.Clear();
            DeshacerMuestrasCommand.NotifyCanExecuteChanged();
            Muestras.Clear();
            foreach (var m in e.Muestras) Muestras.Add(MuestraViewModel.Desde(m, carpeta));
        }
        _especificacionesEditadas = false;
        _relojBorrador.Stop();
        HayCambios = false;
        RefrescarTodo();
    }

    private void AplicarEjes(EjesRobot ejes)
    {
        NombreEjeX = ejes.NombreX;
        NombreEjeY = ejes.NombreY;
        NombreEjeZ = ejes.NombreZ;
        AnguloEjesGrados = ejes.AnguloGrados;
        EjeYAntihorario = ejes.YAntihorario;
    }

    /// <summary>null = criterio no evaluado; el número anterior se conserva pero desactivado.</summary>
    private void AplicarEspecificaciones(Especificaciones s, bool hayAnchoObjetivo)
    {
        _nivel = s.Nivel;
        EspecNombre = s.Nombre;
        EspecFuente = s.Fuente;
        EvaluarProfundidadMin = s.ProfundidadMinima.HasValue;
        if (s.ProfundidadMinima is double pm) ProfundidadMinima = pm;
        EvaluarProfundidadMax = s.ProfundidadMaxima.HasValue;
        if (s.ProfundidadMaxima is double pM) ProfundidadMaxima = pM;
        EvaluarDescentrado = s.DescentradoMaximo.HasValue;
        if (s.DescentradoMaximo is double dm) DescentradoMaximo = dm;
        EvaluarRunout = s.RunoutMaximo.HasValue;
        if (s.RunoutMaximo is double rm) RunoutMaximo = rm;
        EvaluarAncho = hayAnchoObjetivo || s.ToleranciaAncho.HasValue;
        if (s.ToleranciaAncho is double ta) ToleranciaAncho = ta;
        EvaluarExceso = s.ExcesoCordonMaximo.HasValue;
        if (s.ExcesoCordonMaximo is double ec) ExcesoCordonMaximo = ec;
        MargenRevision = s.MargenRevision;
    }

    // ── Ciclo de vida ────────────────────────────────────────────────────────────

    /// <summary>Estudio en blanco conservando especificaciones y perfil.</summary>
    [RelayCommand]
    private void NuevoEstudio()
    {
        if (EstaOcupado() || !ConfirmarDescartarCambios()) return;

        var e = ConstruirEstudioActual();
        e.IdPieza = "";
        e.NumeroPuesta = 1;
        e.Fecha = DateTime.Today;
        e.ZonaPieza = null;
        e.AjusteAplicado = null;
        e.Muestras.Clear();
        AplicarEstudio(e, null);
        PaginaActual = Pagina.Preparar;
        Notificar("Estudio nuevo.", NivelMensaje.Info);
    }

    /// <summary>Misma pieza y configuración, siguiente puesta, cortes vacíos en los mismos ángulos.</summary>
    [RelayCommand]
    private void NuevaPuesta()
    {
        if (EstaOcupado()) return;
        if (string.IsNullOrWhiteSpace(IdPieza))
        {
            Notificar("Primero indica el Id de la pieza.", NivelMensaje.Aviso);
            return;
        }
        if (!ConfirmarDescartarCambios()) return;

        var e = ConstruirEstudioActual();
        int siguiente = NumeroPuesta + 1;
        try
        {
            if (!string.IsNullOrWhiteSpace(RaizHistorial))
                siguiente = Math.Max(siguiente, _repo.SiguientePuesta(RaizHistorial, IdPieza));
        }
        catch (Exception ex) { Notificar($"No se pudo revisar el historial: {Explicar(ex)}", NivelMensaje.Aviso); }

        e.NumeroPuesta = siguiente;
        e.Fecha = DateTime.Today;
        e.AjusteAplicado = null;
        e.Muestras = e.Muestras.Select(m => new Muestra
        {
            NumeroMuestra = m.NumeroMuestra,
            AnguloOPosicion = m.AnguloOPosicion,
            ZonaPieza = m.ZonaPieza
        }).ToList();
        AplicarEstudio(e, null);
        PaginaActual = Pagina.Medir;
        Notificar($"Puesta {siguiente} preparada.", NivelMensaje.Ok);
    }

    /// <summary>En un estudio nuevo, propone la siguiente puesta libre (al salir del campo Id).</summary>
    [RelayCommand]
    private void SugerirPuesta()
    {
        if (_carpetaActual is not null || string.IsNullOrWhiteSpace(RaizHistorial) || string.IsNullOrWhiteSpace(IdPieza))
            return;
        try
        {
            int n = _repo.SiguientePuesta(RaizHistorial, IdPieza);
            if (n == NumeroPuesta) return;
            NumeroPuesta = n;
            Notificar($"La pieza «{IdPieza}» sigue en la puesta {n}.", NivelMensaje.Info);
        }
        catch (Exception ex) { Notificar($"No se pudo revisar el historial: {Explicar(ex)}", NivelMensaje.Aviso); }
    }
}
