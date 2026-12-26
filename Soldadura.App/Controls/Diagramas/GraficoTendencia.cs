using System.Windows;
using System.Windows.Media;
using Soldadura.Core.Analisis;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>Runout por puesta con su regresión, el límite y el cruce proyectado.</summary>
public sealed class GraficoTendencia : DiagramaBase
{
    public static readonly DependencyProperty PuntosProperty =
        Prop<IReadOnlyList<PuntoTendencia>?, GraficoTendencia>(nameof(Puntos), null);
    public static readonly DependencyProperty PendienteProperty = Prop<double, GraficoTendencia>(nameof(Pendiente), 0d);
    public static readonly DependencyProperty OrdenadaProperty = Prop<double, GraficoTendencia>(nameof(Ordenada), 0d);
    public static readonly DependencyProperty RunoutMaximoProperty = Prop<double?, GraficoTendencia>(nameof(RunoutMaximo), null);
    public static readonly DependencyProperty PuestaCruceProperty = Prop<int?, GraficoTendencia>(nameof(PuestaCruce), null);

    public IReadOnlyList<PuntoTendencia>? Puntos { get => (IReadOnlyList<PuntoTendencia>?)GetValue(PuntosProperty); set => SetValue(PuntosProperty, value); }
    public double Pendiente { get => (double)GetValue(PendienteProperty); set => SetValue(PendienteProperty, value); }
    public double Ordenada { get => (double)GetValue(OrdenadaProperty); set => SetValue(OrdenadaProperty, value); }
    public double? RunoutMaximo { get => (double?)GetValue(RunoutMaximoProperty); set => SetValue(RunoutMaximoProperty, value); }
    public int? PuestaCruce { get => (int?)GetValue(PuestaCruceProperty); set => SetValue(PuestaCruceProperty, value); }

    public GraficoTendencia() : base("Gráfica de tendencia de runout por puesta") { }

    protected override Size TamPreferido => new(360, 220);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(PincelFondo, null, new Rect(0, 0, w, h));

        var pts = (Puntos ?? []).Where(p => Valido(p.Runout)).ToList();
        if (pts.Count == 0)
        {
            Mensaje(dc, "Todavía no hay tendencia que mostrar.\nGuarda dos o más puestas de la misma pieza y pulsa «Analizar tendencia».",
                    new Rect(0, 0, w, h));
            return;
        }

        const double izq = 46, der = 14, arr = 24, aba = 38;
        double cw = w - izq - der, ch = h - arr - aba;
        if (cw < 30 || ch < 30) return;

        double pMin = pts.Min(p => p.NumeroPuesta), pMax = pts.Max(p => p.NumeroPuesta);
        double? cruce = PuestaCruce is int pc && pc > pMax && pc <= pMax + 10 ? pc : null;
        if (cruce is double cr) pMax = cr;
        if (pMax - pMin < 1) { pMin -= 0.5; pMax += 0.5; }
        double? lim = Positivo(RunoutMaximo);
        double yMax = Math.Max(Math.Max(pts.Max(p => p.Runout) * 1.25, (lim ?? 0) * 1.2), 0.01);

        double X(double p) => izq + 8 + (p - pMin) / (pMax - pMin) * (cw - 16);
        double Y(double r) => arr + ch * (1 - Math.Clamp(r / yMax, 0, 1));

        var etiquetas = new Etiquetador(new Rect(0, 0, w, h));
        var rejilla = Lapiz(PincelBorde, 1);
        for (int i = 0; i <= 4; i++)
        {
            double v = yMax * i / 4;
            dc.DrawLine(rejilla, new Point(izq, Y(v)), new Point(izq + cw, Y(v)));
            etiquetas.Intentar(dc, Texto(Mm(v, yMax >= 1000 ? "0.#e0" : yMax < 0.1 ? "0.000" : "0.00"), PincelSecundario), new Point(izq / 2, Y(v)));
        }
        dc.DrawLine(Lapiz(PincelSecundario, 1), new Point(izq, arr), new Point(izq, arr + ch));
        dc.DrawLine(Lapiz(PincelSecundario, 1), new Point(izq, arr + ch), new Point(izq + cw, arr + ch));
        etiquetas.Intentar(dc, Texto("Runout (mm)", PincelTexto, negrita: true), new Point(0, 11));
        etiquetas.Intentar(dc, Texto("Número de puesta", PincelTexto, negrita: true), new Point(izq + cw / 2, h - 9));

        foreach (var p in pts) etiquetas.Reservar(new Point(X(p.NumeroPuesta), Y(p.Runout)), 5);

        if (lim is double l)
        {
            dc.DrawLine(Lapiz(PincelError, 1.5, 5, 3), new Point(izq, Y(l)), new Point(izq + cw, Y(l)));
            etiquetas.Intentar(dc, Texto($"Límite {Mm(l, "0.000")}", PincelError), new Point(izq + 44, Y(l) - 9), new Point(izq + cw / 2, Y(l) - 9), new Point(w, Y(l) + 9));
        }

        if (pts.Count >= 2 && Valido(Pendiente) && Valido(Ordenada))
        {
            dc.PushClip(new RectangleGeometry(new Rect(izq, arr, cw, ch)));
            double Yr(double p) => arr + ch * (1 - (Ordenada + Pendiente * p) / yMax);
            dc.DrawLine(Lapiz(PincelPrimario, 1.5), new Point(X(pMin), Yr(pMin)), new Point(X(pMax), Yr(pMax)));
            dc.Pop();
        }

        if (cruce is double c2)
        {
            dc.DrawLine(Lapiz(PincelAviso, 1.5, 3, 3), new Point(X(c2), arr), new Point(X(c2), arr + ch));
            etiquetas.Intentar(dc, Texto($"Cruce: puesta {Mm(c2, "0")}", PincelAviso), new Point(X(c2), arr - 10));
        }

        foreach (var p in pts)
        {
            var c = new Point(X(p.NumeroPuesta), Y(p.Runout));
            dc.DrawEllipse(lim is double m && p.Runout > m ? PincelError : PincelPrimario, Lapiz(PincelTexto, 1), c, 4, 4);
        }

        // Puestas en el eje: la etiqueta que no quepa se omite.
        foreach (var p in pts.Select(p => (double)p.NumeroPuesta).Distinct())
        {
            dc.DrawLine(rejilla, new Point(X(p), arr + ch), new Point(X(p), arr + ch + 4));
            etiquetas.Intentar(dc, Texto(Mm(p, "0"), PincelSecundario), new Point(X(p), arr + ch + 12));
        }
    }
}
