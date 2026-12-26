using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace Soldadura.App.Imagen;

/// <summary>Escala que el programa del microscopio Nikon dejó escrita en la imagen.</summary>
/// <param name="Optica">Objetivo y zoom legibles, p. ej. «Plan 1x, zoom 1.00x»; vacío si no constan.</param>
internal sealed record EscalaDeImagen(double MmPorPixel, string Optica);

/// <summary>Lee la escala de los metadatos. Solo informa: quien mide decide si la usa.</summary>
internal static partial class LectorMetadatos
{
    // Etiquetas TIFF/EP: resolución en el plano enfocado y su unidad (2 = pulgada, 3 = centímetro).
    private const int Resolucion = 37390, Unidad = 37392, Descripcion = 270;
    private const int AnchoExif = 40962, Objetivo = 42036;

    /// <summary>null si no hay escala fiable: sin metadatos, de otra cámara o imagen redimensionada.</summary>
    public static EscalaDeImagen? LeerEscala(string ruta)
    {
        try
        {
            using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var cuadro = BitmapDecoder.Create(flujo, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            if (cuadro.Metadata is not BitmapMetadata m) return null;
            string raiz = m.Format == "tiff" ? "/ifd" : "/app1/ifd";

            // En una cámara común esa resolución es la del sensor, no la de la pieza: solo sirve la de Nikon con microscopio.
            string texto = Leer(m, $"{raiz}/{{ushort={Descripcion}}}") as string ?? "";
            if (!texto.Contains("Nikon", StringComparison.OrdinalIgnoreCase)
                || !texto.Contains("Microscope", StringComparison.OrdinalIgnoreCase)) return null;

            double? porUnidad = Numero(Leer(m, $"{raiz}/{{ushort={Resolucion}}}"));
            double? mm = Numero(Leer(m, $"{raiz}/{{ushort={Unidad}}}")) switch { 2 => 25.4, 3 => 10, _ => null };
            if (porUnidad is not > 0 || mm is null) return null;

            // Si se recortó o redimensionó después, la escala podría no valer.
            if (Numero(Leer(m, $"{raiz}/exif/{{ushort={AnchoExif}}}")) is double ancho && ancho != cuadro.PixelWidth) return null;

            var partes = new List<string>();
            if (Leer(m, $"{raiz}/exif/{{ushort={Objetivo}}}") is string { Length: > 0 } lente) partes.Add(lente.Trim('\0', ' '));
            if (PatronZoom().Match(texto) is { Success: true } z) partes.Add($"zoom {z.Groups[1].Value}");
            return new EscalaDeImagen(mm.Value / porUnidad.Value, string.Join(", ", partes));
        }
        catch (Exception) { return null; } // metadatos ausentes o rotos: simplemente no hay sugerencia
    }

    [GeneratedRegex(@"Zoom:\s*([\d.,]+x)", RegexOptions.IgnoreCase)]
    private static partial Regex PatronZoom();

    private static object? Leer(BitmapMetadata m, string consulta)
    {
        try { return m.GetQuery(consulta); }
        catch (Exception) { return null; }
    }

    private static double? Numero(object? valor) => valor switch
    {
        null => null,
        ulong r => (uint)(r >> 32) is var d && d != 0 ? (double)(uint)r / d : null, // racional: numerador en la parte baja
        IConvertible c and not string => c.ToDouble(CultureInfo.InvariantCulture),
        _ => null
    };
}
