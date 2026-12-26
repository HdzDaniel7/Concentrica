using System.IO;
using System.Windows.Media.Imaging;

namespace Soldadura.App.Imagen;

/// <summary>Resultado de abrir una imagen: la imagen congelada, o un mensaje legible si no se pudo.</summary>
/// <param name="AnchoOriginal">Ancho del archivo en píxeles (aunque se decodifique reducido).</param>
/// <param name="AltoOriginal">Alto del archivo en píxeles.</param>
internal sealed record ResultadoCarga(BitmapSource? Imagen, string? Error, int AnchoOriginal, int AltoOriginal);

/// <summary>
/// Único punto de apertura de imágenes del visor, las miniaturas y el overlay. No bloquea el archivo
/// y nunca lanza por un archivo dañado. La orientación EXIF se ignora a propósito (igual en todos los
/// consumidores), de modo que las coordenadas de las marcas son siempre píxeles del archivo.
/// </summary>
internal static class CargadorImagen
{
    /// <param name="ladoMaximo">Si &gt; 0, decodifica reducida para que el lado mayor no lo supere.</param>
    /// <param name="altoMiniatura">Si &gt; 0, decodifica con ese alto (miniaturas).</param>
    public static ResultadoCarga Cargar(string ruta, int ladoMaximo = 0, int altoMiniatura = 0)
    {
        try
        {
            using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            try
            {
                return Decodificar(flujo, ladoMaximo, altoMiniatura, BitmapCreateOptions.None);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Algunos JPEG/TIFF traen un perfil de color roto: se reintenta sin él.
                flujo.Position = 0;
                return Decodificar(flujo, ladoMaximo, altoMiniatura, BitmapCreateOptions.IgnoreColorProfile);
            }
        }
        catch (FileNotFoundException) { return Fallo(ruta, "el archivo ya no existe"); }
        catch (DirectoryNotFoundException) { return Fallo(ruta, "la carpeta ya no existe"); }
        catch (UnauthorizedAccessException) { return Fallo(ruta, "no hay permiso para leerlo"); }
        catch (IOException) { return Fallo(ruta, "no se pudo leer (¿en uso o sin conexión?)"); }
        catch (OutOfMemoryException) { return Fallo(ruta, "es demasiado grande para la memoria disponible"); }
        catch (Exception)
        {
            return Fallo(ruta, BuscadorImagenes.RequiereExtensionDeWindows(ruta)
                ? "está dañada o falta la extensión de Windows para este formato (Microsoft Store); también puedes convertirla a PNG o JPG"
                : "el archivo está dañado o no es una imagen compatible");
        }
    }

    private static ResultadoCarga Fallo(string ruta, string motivo) =>
        new(null, $"No se pudo abrir «{Path.GetFileName(ruta)}»: {motivo}.", 0, 0);

    private static ResultadoCarga Decodificar(Stream flujo, int ladoMaximo, int altoMiniatura, BitmapCreateOptions opciones)
    {
        // Primero solo la cabecera, para conocer el tamaño real sin decodificar.
        var cabecera = BitmapDecoder.Create(flujo, opciones | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int ancho = cabecera.Frames[0].PixelWidth, alto = cabecera.Frames[0].PixelHeight;
        flujo.Position = 0;

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.CreateOptions = opciones;
        bmp.StreamSource = flujo;
        if (altoMiniatura > 0 && alto > altoMiniatura)
            bmp.DecodePixelHeight = altoMiniatura;
        else if (ladoMaximo > 0 && Math.Max(ancho, alto) > ladoMaximo)
        {
            if (ancho >= alto) bmp.DecodePixelWidth = ladoMaximo;
            else bmp.DecodePixelHeight = ladoMaximo;
        }
        bmp.EndInit();
        bmp.Freeze();
        return new ResultadoCarga(bmp, null, ancho, alto);
    }
}
