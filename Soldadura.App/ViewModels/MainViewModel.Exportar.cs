using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Modelo;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.ViewModels;

/// <summary>Guardado en el historial y exportación (CSV, JSON, PDF).</summary>
public partial class MainViewModel
{
    [RelayCommand]
    private Task GuardarAsync() => GuardarEstudioAsync(enSegundoPlano: true);

    /// <param name="enSegundoPlano">
    /// false = todo en el hilo actual, sin ceder el control (para preguntar al cerrar o cambiar de estudio).
    /// </param>
    private async Task<bool> GuardarEstudioAsync(bool enSegundoPlano)
    {
        if (EstaOcupado()) return false;
        if (string.IsNullOrWhiteSpace(IdPieza))
        {
            Notificar("Falta el Id de pieza.", NivelMensaje.Aviso);
            PaginaActual = Pagina.Preparar;
            return false;
        }
        if (string.IsNullOrWhiteSpace(RaizHistorial)) ElegirRaiz();
        if (string.IsNullOrWhiteSpace(RaizHistorial)) return false;

        Ocupado = true;
        try
        {
            string raiz = RaizHistorial;
            var estudio = ConstruirEstudioActual();

            if (_repo.ExisteOtroEstudio(raiz, estudio, _carpetaActual))
            {
                int libre = _repo.SiguientePuesta(raiz, estudio.IdPieza);
                switch (_dialogos.PreguntarSiNoCancelar(
                    $"Ya existe otro estudio guardado de «{estudio.IdPieza}», puesta {estudio.NumeroPuesta}, con esa fecha.\n\n"
                    + $"Sí = sobrescribirlo\nNo = guardar como puesta {libre}\nCancelar = no guardar", "Estudio existente"))
                {
                    case RespuestaDialogo.No:
                        NumeroPuesta = libre;
                        estudio = ConstruirEstudioActual();
                        break;
                    case RespuestaDialogo.Cancelar:
                        return false;
                }
            }

            long version = _version;
            var filas = Muestras.ToList(); // mismo orden que estudio.Muestras
            var originales = filas.Select(f => f.RutaImagen).ToList();

            string carpeta = enSegundoPlano
                ? await Task.Run(() => _repo.Guardar(raiz, estudio))
                : _repo.Guardar(raiz, estudio);
            _carpetaActual = carpeta;

            int fallidos = await GenerarOverlaysAsync(carpeta, estudio, enSegundoPlano);

            using (SinMarcarCambios())
            {
                for (int i = 0; i < filas.Count; i++)
                {
                    filas[i].CarpetaBase = carpeta;
                    if (filas[i].RutaImagen != originales[i]) continue; // cambió mientras se guardaba
                    filas[i].RutaImagen = estudio.Muestras[i].RutaImagen;
                    filas[i].RutaOverlay = estudio.Muestras[i].RutaOverlay;
                }
            }

            if (version == _version) DarPorGuardado();

            if (fallidos > 0)
                Notificar($"Guardado en {carpeta}, pero no se pudieron generar {fallidos} imagen(es) con marcas.", NivelMensaje.Aviso);
            else
                Notificar($"Guardado en {carpeta}", NivelMensaje.Ok);

            if (enSegundoPlano) await RefrescarHistorialAsync();
            return true;
        }
        catch (Exception ex)
        {
            Notificar($"No se pudo guardar: {Explicar(ex)}", NivelMensaje.Error);
            return false;
        }
        finally { Ocupado = false; }
    }

    /// <summary>
    /// Dibuja las marcas sobre cada imagen. Se queda en el hilo de la interfaz (es dibujo WPF),
    /// cediéndolo entre imágenes. Devuelve cuántas fallaron.
    /// </summary>
    private async Task<int> GenerarOverlaysAsync(string carpeta, Estudio estudio, bool ceder)
    {
        int fallidos = 0;
        bool generado = false;
        var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var m in estudio.Muestras)
        {
            if (m.RutaImagen is null || m.MarcasMedicion is null) continue;
            string rutaImagen = Path.Combine(carpeta, m.RutaImagen);
            if (!File.Exists(rutaImagen)) continue;

            string baseNombre = $"muestra{m.NumeroMuestra:00}_{Path.GetFileNameWithoutExtension(rutaImagen)}";
            string nombre = baseNombre + "_overlay.png";
            for (int i = 2; !nombres.Add(nombre); i++) nombre = $"{baseNombre}_{i}_overlay.png";

            if (ceder && Application.Current is not null) await Dispatcher.Yield(DispatcherPriority.Background);
            try
            {
                OverlayGenerator.Generar(rutaImagen, m.MarcasMedicion,
                    Path.Combine(carpeta, EstudioRepositorio.CarpetaOverlays, nombre), Visor.ColorMarcaMedia);
                m.RutaOverlay = Path.Combine(EstudioRepositorio.CarpetaOverlays, nombre);
                generado = true;
            }
            catch (Exception) { fallidos++; }
        }

        if (generado) _repo.ActualizarDatos(carpeta, estudio);
        return fallidos;
    }

    // ── Exportar ─────────────────────────────────────────────────────────────────

    /// <summary>La vista 3D puede no existir todavía: la ventana asigna cómo crearla fuera de pantalla.</summary>
    internal Func<byte[]?>? CapturarSinVista { get; set; }

    internal byte[]? CapturarVista3D() => Visor3D.ObtenerSnapshot is { } captura ? captura() : CapturarSinVista?.Invoke();

    [RelayCommand]
    private Task ExportarCsvAsync() => ExportarAsync("Exportar muestras a CSV", "CSV (*.csv)|*.csv", "csv", () =>
    {
        var estudio = ConstruirEstudioActual();
        return ruta => ArchivoSeguro.EscribirTexto(ruta, ExportadorCsv.MuestrasACsv(estudio), new UTF8Encoding(true));
    });

    [RelayCommand]
    private Task ExportarJsonAsync() => ExportarAsync("Exportar estudio a JSON", "JSON (*.json)|*.json", "json", () =>
    {
        var estudio = ConstruirEstudioActual();
        return ruta => ArchivoSeguro.EscribirTexto(ruta, EstudioJson.Guardar(estudio), new UTF8Encoding(true));
    });

    [RelayCommand]
    private Task ExportarPdfAsync() => ExportarAsync("Generar reporte PDF", "PDF (*.pdf)|*.pdf", "pdf", () =>
    {
        AnalizarAhora();
        if (!Resultados.HayResultados)
        {
            Notificar($"No se puede generar el reporte. {Resultados.MensajeSinResultados}", NivelMensaje.Aviso);
            return null;
        }
        var (estudio, analisis, veredicto, avisos) = CalcularAnalisis();
        byte[]? render3d = CapturarVista3D(); // en el hilo de la interfaz
        bool circular = Circular;
        string? carpeta = _carpetaActual;
        return ruta => ReportePdf.Generar(ruta, estudio, analisis, veredicto, circular, carpeta, render3d, avisos);
    });

    /// <summary>
    /// <paramref name="preparar"/> toma la instantánea en el hilo de la interfaz y devuelve la
    /// escritura, que corre en segundo plano.
    /// </summary>
    private async Task ExportarAsync(string titulo, string filtro, string extension, Func<Action<string>?> preparar)
    {
        if (EstaOcupado()) return;
        if (Muestras.Count == 0) { Notificar("No hay muestras que exportar.", NivelMensaje.Aviso); return; }

        Ocupado = true;
        try
        {
            string pieza = string.IsNullOrWhiteSpace(IdPieza) ? "estudio" : IdPieza;
            string sugerido = $"{EstudioRepositorio.Sanear(pieza)}_Puesta{NumeroPuesta}_{Fecha:yyyy-MM-dd}.{extension}";
            if (_dialogos.ElegirDestino(titulo, filtro, sugerido) is not { } ruta) return;
            if (preparar() is not { } escribir) return;

            await Task.Run(() => escribir(ruta));
            Notificar($"Exportado: {ruta}", NivelMensaje.Ok);
            if (_dialogos.Confirmar("¿Abrir el archivo ahora?", "Exportación lista")) _dialogos.Abrir(ruta);
        }
        catch (Exception ex) { Notificar($"No se pudo exportar: {Explicar(ex)}", NivelMensaje.Error); }
        finally { Ocupado = false; }
    }
}
