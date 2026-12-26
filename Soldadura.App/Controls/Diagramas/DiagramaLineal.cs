using System.Windows;
using System.Windows.Media;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>
/// Planta de una costura recta: posición a lo largo en horizontal y desviación de la posición
/// central en vertical (exagerada), con la recta de regresión.
/// </summary>
public sealed class DiagramaLineal : DiagramaPlantaBase
{
    public static readonly DependencyProperty PendienteProperty = Prop<double?, DiagramaLineal>(nameof(Pendiente), null);
    public static readonly DependencyProperty OrdenadaProperty = Prop<double?, DiagramaLineal>(nameof(Ordenada), null);

    public double? Pendiente { get => (double?)GetValue(PendienteProperty); set => SetValue(PendienteProperty, value); }
    public double? Ordenada { get => (double?)GetValue(OrdenadaProperty); set => SetValue(OrdenadaProperty, value); }

    public DiagramaLineal() : base("Vista en planta de la soldadura lineal") { }

    protected override Size TamPreferido => new(440, 220);

    protected override string TextoAyuda(PuntoPolar p) =>
        $"Muestra #{p.Numero}\nPosición a lo largo: {Mm(p.AnguloGrados, "0.##")} mm\n" +
        (ConDatos(p) ? $"Posición central: {Mm(p.Posicion, "0.000")} mm\n" : "") +
        NombreEstado(p.Estado);

    private static bool ConDatos(PuntoPolar p) => p.Estado != EstadoPunto.SinDatos && Valido(p.Posicion);

    protected override void OnRender(DrawingContext dc)
    {
        Zonas.Clear();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(PincelFondo, null, new Rect(0, 0, w, h));

        var puntos = (Puntos ?? []).Where(p => p is not null && Valido(p.AnguloGrados)).ToList();
        if (puntos.Count == 0)
        {
            Mensaje(dc, "Sin muestras todavía. Agrega posiciones a lo largo de la costura.", new Rect(0, 0, w, h));
            return;
        }

        bool textos = w >= 200 && h >= 110;
        var conDatos = puntos.Where(ConDatos).ToList();
        double media = conDatos.Count > 0 ? conDatos.Average(p => p.Posicion) : 0;
        double? pend = Pendiente is double m && Valido(m) ? m : null;
        double? orden = Ordenada is double b && Valido(b) ? b : null;

        double x0 = puntos.Min(p => p.AnguloGrados), x1 = puntos.Max(p => p.AnguloGrados);
        if (x1 - x0 < 1e-9) { x0 -= 1; x1 += 1; }

        double semi = 0;
        foreach (var p in conDatos) semi = Math.Max(semi, Math.Abs(p.Posicion - media));
        if (pend is double pm && orden is double ob && conDatos.Count > 0)
            semi = Math.Max(semi, Math.Max(Math.Abs(pm * x0 + ob - media), Math.Abs(pm * x1 + ob - media)));
        semi = semi > 1e-6 ? Math.Min(semi * 1.25, 1e9) : 0.1;

        double izq = textos ? 52 : 8, der = 12, arr = textos ? 24 : 8, aba = textos ? 38 : 8;
        var zona = new Rect(izq, arr, Math.Max(w - izq - der, 0), Math.Max(h - arr - aba, 0));
        if (zona.Width < 10 || zona.Height < 10) return;

        double X(double v) => zona.Left + 10 + (v - x0) / (x1 - x0) * Math.Max(zona.Width - 20, 0);
        double Y(double v) => Math.Clamp(zona.Top + zona.Height / 2 - (v - media) / semi * (zona.Height / 2 - 4),
                                         zona.Top, zona.Bottom);

        var etiquetas = new Etiquetador(new Rect(0, 0, w, h));
        dc.DrawRectangle(null, Lapiz(PincelBorde, 1), zona);
        dc.DrawLine(Lapiz(PincelSecundario, 1, 4, 3), new Point(zona.Left, Y(media)), new Point(zona.Right, Y(media)));

        bool hayRecta = pend.HasValue && orden.HasValue && conDatos.Count > 0;
        if (hayRecta)
            dc.DrawLine(Lapiz(PincelCordon, 2.5),
                new Point(X(x0), Y(pend!.Value * x0 + orden!.Value)), new Point(X(x1), Y(pend.Value * x1 + orden.Value)));

        var posiciones = new List<(Point Pos, PuntoPolar P)>();
        foreach (var p in puntos)
        {
            var pos = new Point(X(p.AnguloGrados), Y(ConDatos(p) ? p.Posicion : media));
            posiciones.Add((pos, p));
            Zonas.Add((pos, p));
            etiquetas.Reservar(pos, 6);
        }
        foreach (var (pos, p) in posiciones) Marcador(dc, pos, p);
        if (!textos) return;

        // Eje vertical: posición central real en mm.
        if (conDatos.Count > 0)
            foreach (double v in new[] { media + semi * 0.8, media, media - semi * 0.8 })
                etiquetas.Intentar(dc, Texto(Mm(v, "0.00#"), PincelSecundario), new Point(izq / 2, Y(v)));

        foreach (var (pos, p) in posiciones.OrderByDescending(z => z.P.Seleccionado))
            etiquetas.Intentar(dc,
                Texto(p.Numero.ToString(), p.Seleccionado ? PincelPrimario : PincelTexto, negrita: p.Seleccionado),
                pos + new Vector(0, -16), pos + new Vector(0, 16), pos + new Vector(14, 0), pos + new Vector(-14, 0));

        // Eje horizontal.
        foreach (double v in new[] { x0, x1, (x0 + x1) / 2 })
            etiquetas.Intentar(dc, Texto(Mm(v, "0.##"), PincelSecundario), new Point(X(v), zona.Bottom + 9));
        etiquetas.Intentar(dc, Texto("posición a lo largo (mm)", PincelSecundario),
            new Point(zona.Left + zona.Width / 2, h - 9));
        etiquetas.Intentar(dc, Texto("posición central (mm)", PincelSecundario), new Point(0, 11));

        if (conDatos.Any(p => Math.Abs(p.Posicion - media) > 1e-6))
        {
            // Cuántas veces se amplía la vertical respecto a la horizontal.
            double pxMmX = Math.Max(zona.Width - 20, 0) / (x1 - x0);
            double pxMmY = (zona.Height / 2 - 4) / semi;
            double f = pxMmX > 0 ? pxMmY / pxMmX : 0;
            if (f > 0)
                etiquetas.Intentar(dc, Texto($"desviación ×{Mm(f, f >= 10 ? "0" : "0.#")}", PincelSecundario), new Point(w, 11));
        }
    }
}
