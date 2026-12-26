using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Soldadura.Core.Persistencia;

namespace Soldadura.App;

/// <summary>Posición y tamaño de la ventana principal.</summary>
internal sealed record GeometriaVentana(double Izquierda, double Arriba, double Ancho, double Alto, bool Maximizada);

/// <summary>
/// Configuración persistida entre sesiones en %LOCALAPPDATA%\Concentrica\config.json.
/// Todo lo que se guarda aquí debe ser información de entorno del usuario (rutas, preferencias de UI),
/// nunca datos de estudio (esos van en el historial de carpetas).
/// </summary>
internal sealed class ConfiguracionApp
{
    public string RaizHistorial { get; set; } = "";

    /// <summary>Última carpeta de imágenes abierta: punto de partida de los diálogos.</summary>
    public string? UltimaCarpetaImagenes { get; set; }

    /// <summary>true = tema oscuro; false = tema claro (default).</summary>
    public bool TemaOscuro { get; set; } = false;

    /// <summary>Color elegido para los marcadores de medición (nombre del enum ColorMarca).</summary>
    public string ColorMarcaMedicion { get; set; } = "Amarillo";

    /// <summary>Guía de puntos sobre la imagen al medir.</summary>
    public bool GuiaMarcas { get; set; } = true;

    public GeometriaVentana? Ventana { get; set; }

    /// <summary>Archivo del que se cargó y donde se guarda.</summary>
    [JsonIgnore]
    public string Ruta { get; private set; } = RutaPorDefecto;

    private static string RutaPorDefecto => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Concentrica", "config.json");

    public static ConfiguracionApp Cargar(string? ruta = null)
    {
        ruta ??= RutaPorDefecto;
        try
        {
            if (File.Exists(ruta))
            {
                var config = JsonSerializer.Deserialize<ConfiguracionApp>(File.ReadAllText(ruta)) ?? new();
                config.Ruta = ruta;
                config.RaizHistorial ??= "";
                return config;
            }
        }
        catch (JsonException)
        {
            // Se aparta para no perderlo y poder revisarlo.
            try { File.Move(ruta, ruta + ".bak", overwrite: true); } catch (Exception) { }
        }
        catch (Exception) { }
        return new() { Ruta = ruta };
    }

    public void Guardar()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Ruta)!);
            ArchivoSeguro.EscribirTexto(Ruta, JsonSerializer.Serialize(this,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { } // una preferencia que no se guarda no debe interrumpir el trabajo
    }

    /// <summary>Recorta y desplaza la ventana para que quede dentro de la pantalla visible.</summary>
    public static Rect AjustarAPantalla(Rect ventana, Rect pantalla)
    {
        double ancho = Math.Clamp(ventana.Width, Math.Min(640, pantalla.Width), pantalla.Width);
        double alto = Math.Clamp(ventana.Height, Math.Min(480, pantalla.Height), pantalla.Height);
        double x = Math.Clamp(ventana.X, pantalla.Left, pantalla.Right - ancho);
        double y = Math.Clamp(ventana.Y, pantalla.Top, pantalla.Bottom - alto);
        return new Rect(x, y, ancho, alto);
    }

    /// <summary>Escala de toda la ventana: 1, 1.15 o 1.3.</summary>
    public double TamanoTexto { get; set; } = 1.0;
}
