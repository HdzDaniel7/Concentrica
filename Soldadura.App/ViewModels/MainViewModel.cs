using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Soldadura.App.Visor3D;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.ViewModels;

/// <summary>
/// ViewModel principal, repartido por temas en archivos parciales:
/// Estudio, Muestras, Analisis, Perfiles, Historial, Exportar e Interfaz.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly EstudioRepositorio _repo = new();
    private readonly PerfilRepositorio _perfilRepo = new();
    private readonly ConfiguracionApp _config;
    private readonly IDialogos _dialogos;
    private readonly AlmacenBorrador _borrador;

    private readonly DispatcherTimer _relojAnalisis;
    private readonly DispatcherTimer _relojBorrador;
    private readonly DispatcherTimer _relojFiltro;

    /// <summary>Mayor que 0 mientras el programa (no el usuario) está cambiando datos.</summary>
    private int _suprimir;

    public MainViewModel()
        : this(ConfiguracionApp.Cargar(), new DialogosWindows(), RutaBorradorPorDefecto) { }

    internal MainViewModel(ConfiguracionApp config, IDialogos dialogos, string rutaBorrador)
    {
        _config = config;
        _dialogos = dialogos;
        _borrador = new AlmacenBorrador(rutaBorrador);

        _relojAnalisis = CrearReloj(TimeSpan.FromMilliseconds(300), () => AnalizarAhora());
        _relojBorrador = CrearReloj(TimeSpan.FromSeconds(3), () => _ = GuardarBorradorAsync());
        _relojFiltro = CrearReloj(TimeSpan.FromMilliseconds(250), () => HistorialVista!.Refresh());

        HistorialVista = CollectionViewSource.GetDefaultView(Historial);
        HistorialVista.Filter = CoincideFiltro;

        Visor = new VisorImagenViewModel(this);
        Visor3D = new Visor3DViewModel();
        Tendencia = new TendenciaViewModel(this);
        Muestras.CollectionChanged += AlCambiarColeccion;

        using (SinMarcarCambios())
        {
            if (Application.Current is not null) ThemeManager.Aplicar(_config.TemaOscuro);
            TemaOscuro = _config.TemaOscuro;

            if (Enum.TryParse<ColorMarca>(_config.ColorMarcaMedicion, out var color))
                Visor.ColorMarca = color;

            if (Enum.TryParse<Pagina>(_config.UltimaPagina, out var pagina) && Enum.IsDefined(pagina))
                PaginaActual = pagina;

            RaizHistorial = _config.RaizHistorial;
        }

        HayBorrador = _borrador.Pendiente is not null;
        RefrescarPerfiles();
        RefrescarTodo();
        if (!string.IsNullOrWhiteSpace(RaizHistorial)) _ = RefrescarHistorialAsync();
    }

    private static string RutaBorradorPorDefecto => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Concentrica", "borrador.json");

    public VisorImagenViewModel Visor { get; }
    public Visor3DViewModel Visor3D { get; }
    public TendenciaViewModel Tendencia { get; }
    public ResultadosViewModel Resultados { get; } = new();

    public ObservableCollection<MuestraViewModel> Muestras { get; } = new();
    public ObservableCollection<ResumenEstudio> Historial { get; } = new();
    public ObservableCollection<string> PerfilesDisponibles { get; } = new();

    /// <summary>Vista filtrable del historial (la misma que usa cualquier control ligado a Historial).</summary>
    public ICollectionView HistorialVista { get; }

    private static DispatcherTimer CrearReloj(TimeSpan espera, Action accion)
    {
        var reloj = new DispatcherTimer { Interval = espera };
        reloj.Tick += (_, _) => { reloj.Stop(); accion(); };
        return reloj;
    }

    private static void Reiniciar(DispatcherTimer reloj)
    {
        reloj.Stop();
        reloj.Start();
    }

    private Supresion SinMarcarCambios()
    {
        _suprimir++;
        return new Supresion(this);
    }

    private readonly struct Supresion(MainViewModel vm) : IDisposable
    {
        public void Dispose() => vm._suprimir--;
    }
}
