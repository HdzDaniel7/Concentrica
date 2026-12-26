using System.Windows;
using System.Windows.Media;
using Soldadura.App.ViewModels;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>
/// Ejemplo de dónde va cada una de las 8 marcas, sobre un corte típico: cara exterior, placa y cordón.
/// Con <see cref="Completo"/> rotula todas las medidas; si no, resalta solo la marca que toca.
/// </summary>
public sealed class DiagramaMarcas : DiagramaBase
{
    public static readonly DependencyProperty PasoProperty = Prop<Herramienta?, DiagramaMarcas>(nameof(Paso), null);
    public static readonly DependencyProperty CompletoProperty = Prop<bool, DiagramaMarcas>(nameof(Completo), false);
    public static readonly DependencyProperty EspejoProperty = Prop<bool, DiagramaMarcas>(nameof(Espejo), false);

    /// <summary>Marca que se resalta; null = ninguna.</summary>
    public Herramienta? Paso { get => (Herramienta?)GetValue(PasoProperty); set => SetValue(PasoProperty, value); }
    public bool Completo { get => (bool)GetValue(CompletoProperty); set => SetValue(CompletoProperty, value); }

    /// <summary>true = la cara exterior queda a la derecha de la foto.</summary>
    public bool Espejo { get => (bool)GetValue(EspejoProperty); set => SetValue(EspejoProperty, value); }

    // El dibujo se define en una cuadrícula de 100 × 72 y se escala al espacio disponible.
    private const double AnchoBase = 100, AltoBase = 72;
    private const double Datum = 14, Superficie = 20, Union = 44, FondoY = 51, CoronaY = 15;

    /// <summary>Posición de cada marca, en el orden de <see cref="Herramienta"/>.</summary>
    private static readonly Point[] Marcas =
    [
        new(Datum, 31), new(Datum, 65), new(31, 37), new(43, 37),
        new(19.5, Superficie), new(64, Superficie), new(37, FondoY), new(37, CoronaY)
    ];

    public DiagramaMarcas() : base("Ejemplo de dónde va cada marca de medición") { }

    protected override Size TamPreferido => new(230, 166);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(PincelFondo, null, new Rect(RenderSize));
        double escala = Math.Min(ActualWidth / AnchoBase, ActualHeight / AltoBase);
        if (!(escala > 0.8)) return;
        double x0 = (ActualWidth - AnchoBase * escala) / 2, y0 = (ActualHeight - AltoBase * escala) / 2;
        Point P(double x, double y) => new(x0 + (Espejo ? AnchoBase - x : x) * escala, y0 + y * escala);

        DibujarPieza(dc, P);

        bool Toca(params Herramienta[] pasos) => Completo || Paso is { } p && pasos.Contains(p);
        var fuerte = Lapiz(PincelPrimario, 2);
        var tenue = Lapiz(PincelTexto, 1, 4, 3);

        // Rectas de referencia: siempre visibles, resaltadas cuando tocan.
        bool datum = !Completo && Toca(Herramienta.DatumA, Herramienta.DatumB);
        bool superficie = !Completo && Toca(Herramienta.SuperficieA, Herramienta.SuperficieB);
        dc.DrawLine(datum ? fuerte : tenue, P(Datum, 9), P(Datum, AltoBase));
        dc.DrawLine(superficie ? fuerte : tenue, P(7, Superficie), P(Completo ? 90 : 80, Superficie));

        if (Toca(Herramienta.BordeCercano)) Horizontal(31, 59, "Cercano");
        if (Toca(Herramienta.BordeLejano)) Horizontal(43, 67, "Lejano");
        if (Toca(Herramienta.Fondo)) Vertical(76, Superficie, FondoY, "Profundidad");
        if (Toca(Herramienta.Corona)) Vertical(Completo ? 55 : 76, Superficie, CoronaY, "Exceso");
        if (datum) Rotulo("Cara exterior", P(41, 64));
        if (superficie) Rotulo("Superficie", P(80, 13));

        double radio = Math.Clamp(escala * 3.2, 7.5, 12);
        for (int i = 0; i < Marcas.Length; i++)
        {
            bool actual = !Completo && (int?)Paso == i;
            var c = P(Marcas[i].X, Marcas[i].Y);
            if (actual) dc.DrawEllipse(Translucido(PincelPrimario, 0.3), null, c, radio + 5, radio + 5);
            dc.DrawEllipse(actual ? PincelPrimario : PincelFondo, Lapiz(actual ? PincelPrimario : PincelTexto, 1.3), c, radio, radio);
            var n = Texto((i + 1).ToString(), actual ? PincelFondo : PincelTexto, radio * 1.3, negrita: true);
            dc.DrawText(n, new Point(c.X - n.Width / 2, c.Y - n.Height / 2));
        }

        // Cota desde el datum hasta un borde, con la línea que baja desde la marca.
        void Horizontal(double x, double y, string nombre)
        {
            dc.DrawLine(Lapiz(PincelPrimario, 1, 3, 2), P(x, 37), P(x, y + 2));
            Cota(P(Datum, y), P(x, y));
            Rotulo(nombre, P(x, y), alLado: true);
        }

        void Vertical(double x, double desde, double hasta, string nombre)
        {
            dc.DrawLine(Lapiz(PincelPrimario, 1, 3, 2), P(37, hasta), P(x + 2, hasta));
            Cota(P(x, desde), P(x, hasta));
            if (hasta > desde) Rotulo(nombre, P(x, (desde + hasta) / 2 + (Completo ? 0 : 7)), alLado: Completo);
            else Rotulo(nombre, P(x, hasta - 5));
        }

        void Cota(Point a, Point b)
        {
            dc.DrawLine(fuerte, a, b);
            double largo = Math.Min(7, (b - a).Length / 2);
            Punta(dc, PincelPrimario, a, b, largo);
            Punta(dc, PincelPrimario, b, a, largo);
        }

        // Con fondo propio para que se lea encima de la pieza y dentro de los límites.
        void Rotulo(string texto, Point ancla, bool alLado = false)
        {
            var t = Texto(texto, PincelTexto, Math.Clamp(escala * 3.6, 11, 14), negrita: true);
            double x = !alLado ? ancla.X - t.Width / 2 : Espejo ? ancla.X - t.Width - 8 : ancla.X + 8;
            x = Math.Clamp(x, 3, Math.Max(3, ActualWidth - t.Width - 3));
            double y = Math.Clamp(ancla.Y - t.Height / 2, 1, Math.Max(1, ActualHeight - t.Height - 1));
            dc.DrawRoundedRectangle(PincelFondo, null, new Rect(x - 3, y - 1, t.Width + 6, t.Height + 2), 3, 3);
            dc.DrawText(t, new Point(x, y));
        }
    }

    private void DibujarPieza(DrawingContext dc, Func<double, double, Point> p)
    {
        var borde = Lapiz(PincelSecundario, 1);
        // Placa apoyada en el escalón de la pieza vertical.
        dc.DrawGeometry(PincelPieza, borde, Poligono(true, [p(37, Superficie), p(97, Superficie), p(97, Union), p(37, Union)]));
        dc.DrawGeometry(PincelPieza, borde, Poligono(true,
            [p(Datum, Superficie), p(37, Superficie), p(37, Union), p(58, Union), p(58, 71), p(Datum, 71)]));

        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(p(25, Superficie), true, true);
            c.BezierTo(p(27, 28), p(31, 30), p(31, 37), true, true);
            c.BezierTo(p(31, 45), p(33, FondoY), p(37, FondoY), true, true);
            c.BezierTo(p(41, FondoY), p(43, 45), p(43, 37), true, true);
            c.BezierTo(p(43, 30), p(47, 28), p(49, Superficie), true, true);
            c.BezierTo(p(45, 13.4), p(29, 13.4), p(25, Superficie), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(PincelCordon, null, g);
    }
}
