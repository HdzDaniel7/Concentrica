using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Analisis;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.ViewModels;

/// <summary>Carpeta raíz, historial de estudios y aprendizaje foco↔Z.</summary>
public partial class MainViewModel
{
    private int _peticionHistorial;

    [ObservableProperty] private string _raizHistorial = "";
    [ObservableProperty] private ResumenEstudio? _historialSeleccionado;
    [ObservableProperty] private string _filtroHistorial = "";

    [ObservableProperty] private bool _cargandoHistorial;
    /// <summary>Carpetas que no se pudieron leer; vacío si todo se leyó.</summary>
    [ObservableProperty] private string _avisoHistorial = "";

    partial void OnFiltroHistorialChanged(string value) => Reiniciar(_relojFiltro);

    /// <summary>Todas las palabras deben aparecer en pieza, zona, puesta o fecha.</summary>
    private bool CoincideFiltro(object item)
    {
        if (string.IsNullOrWhiteSpace(FiltroHistorial) || item is not ResumenEstudio r) return true;
        string texto = string.Create(CultureInfo.InvariantCulture,
            $"{r.IdPieza} {r.ZonaPieza} puesta{r.NumeroPuesta} puesta {r.NumeroPuesta} {r.Fecha:yyyy-MM-dd} {r.Fecha:dd/MM/yyyy}");
        return FiltroHistorial.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(p => texto.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    [RelayCommand]
    private void ElegirRaiz()
    {
        try
        {
            if (_dialogos.ElegirCarpeta("Elige la carpeta raíz del historial") is not { } carpeta) return;
            RaizHistorial = carpeta;
            _config.RaizHistorial = carpeta;
            _config.Guardar();
            RefrescarPerfiles();
            _ = RefrescarHistorialAsync();
        }
        catch (Exception ex) { Notificar($"No se pudo usar la carpeta: {Explicar(ex)}", NivelMensaje.Error); }
    }

    [RelayCommand]
    private async Task RefrescarHistorialAsync()
    {
        int peticion = ++_peticionHistorial;
        string raiz = RaizHistorial;
        AvisoHistorial = "";
        if (string.IsNullOrWhiteSpace(raiz)) { Historial.Clear(); CargandoHistorial = false; return; }
        CargandoHistorial = true;
        try
        {
            var lista = await Task.Run(() => _repo.Listar(raiz));
            if (peticion != _peticionHistorial) return; // llegó una petición más reciente

            Historial.Clear();
            foreach (var r in lista) Historial.Add(r);

            int ilegibles = _repo.CarpetasIlegibles.Count;
            if (ilegibles > 0)
            {
                AvisoHistorial = $"{ilegibles} carpeta(s) del historial no se pudieron leer: {string.Join(", ", _repo.CarpetasIlegibles.Take(3))}";
                Notificar(AvisoHistorial, NivelMensaje.Aviso);
            }
        }
        catch (Exception ex) { Notificar($"No se pudo leer el historial: {Explicar(ex)}", NivelMensaje.Error); }
        finally { if (peticion == _peticionHistorial) CargandoHistorial = false; }
    }

    [RelayCommand]
    private void AbrirEstudio()
    {
        if (EstaOcupado() || HistorialSeleccionado is not { } resumen) return;
        try
        {
            // Primero se lee: si está dañado, no se pierde lo que hay en pantalla.
            var estudio = _repo.Cargar(resumen.Carpeta);
            if (!ConfirmarDescartarCambios()) return;

            AplicarEstudio(estudio, resumen.Carpeta);
            PaginaActual = Resultados.HayResultados ? Pagina.Resultados : Pagina.Medir;
            if (estudio.Tipo is null) Notificar(AvisoVersionAnterior, NivelMensaje.Aviso);
            else Notificar($"Abierto: {estudio.IdPieza} / puesta {estudio.NumeroPuesta}", NivelMensaje.Ok);
        }
        catch (Exception ex) { Notificar($"No se pudo abrir el estudio: {Explicar(ex)}", NivelMensaje.Error); }
    }

    /// <summary>Abre en el Explorador la carpeta indicada, la seleccionada, la actual o la raíz.</summary>
    [RelayCommand]
    private void AbrirCarpeta(ResumenEstudio? resumen)
    {
        string? carpeta = resumen?.Carpeta ?? HistorialSeleccionado?.Carpeta ?? _carpetaActual ?? RaizHistorial;
        if (string.IsNullOrWhiteSpace(carpeta) || !Directory.Exists(carpeta))
        {
            Notificar("La carpeta no existe todavía.", NivelMensaje.Aviso);
            return;
        }
        try { _dialogos.Abrir(carpeta); }
        catch (Exception ex) { Notificar($"No se pudo abrir la carpeta: {Explicar(ex)}", NivelMensaje.Error); }
    }

    // ── Aprendizaje del coeficiente foco↔Z ───────────────────────────────────────

    [RelayCommand]
    private async Task AprenderCoefFocoZAsync()
    {
        if (string.IsNullOrWhiteSpace(RaizHistorial) || string.IsNullOrWhiteSpace(IdPieza))
        {
            Notificar("Establece la carpeta raíz y el Id de pieza antes de aprender el coeficiente.", NivelMensaje.Aviso);
            return;
        }

        string raiz = RaizHistorial, pieza = IdPieza;
        var tipo = Tipo;
        try
        {
            var serie = await Task.Run(() =>
            {
                var puntos = new List<(int puesta, double? ajusteZ, double profundidadMedia)>();
                foreach (var res in _repo.Listar(raiz).Where(r => r.IdPieza == pieza))
                {
                    try
                    {
                        var estudio = _repo.Cargar(res.Carpeta);
                        var medidas = estudio.Muestras.Where(m => m.Profundidad > 0).ToList();
                        if (medidas.Count == 0 || estudio.ConstruirPerfil().Tipo != tipo) continue;
                        puntos.Add((estudio.NumeroPuesta, estudio.AjusteAplicado?.Z, medidas.Average(m => m.Profundidad)));
                    }
                    catch (Exception) { /* estudio dañado o bloqueado: el historial ya lo señala */ }
                }
                return puntos;
            });

            var resultado = MotorAprendizajeFoco.Aprender(serie);
            if (resultado.CoefFocoZ is double c)
            {
                CoefFocoZ = c;
                Notificar($"{resultado.Mensaje} Aplicado al perfil; guarda la plantilla para conservarlo.", NivelMensaje.Ok);
            }
            else Notificar(resultado.Mensaje, NivelMensaje.Aviso);
        }
        catch (Exception ex) { Notificar($"No se pudo aprender el coeficiente: {Explicar(ex)}", NivelMensaje.Error); }
    }
}
