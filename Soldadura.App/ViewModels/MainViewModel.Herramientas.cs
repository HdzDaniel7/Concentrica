using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.ViewModels;

/// <summary>Página de herramientas, renombrado de estudios y plantillas, y tamaño del texto.</summary>
public partial class MainViewModel
{
    private HerramientasViewModel? _herramientas;

    /// <summary>Se crea al usarla por primera vez.</summary>
    public HerramientasViewModel Herramientas => _herramientas ??= new HerramientasViewModel(this, _dialogos);

    internal string? CarpetaActual => _carpetaActual;

    /// <summary>Al entrar en la página: recalcula lo pendiente y refresca la herramienta visible.</summary>
    internal void ActualizarHerramientas()
    {
        if (_relojAnalisis.IsEnabled) AnalizarAhora();
        Herramientas.Actualizar();
    }

    // ── Renombrar estudio ────────────────────────────────────────────────────────

    private ResumenEstudio? _porRenombrar;

    [ObservableProperty] private bool _renombrando;
    [ObservableProperty] private string _renombrarId = "";
    [ObservableProperty] private string _renombrarPuesta = "";
    [ObservableProperty] private DateTime _renombrarFecha = DateTime.Today;
    [ObservableProperty] private string _renombrarError = "";
    [ObservableProperty] private string _renombrarTitulo = "";

    partial void OnHistorialSeleccionadoChanged(ResumenEstudio? value) => Renombrando = false;

    [RelayCommand]
    private void EmpezarRenombrar()
    {
        if (HistorialSeleccionado is not { } r)
        {
            Notificar("Selecciona un estudio de la lista.", NivelMensaje.Aviso);
            return;
        }
        _porRenombrar = r;
        RenombrarTitulo = $"Renombrar {r.IdPieza} · puesta {r.NumeroPuesta}";
        RenombrarId = r.IdPieza;
        RenombrarPuesta = r.NumeroPuesta.ToString();
        RenombrarFecha = r.Fecha.Date;
        RenombrarError = "";
        Renombrando = true;
    }

    [RelayCommand]
    private void CancelarRenombrar() => Renombrando = false;

    [RelayCommand]
    private void ConfirmarRenombrar()
    {
        if (EstaOcupado() || _porRenombrar is not { } r) return;
        if (!int.TryParse(RenombrarPuesta.Trim(), out int puesta) || puesta < 1)
        {
            RenombrarError = "El número de puesta debe ser 1 o mayor.";
            return;
        }

        bool abierto = _carpetaActual is not null && string.Equals(
            Path.GetFullPath(_carpetaActual), Path.GetFullPath(r.Carpeta), StringComparison.OrdinalIgnoreCase);
        if (abierto && HayCambios)
        {
            RenombrarError = "Este estudio está abierto con cambios sin guardar. Guárdalo primero.";
            return;
        }

        try
        {
            string nueva = _repo.Renombrar(RaizHistorial, r.Carpeta, RenombrarId, puesta, RenombrarFecha);
            Renombrando = false;
            if (abierto)
            {
                // El visor no debe seguir apuntando a un archivo que ya se movió.
                if (Visor.RutaSeleccionada?.StartsWith(r.Carpeta + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) == true)
                    Visor.RutaSeleccionada = null;
                AplicarEstudio(_repo.Cargar(nueva), nueva);
            }
            _ = RefrescarHistorialAsync();
            Notificar("Estudio renombrado.", NivelMensaje.Ok);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            RenombrarError = ex.Message;
        }
        catch (Exception ex)
        {
            RenombrarError = $"No se pudo renombrar: {Explicar(ex)} El estudio quedó como estaba.";
        }
    }

    // ── Renombrar plantilla ──────────────────────────────────────────────────────

    [ObservableProperty] private bool _renombrandoPerfil;
    [ObservableProperty] private string _nuevoNombrePerfil = "";

    partial void OnPerfilSeleccionadoChanging(string? value) => RenombrandoPerfil = false;

    [RelayCommand]
    private void EmpezarRenombrarPerfil()
    {
        if (PerfilSeleccionado is null)
        {
            Notificar("Selecciona una plantilla en la lista.", NivelMensaje.Aviso);
            return;
        }
        NuevoNombrePerfil = PerfilSeleccionado;
        RenombrandoPerfil = true;
    }

    [RelayCommand]
    private void CancelarRenombrarPerfil() => RenombrandoPerfil = false;

    [RelayCommand]
    private void ConfirmarRenombrarPerfil()
    {
        if (PerfilSeleccionado is not { } anterior) return;
        string nuevo = NuevoNombrePerfil.Trim();
        try
        {
            _perfilRepo.Renombrar(RaizHistorial, anterior, nuevo);
            if (_perfilCargado == anterior) _perfilCargado = nuevo;
            if (NombrePerfil == anterior) NombrePerfil = nuevo;
            RefrescarPerfiles();
            using (SinMarcarCambios()) PerfilSeleccionado = nuevo;
            RenombrandoPerfil = false;
            Notificar("Plantilla renombrada. Los estudios ya guardados conservan el nombre anterior.", NivelMensaje.Ok);
        }
        catch (Exception ex) { Notificar($"No se pudo renombrar la plantilla: {Explicar(ex)}", NivelMensaje.Error); }
    }

    // ── Tamaño del texto ─────────────────────────────────────────────────────────

    private static readonly (double Escala, string Nombre)[] Tamanos =
        [(1.0, "Normal"), (1.15, "Grande"), (1.3, "Muy grande")];

    private int IndiceTamano => Math.Max(0, Array.FindIndex(Tamanos, t => Math.Abs(t.Escala - _config.TamanoTexto) < 0.01));

    public double EscalaTexto => Tamanos[IndiceTamano].Escala;

    public string TextoTamano => $"Texto: {Tamanos[IndiceTamano].Nombre}";

    [RelayCommand]
    private void CambiarTamanoTexto()
    {
        _config.TamanoTexto = Tamanos[(IndiceTamano + 1) % Tamanos.Length].Escala;
        _config.Guardar();
        OnPropertyChanged(nameof(EscalaTexto));
        OnPropertyChanged(nameof(TextoTamano));
    }
}
