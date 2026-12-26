using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.App.Controls;

namespace Soldadura.App.ViewModels;

/// <summary>Navegación, mensajes, tema, ventanas auxiliares y geometría de la ventana.</summary>
public partial class MainViewModel
{
    private ModelosReferenciaWindow? _ventanaModelos;

    // ── Páginas ──────────────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SiguienteCommand))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand))]
    private Pagina _paginaActual = Pagina.Estudios;

    [RelayCommand]
    private void IrAPagina(Pagina pagina) => PaginaActual = pagina;

    [RelayCommand(CanExecute = nameof(PuedeAvanzar))]
    private void Siguiente() => PaginaActual++;

    private bool PuedeAvanzar() => PaginaActual is Pagina.Preparar or Pagina.Medir;

    [RelayCommand(CanExecute = nameof(PuedeRetroceder))]
    private void Anterior() => PaginaActual--;

    private bool PuedeRetroceder() => PaginaActual is Pagina.Medir or Pagina.Resultados;

    /// <summary>Nombre del campo que la vista debe resaltar (al enfocar una ayuda o diagrama).</summary>
    [ObservableProperty] private string _campoResaltado = "";

    // ── Estado de cada paso (barra de navegación) ────────────────────────────────

    [ObservableProperty] private bool _prepararCompleto;
    [ObservableProperty] private bool _medirCompleto;
    [ObservableProperty] private bool _resultadosListos;
    [ObservableProperty] private string _resumenPreparar = "";
    [ObservableProperty] private string _resumenMedir = "";
    [ObservableProperty] private string _resumenResultados = "";
    [ObservableProperty] private string _errorPreparar = "";

    // ── Mensajes ─────────────────────────────────────────────────────────────────

    [ObservableProperty] private string _estado = "";
    [ObservableProperty] private NivelMensaje _estadoNivel = NivelMensaje.Info;

    /// <summary>true mientras se guarda o exporta.</summary>
    [ObservableProperty] private bool _ocupado;

    public void Notificar(string mensaje, NivelMensaje nivel)
    {
        EstadoNivel = nivel;
        Estado = mensaje;
    }

    /// <summary>Traduce una excepción de archivo o análisis a algo que el usuario pueda resolver.</summary>
    internal static string Explicar(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "no hay permiso para escribir o leer en esa ubicación.",
        DirectoryNotFoundException or FileNotFoundException => "el archivo o la carpeta ya no existe.",
        // 32 y 33 = archivo en uso o bloqueado por otro proceso.
        IOException io when (io.HResult & 0xFFFF) is 32 or 33 => "el archivo está abierto en otro programa; ciérralo e inténtalo de nuevo.",
        JsonException or FormatException or InvalidDataException => "el archivo está dañado o no es de Concéntrica.",
        _ => ex.Message
    };

    // ── Tema ─────────────────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TexToTema))]
    private bool _temaOscuro;

    public string TexToTema => TemaOscuro ? "Tema claro" : "Tema oscuro";

    [RelayCommand]
    private void CambiarTema()
    {
        TemaOscuro = !TemaOscuro;
        if (Application.Current is not null) ThemeManager.Aplicar(TemaOscuro);
        _config.TemaOscuro = TemaOscuro;
        _config.Guardar();
    }

    /// <summary>Persiste el color de marcas de medición elegido en el visor.</summary>
    internal IDialogos Dialogos => _dialogos;

    internal string? UltimaCarpetaImagenes => _config.UltimaCarpetaImagenes;

    internal void RecordarCarpetaImagenes(string carpeta)
    {
        if (_config.UltimaCarpetaImagenes == carpeta) return;
        _config.UltimaCarpetaImagenes = carpeta;
        _config.Guardar();
    }

    internal bool GuiaMarcasVisible => _config.GuiaMarcas;

    internal void PersistirGuia(bool visible)
    {
        if (_config.GuiaMarcas == visible) return;
        _config.GuiaMarcas = visible;
        _config.Guardar();
    }

    public void PersistirColorMarca(string nombre)
    {
        if (_config.ColorMarcaMedicion == nombre) return;
        _config.ColorMarcaMedicion = nombre;
        _config.Guardar();
    }

    // ── Ventanas de ayuda ────────────────────────────────────────────────────────

    [RelayCommand]
    private void VerModelosReferencia()
    {
        if (_ventanaModelos is { IsVisible: true })
        {
            _ventanaModelos.Activate();
            return;
        }
        _ventanaModelos = new ModelosReferenciaWindow { Owner = Application.Current?.MainWindow };
        _ventanaModelos.Show();
    }

    // ── Geometría de la ventana ──────────────────────────────────────────────────

    internal void RestaurarVentana(Window ventana)
    {
        if (_config.Ventana is not { } g) return;
        var pantalla = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var r = ConfiguracionApp.AjustarAPantalla(new Rect(g.Izquierda, g.Arriba, g.Ancho, g.Alto), pantalla);
        ventana.WindowStartupLocation = WindowStartupLocation.Manual;
        (ventana.Left, ventana.Top, ventana.Width, ventana.Height) = (r.X, r.Y, r.Width, r.Height);
        if (g.Maximizada) ventana.WindowState = WindowState.Maximized;
    }

    internal void RecordarVentana(Window ventana)
    {
        var r = ventana.WindowState == WindowState.Normal
            ? new Rect(ventana.Left, ventana.Top, ventana.ActualWidth, ventana.ActualHeight)
            : ventana.RestoreBounds;
        if (r.IsEmpty) return;
        _config.Ventana = new GeometriaVentana(r.X, r.Y, r.Width, r.Height,
            ventana.WindowState == WindowState.Maximized);
        _config.Guardar();
    }
}
