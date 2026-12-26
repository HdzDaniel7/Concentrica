using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Soldadura.App.Imagen;
using Soldadura.Core.Imagen;

namespace Soldadura.App;

/// <summary>
/// Genera un PNG con las marcas de medición superpuestas sobre la imagen del microscopio.
/// Dibuja la recta del datum (amarillo, discontinua) y la recta de superficie (verde),
/// ambas extendidas a los bordes de la imagen. Las dimensiones perpendiculares
/// (bordes→datum, fondo/corona→superficie) se dibujan con anotaciones en mm.
/// Las imágenes muy grandes se reducen; los mm se calculan siempre con los píxeles originales.
/// </summary>
internal static class OverlayGenerator
{
    private const int LadoMaximo = 2400;
    private static readonly Typeface _fuente = new("Consolas");

    /// <summary>Tamaños de trazo y texto, proporcionales a la imagen de salida.</summary>
    private readonly record struct Estilo(double Factor, double Trazo, double Texto, double Cruz, double Ancho, double Alto, double EscalaMm);

    /// <param name="colorMarcas">
    /// Si se indica, las cruces de los 8 puntos usan ese color (elegido por el usuario);
    /// las rectas y cotas conservan sus colores semánticos. null = colores por tipo.
    /// </param>
    public static void Generar(string rutaImagen, MarcasMedicion marcas, string rutaSalida,
        Color? colorMarcas = null)
    {
        var carga = CargadorImagen.Cargar(rutaImagen, ladoMaximo: LadoMaximo);
        if (carga.Imagen is not { } bmp) throw new InvalidDataException(carga.Error);

        int w = bmp.PixelWidth, h = bmp.PixelHeight;
        double u = Math.Max(w, h) / 1000.0;
        var e = new Estilo((double)w / carga.AnchoOriginal, Math.Max(1.2, 2 * u), Math.Max(10, 16 * u),
            Math.Max(5, 8 * u), w, h, marcas.EscalaMmPorPixel);

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(bmp, new Rect(0, 0, w, h));

            if (marcas.DatumA is { } da && marcas.DatumB is { } db)
            {
                Point a = P(da, e), b = P(db, e);
                if (GeometriaOverlay.Extender(a, b, w, h) is (var p1, var p2))
                    dc.DrawLine(new Pen(Brushes.Yellow, e.Trazo) { DashStyle = DashStyles.Dash }, p1, p2);

                DibujarCota(dc, marcas.BordeCercano, a, b, Brushes.Orange, "BC", e);
                DibujarCota(dc, marcas.BordeLejano, a, b, Brushes.Orange, "BL", e);
            }

            if (marcas.SuperficieA is { } sa && marcas.SuperficieB is { } sb)
            {
                Point a = P(sa, e), b = P(sb, e);
                if (GeometriaOverlay.Extender(a, b, w, h) is (var p1, var p2))
                    dc.DrawLine(new Pen(Brushes.Lime, e.Trazo), p1, p2);

                DibujarCota(dc, marcas.Fondo, a, b, Brushes.Cyan, "P", e);
                DibujarCota(dc, marcas.Corona, a, b, Brushes.Magenta, "E", e);
            }

            // Cruces: si el usuario eligió un color, todas lo usan; si no, color por tipo.
            Brush? elegido = colorMarcas is Color c ? new SolidColorBrush(c) : null;
            DibujarCruz(dc, marcas.DatumA, elegido ?? Brushes.Yellow, e);
            DibujarCruz(dc, marcas.DatumB, elegido ?? Brushes.Yellow, e);
            DibujarCruz(dc, marcas.SuperficieA, elegido ?? Brushes.Lime, e);
            DibujarCruz(dc, marcas.SuperficieB, elegido ?? Brushes.Lime, e);
            DibujarCruz(dc, marcas.BordeCercano, elegido ?? Brushes.Orange, e);
            DibujarCruz(dc, marcas.BordeLejano, elegido ?? Brushes.Orange, e);
            DibujarCruz(dc, marcas.Fondo, elegido ?? Brushes.Cyan, e);
            DibujarCruz(dc, marcas.Corona, elegido ?? Brushes.Magenta, e);
        }

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        Directory.CreateDirectory(Path.GetDirectoryName(rutaSalida)!);
        string temporal = $"{rutaSalida}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = File.Create(temporal))
                encoder.Save(stream);
            File.Move(temporal, rutaSalida, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporal)) File.Delete(temporal);
        }
    }

    /// <summary>Punto en coordenadas de la imagen de salida.</summary>
    private static Point P(Punto2D p, Estilo e) => new(p.X * e.Factor, p.Y * e.Factor);

    private static void DibujarCota(DrawingContext dc, Punto2D? marca, Point a, Point b,
        Brush color, string prefijo, Estilo e)
    {
        if (marca is not { } m) return;
        Point pm = P(m, e);
        Point pie = GeometriaOverlay.Pie(pm, a, b);
        var pen = new Pen(color, e.Trazo * 0.75);
        dc.DrawLine(pen, pm, pie);

        Vector d = b - a;
        if (d.Length > 1e-9)
        {
            var n = new Vector(-d.Y, d.X) / d.Length * e.Cruz;
            dc.DrawLine(pen, pie + n, pie - n);
        }

        if (e.EscalaMm > 0)
        {
            double mm = (pm - pie).Length / e.Factor * e.EscalaMm;
            DibujarEtiqueta(dc, pm + (pie - pm) * 0.5,
                string.Create(CultureInfo.InvariantCulture, $"{prefijo} {mm:F3} mm"), color, e);
        }
    }

    private static void DibujarCruz(DrawingContext dc, Punto2D? p, Brush color, Estilo e)
    {
        if (p is not { } q) return;
        var pen = new Pen(color, e.Trazo * 0.75);
        Point c = P(q, e);
        dc.DrawLine(pen, new Point(c.X - e.Cruz, c.Y), new Point(c.X + e.Cruz, c.Y));
        dc.DrawLine(pen, new Point(c.X, c.Y - e.Cruz), new Point(c.X, c.Y + e.Cruz));
    }

    private static void DibujarEtiqueta(DrawingContext dc, Point pos, string texto, Brush color, Estilo e)
    {
        var ft = new FormattedText(texto, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            _fuente, e.Texto, color, 1.0);
        // Math.Clamp lanza si la etiqueta es más ancha que la imagen: se acota con Max(Min()).
        double x = Math.Max(2, Math.Min(pos.X - ft.Width / 2, e.Ancho - ft.Width - 2));
        double y = Math.Max(2, Math.Min(pos.Y - ft.Height / 2, e.Alto - ft.Height - 2));
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), null,
            new Rect(x - 2, y - 1, ft.Width + 4, ft.Height + 2));
        dc.DrawText(ft, new Point(x, y));
    }
}
