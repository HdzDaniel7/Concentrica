using System.Windows;
using System.Windows.Media;
using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>
/// Planta de una soldadura circular: marca 0° arriba, ángulos en sentido horario. El eje X
/// analítico apunta a 0° y el Y a 90°. Las desviaciones se exageran y se indica el factor.
/// </summary>
public sealed class DiagramaPolar : DiagramaPlantaBase
{
    public static readonly DependencyProperty AjusteProperty = Prop<AjusteArmonico?, DiagramaPolar>(nameof(Ajuste), null);
    public static readonly DependencyProperty AjusteComparacionProperty =
        Prop<AjusteArmonico?, DiagramaPolar>(nameof(AjusteComparacion), null);
    public static readonly DependencyProperty ToleranciaProperty = Prop<double, DiagramaPolar>(nameof(Tolerancia), 0d);
    public static readonly DependencyProperty AjusteXProperty = Prop<double?, DiagramaPolar>(nameof(AjusteX), null);
    public static readonly DependencyProperty AjusteYProperty = Prop<double?, DiagramaPolar>(nameof(AjusteY), null);
    public static readonly DependencyProperty AnguloEjesProperty = Prop<double, DiagramaPolar>(nameof(AnguloEjes), 0d);
    public static readonly DependencyProperty EjeYAntihorarioProperty = Prop<bool, DiagramaPolar>(nameof(EjeYAntihorario), false);
    public static readonly DependencyProperty NombreEjeXProperty = Prop<string, DiagramaPolar>(nameof(NombreEjeX), "X");
    public static readonly DependencyProperty NombreEjeYProperty = Prop<string, DiagramaPolar>(nameof(NombreEjeY), "Y");
    public static readonly DependencyProperty MostrarEjesProperty = Prop<bool, DiagramaPolar>(nameof(MostrarEjes), true);

    public AjusteArmonico? Ajuste { get => (AjusteArmonico?)GetValue(AjusteProperty); set => SetValue(AjusteProperty, value); }
    /// <summary>Segunda curva (discontinua) a la misma escala, para comparar puestas; null = ninguna.</summary>
    public AjusteArmonico? AjusteComparacion
    {
        get => (AjusteArmonico?)GetValue(AjusteComparacionProperty);
        set => SetValue(AjusteComparacionProperty, value);
    }
    /// <summary>Descentrado máximo permitido (mm); 0 = sin banda.</summary>
    public double Tolerancia { get => (double)GetValue(ToleranciaProperty); set => SetValue(ToleranciaProperty, value); }
    /// <summary>Corrección en el eje X analítico (mm).</summary>
    public double? AjusteX { get => (double?)GetValue(AjusteXProperty); set => SetValue(AjusteXProperty, value); }
    /// <summary>Corrección en el eje Y analítico (mm).</summary>
    public double? AjusteY { get => (double?)GetValue(AjusteYProperty); set => SetValue(AjusteYProperty, value); }
    /// <summary>Grados en sentido horario desde la marca 0° hasta el eje X del robot.</summary>
    public double AnguloEjes { get => (double)GetValue(AnguloEjesProperty); set => SetValue(AnguloEjesProperty, value); }
    /// <summary>true si el eje Y del robot está a 90° antihorario de X.</summary>
    public bool EjeYAntihorario { get => (bool)GetValue(EjeYAntihorarioProperty); set => SetValue(EjeYAntihorarioProperty, value); }
    public string NombreEjeX { get => (string)GetValue(NombreEjeXProperty); set => SetValue(NombreEjeXProperty, value); }
    public string NombreEjeY { get => (string)GetValue(NombreEjeYProperty); set => SetValue(NombreEjeYProperty, value); }
    public bool MostrarEjes { get => (bool)GetValue(MostrarEjesProperty); set => SetValue(MostrarEjesProperty, value); }

    public DiagramaPolar() : base("Vista en planta de la soldadura circular") { }

    protected override Size TamPreferido => new(360, 360);

    protected override string TextoAyuda(PuntoPolar p) =>
        $"Muestra #{p.Numero}\nÁngulo: {Mm(p.AnguloGrados, "0.#")}°\n" +
        (ConDatos(p) ? $"Radio línea central: {Mm(p.Posicion, "0.000")} mm\n" : "") +
        NombreEstado(p.Estado);

    private static bool ConDatos(PuntoPolar p) => p.Estado != EstadoPunto.SinDatos && Valido(p.Posicion);

    /// <summary>Dirección en pantalla de un ángulo horario medido desde arriba.</summary>
    private static Vector Dir(double grados)
    {
        double a = (Valido(grados) ? grados : 0) * Math.PI / 180;
        return new Vector(Math.Sin(a), -Math.Cos(a));
    }

    protected override void OnRender(DrawingContext dc)
    {
        Zonas.Clear();
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(PincelFondo, null, new Rect(0, 0, w, h));

        var puntos = (Puntos ?? []).Where(p => p is not null && Valido(p.AnguloGrados)).ToList();
        bool textos = w >= 140 && h >= 140;

        // Pie: factor de exageración y corrección.
        var ajuste = Ajuste;
        var conDatos = puntos.Where(ConDatos).ToList();
        bool hayCurva = ajuste is not null && Valido(ajuste.RadioMedio) && ajuste.Armonicos.All(a => Valido(a.A) && Valido(a.B));
        double r0 = hayCurva ? ajuste!.RadioMedio : conDatos.Count > 0 ? conDatos.Average(p => p.Posicion) : 0;
        double tol = Valido(Tolerancia) && Tolerancia > 0 ? Tolerancia : 0;
        double ax = AjusteX is double x && Valido(x) ? x : 0;
        double ay = AjusteY is double y && Valido(y) ? y : 0;
        bool hayAjuste = (AjusteX.HasValue || AjusteY.HasValue) && Math.Sqrt(ax * ax + ay * ay) > 1e-9;

        double maxDev = tol;
        foreach (var p in conDatos) maxDev = Math.Max(maxDev, Math.Abs(p.Posicion - r0));
        if (hayCurva) maxDev = Math.Max(maxDev, ajuste!.AmplitudDescentrado);
        if (hayAjuste) maxDev = Math.Max(maxDev, Math.Sqrt(ax * ax + ay * ay));
        var otra = AjusteComparacion;
        if (otra is not null && !(Valido(otra.RadioMedio) && otra.Armonicos.All(a => Valido(a.A) && Valido(a.B))))
            otra = null;
        // La segunda curva entra en el factor: ambas se exageran igual y caben.
        if (otra is not null)
            for (int i = 0; i < 24; i++)
                maxDev = Math.Max(maxDev, Math.Abs(otra.Evaluar(i * Math.PI / 12) - r0));

        double factor = r0 > 0 && maxDev > 0 ? FactorRedondo(0.22 * r0 / maxDev) : 1;

        var pie = new List<FormattedText>();
        if (textos)
        {
            if (hayAjuste)
            {
                var (rx, ry) = new EjesRobot
                {
                    AnguloGrados = Valido(AnguloEjes) ? AnguloEjes : 0,
                    YAntihorario = EjeYAntihorario
                }.AEjesRobot(ax, ay);
                pie.Add(Texto($"Corrección: {NombreEjeX} {Mm(rx, "+0.000;-0.000;0.000")} · " +
                              $"{NombreEjeY} {Mm(ry, "+0.000;-0.000;0.000")} mm", PincelPrimario, negrita: true));
            }
            if (conDatos.Count > 0 || hayCurva)
                pie.Add(Texto(r0 > 0 && maxDev > 0 ? $"desviación ×{Mm(factor, "0")}" : "sin desviación que exagerar", PincelSecundario));
            else
                pie.Add(Texto(puntos.Count > 0 ? "Posiciones a medir (sin datos aún)" : "Sin muestras todavía", PincelSecundario));
            foreach (var t in pie) { t.MaxTextWidth = Math.Max(w - 12, 20); t.TextAlignment = TextAlignment.Center; }
        }

        double altoPie = pie.Sum(t => t.Height) + (pie.Count > 0 ? 4 : 0);
        var centro = new Point(w / 2, (h - altoPie) / 2);
        double disponible = Math.Min(w, h - altoPie) / 2;
        double margen = textos ? 38 : 6;
        double radio = (disponible - margen) / 1.18;

        var etiquetas = new Etiquetador(new Rect(0, 0, w, Math.Max(h - altoPie, 0)));
        if (radio >= 8)
            Dibujar(dc, etiquetas, centro, radio, puntos, hayCurva ? ajuste : null, r0, factor, tol,
                    hayAjuste ? (ax, ay) : null, textos, otra);

        double yPie = h - altoPie;
        foreach (var t in pie) { dc.DrawText(t, new Point(6, yPie)); yPie += t.Height; }
    }

    private void Dibujar(DrawingContext dc, Etiquetador etiquetas, Point c, double radio,
        List<PuntoPolar> puntos, AjusteArmonico? ajuste, double r0, double factor, double tol,
        (double X, double Y)? correccion, bool textos, AjusteArmonico? otra)
    {
        // px por mm del radio real; las desviaciones se multiplican además por el factor.
        double escala = r0 > 0 ? radio / r0 : 0;
        double Desv(double mm) => Math.Clamp(mm * factor * escala, -radio * 0.3, radio * 0.3);
        double RadioPx(double mm) => r0 > 0 ? radio + Desv(mm - r0) : radio;
        Vector Vec(double x, double y)
        {
            var v = new Vector(y, -x) * factor * escala; // X analítico arriba, Y a la derecha
            double max = radio * 0.45;
            return v.Length > max ? v * (max / v.Length) : v;
        }

        // Posición de cada punto; se reservan antes de colocar cualquier rótulo.
        var posiciones = new List<(Point Pos, PuntoPolar P, double R)>();
        foreach (var p in puntos)
        {
            double r = ConDatos(p) ? RadioPx(p.Posicion) : radio;
            var pos = c + Dir(p.AnguloGrados) * r;
            posiciones.Add((pos, p, r));
            Zonas.Add((pos, p));
            etiquetas.Reservar(pos, 6);
        }

        // Banda de tolerancia y círculo de referencia.
        if (tol > 0 && escala > 0)
        {
            double t = Math.Max(Math.Abs(Desv(tol)), 1.5);
            dc.DrawEllipse(null, Lapiz(Translucido(PincelOk, 0.22), 2 * t), c, radio, radio);
            dc.DrawEllipse(Translucido(PincelOk, 0.18), Lapiz(PincelOk, 1, 2, 2), c, t, t);
        }
        dc.DrawEllipse(null, Lapiz(PincelSecundario, 1, 4, 3), c, radio, radio);

        // Cruz del centro ideal y marca de 0°.
        var cruz = Lapiz(PincelSecundario, 1);
        dc.DrawLine(cruz, c + new Vector(-6, 0), c + new Vector(6, 0));
        dc.DrawLine(cruz, c + new Vector(0, -6), c + new Vector(0, 6));
        dc.DrawLine(Lapiz(PincelTexto, 2.5), c + Dir(0) * (radio - 8), c + Dir(0) * (radio + 8));
        if (textos) etiquetas.Intentar(dc, Texto("0°", PincelTexto, negrita: true),
            c + Dir(0) * (radio + 30), c + new Vector(20, -radio - 22), c + new Vector(-20, -radio - 22),
            c + Dir(0) * (radio - 20));

        // Curva ajustada y centro real.
        var real = c;
        if (ajuste is not null && escala > 0)
        {
            var curva = new Point[120];
            for (int i = 0; i < curva.Length; i++)
            {
                double g = i * 3.0;
                curva[i] = c + Dir(g) * RadioPx(ajuste.Evaluar(g * Math.PI / 180));
            }
            dc.DrawGeometry(null, Lapiz(PincelCordon, 3), Poligono(true, curva));
            real = c + Vec(ajuste.DescentradoX, ajuste.DescentradoY);
            dc.DrawLine(Lapiz(PincelCordon, 1, 2, 2), c, real);
            dc.DrawEllipse(PincelCordon, Lapiz(PincelTexto, 1), real, 4, 4);
        }

        if (otra is not null && escala > 0)
        {
            var curva = new Point[120];
            for (int i = 0; i < curva.Length; i++)
                curva[i] = c + Dir(i * 3.0) * RadioPx(otra.Evaluar(i * 3.0 * Math.PI / 180));
            dc.DrawGeometry(null, Lapiz(PincelPrimario, 2, 4, 3), Poligono(true, curva));
            var centroOtra = c + Vec(otra.DescentradoX, otra.DescentradoY);
            dc.DrawEllipse(null, Lapiz(PincelPrimario, 1.5), centroOtra, 4, 4);
        }

        // Ejes del robot (flechas delgadas).
        if (MostrarEjes)
        {
            var lapiz = Lapiz(PincelSecundario, 1);
            double ang = Valido(AnguloEjes) ? AnguloEjes : 0;
            foreach (var (nombre, g) in new[] { (NombreEjeX, ang), (NombreEjeY, ang + (EjeYAntihorario ? -90 : 90)) })
            {
                var fin = c + Dir(g) * radio * 0.6;
                dc.DrawLine(lapiz, c, fin);
                Punta(dc, PincelSecundario, c, fin);
                if (textos && !string.IsNullOrEmpty(nombre))
                {
                    var ft = Texto(nombre.Length > 12 ? nombre[..11] + "…" : nombre, PincelTexto);
                    var lado = new Vector(-Dir(g).Y, Dir(g).X) * 14;
                    etiquetas.Intentar(dc, ft, fin + Dir(g) * 12, fin + lado, fin - lado, c + Dir(g) * radio * 0.4 + lado);
                }
            }
        }

        // Flecha de corrección: del centro real hacia donde debe ir.
        if (correccion is { } corr && escala > 0)
        {
            var fin = real + Vec(corr.X, corr.Y);
            dc.DrawLine(Lapiz(PincelPrimario, 3), real, fin);
            Punta(dc, PincelPrimario, real, fin, 10);
        }

        // Puntos y números (hacia afuera de la banda).
        foreach (var (pos, p, _) in posiciones) Marcador(dc, pos, p);
        if (!textos) return;
        foreach (var (_, p, r) in posiciones.OrderByDescending(z => z.P.Seleccionado))
        {
            var dir = Dir(p.AnguloGrados);
            var tang = new Vector(-dir.Y, dir.X) * 16;
            var ft = Texto(p.Numero.ToString(), p.Seleccionado ? PincelPrimario : PincelTexto, negrita: p.Seleccionado);
            etiquetas.Intentar(dc, ft,
                c + dir * (r + 17), c + dir * (r - 17), c + dir * (r + 17) + tang, c + dir * (r + 17) - tang);
        }
    }
}
