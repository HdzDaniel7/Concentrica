using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>
/// Base de los diagramas ligeros: dibujan en OnRender (sin árbol de elementos hijos) y toman sus
/// pinceles del tema mediante referencias dinámicas, así el cambio de tema los repinta solos.
/// </summary>
public abstract class DiagramaBase : FrameworkElement
{
    protected const double TamTexto = 11;
    private static readonly Typeface Fuente = new("Segoe UI");
    private static readonly Typeface FuenteNegrita =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    public static readonly DependencyProperty PincelFondoProperty = Pincel(nameof(PincelFondo));
    public static readonly DependencyProperty PincelPiezaProperty = Pincel(nameof(PincelPieza));
    public static readonly DependencyProperty PincelCordonProperty = Pincel(nameof(PincelCordon));
    public static readonly DependencyProperty PincelTextoProperty = Pincel(nameof(PincelTexto));
    public static readonly DependencyProperty PincelSecundarioProperty = Pincel(nameof(PincelSecundario));
    public static readonly DependencyProperty PincelBordeProperty = Pincel(nameof(PincelBorde));
    public static readonly DependencyProperty PincelPrimarioProperty = Pincel(nameof(PincelPrimario));
    public static readonly DependencyProperty PincelOkProperty = Pincel(nameof(PincelOk));
    public static readonly DependencyProperty PincelAvisoProperty = Pincel(nameof(PincelAviso));
    public static readonly DependencyProperty PincelErrorProperty = Pincel(nameof(PincelError));

    public Brush PincelFondo { get => (Brush)GetValue(PincelFondoProperty); set => SetValue(PincelFondoProperty, value); }
    public Brush PincelPieza { get => (Brush)GetValue(PincelPiezaProperty); set => SetValue(PincelPiezaProperty, value); }
    public Brush PincelCordon { get => (Brush)GetValue(PincelCordonProperty); set => SetValue(PincelCordonProperty, value); }
    public Brush PincelTexto { get => (Brush)GetValue(PincelTextoProperty); set => SetValue(PincelTextoProperty, value); }
    public Brush PincelSecundario { get => (Brush)GetValue(PincelSecundarioProperty); set => SetValue(PincelSecundarioProperty, value); }
    public Brush PincelBorde { get => (Brush)GetValue(PincelBordeProperty); set => SetValue(PincelBordeProperty, value); }
    public Brush PincelPrimario { get => (Brush)GetValue(PincelPrimarioProperty); set => SetValue(PincelPrimarioProperty, value); }
    public Brush PincelOk { get => (Brush)GetValue(PincelOkProperty); set => SetValue(PincelOkProperty, value); }
    public Brush PincelAviso { get => (Brush)GetValue(PincelAvisoProperty); set => SetValue(PincelAvisoProperty, value); }
    public Brush PincelError { get => (Brush)GetValue(PincelErrorProperty); set => SetValue(PincelErrorProperty, value); }

    private static DependencyProperty Pincel(string nombre) => DependencyProperty.Register(
        nombre, typeof(Brush), typeof(DiagramaBase),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    protected DiagramaBase(string nombreAccesible)
    {
        AutomationProperties.SetName(this, nombreAccesible);
        ClipToBounds = true;
        SetResourceReference(PincelFondoProperty, "PincelFondoDiagrama");
        SetResourceReference(PincelPiezaProperty, "PincelPiezaDiagrama");
        SetResourceReference(PincelCordonProperty, "PincelCordonDiagrama");
        SetResourceReference(PincelTextoProperty, "PincelTextoDiagrama");
        SetResourceReference(PincelSecundarioProperty, "PincelTextoSecundario");
        SetResourceReference(PincelBordeProperty, "PincelBorde");
        SetResourceReference(PincelPrimarioProperty, "PincelPrimario");
        SetResourceReference(PincelOkProperty, "PincelOk");
        SetResourceReference(PincelAvisoProperty, "PincelAviso");
        SetResourceReference(PincelErrorProperty, "PincelError");
    }

    /// <summary>Tamaño preferido cuando el contenedor no impone uno.</summary>
    protected virtual Size TamPreferido => new(320, 240);

    protected override Size MeasureOverride(Size disponible) => new(
        Math.Min(TamPreferido.Width, disponible.Width),
        Math.Min(TamPreferido.Height, disponible.Height));

    protected static DependencyProperty Prop<T, TDueno>(string nombre, T defecto,
        PropertyChangedCallback? alCambiar = null) => DependencyProperty.Register(
        nombre, typeof(T), typeof(TDueno),
        new FrameworkPropertyMetadata(defecto, FrameworkPropertyMetadataOptions.AffectsRender, alCambiar));

    /// <summary>Número utilizable para dibujar (ni NaN, ni infinito, ni descomunal).</summary>
    protected static bool Valido(double v) => double.IsFinite(v) && Math.Abs(v) < 1e9;

    protected static double? Positivo(double? v) => v is double d && Valido(d) && d > 0 ? d : null;

    protected static string Mm(double v, string formato = "0.00") => v.ToString(formato, CultureInfo.CurrentCulture);

    protected FormattedText Texto(string texto, Brush pincel, double tam = TamTexto, bool negrita = false) =>
        new(texto, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            negrita ? FuenteNegrita : Fuente, Math.Max(tam, TamTexto), pincel,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected static Pen Lapiz(Brush pincel, double grosor, params double[] guiones)
    {
        var p = new Pen(pincel, grosor);
        if (guiones.Length > 0) p.DashStyle = new DashStyle(guiones, 0);
        return p;
    }

    protected static Brush Translucido(Brush pincel, double opacidad)
    {
        var b = pincel.CloneCurrentValue();
        b.Opacity = opacidad;
        b.Freeze();
        return b;
    }

    protected static StreamGeometry Poligono(bool cerrado, IReadOnlyList<Point> puntos)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(puntos[0], cerrado, cerrado);
            for (int i = 1; i < puntos.Count; i++) c.LineTo(puntos[i], true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Punta de flecha rellena en <paramref name="punta"/>, apuntando desde <paramref name="desde"/>.</summary>
    protected static void Punta(DrawingContext dc, Brush pincel, Point desde, Point punta, double largo = 7)
    {
        Vector d = punta - desde;
        if (d.Length < 0.5) return;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        var b = punta - d * largo;
        dc.DrawGeometry(pincel, null, Poligono(true, [punta, b + n * largo * 0.45, b - n * largo * 0.45]));
    }

    /// <summary>Mensaje centrado (estado vacío), partido en líneas si no cabe.</summary>
    protected void Mensaje(DrawingContext dc, string texto, Rect zona)
    {
        if (zona.Width < 60 || zona.Height < 20) return;
        var ft = Texto(texto, PincelSecundario, 12);
        ft.MaxTextWidth = zona.Width - 16;
        ft.TextAlignment = TextAlignment.Center;
        if (ft.Height > zona.Height) return;
        dc.DrawText(ft, new Point(zona.X + 8, zona.Y + (zona.Height - ft.Height) / 2));
    }
}

/// <summary>Coloca etiquetas sin que se encimen: la que no cabe en ningún candidato se omite.</summary>
internal sealed class Etiquetador(Rect limites)
{
    private readonly List<Rect> _ocupado = [];

    public void Reservar(Rect r) => _ocupado.Add(r);

    public void Reservar(Point centro, double radio) =>
        _ocupado.Add(new Rect(centro.X - radio, centro.Y - radio, radio * 2, radio * 2));

    /// <summary>Dibuja el texto centrado en el primer candidato libre (ajustado a los límites).</summary>
    public bool Intentar(DrawingContext dc, FormattedText ft, params Point[] centros)
    {
        double w = ft.WidthIncludingTrailingWhitespace, h = ft.Height;
        if (w > limites.Width || h > limites.Height) return false;
        foreach (var c in centros)
        {
            if (!double.IsFinite(c.X) || !double.IsFinite(c.Y)) continue;
            var r = new Rect(
                Math.Clamp(c.X - w / 2, limites.Left, limites.Right - w),
                Math.Clamp(c.Y - h / 2, limites.Top, limites.Bottom - h), w, h);
            if (_ocupado.Any(o => o.IntersectsWith(r))) continue;
            _ocupado.Add(r);
            dc.DrawText(ft, r.TopLeft);
            return true;
        }
        return false;
    }
}
