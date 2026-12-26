using System.Windows;
using System.Windows.Media;
using Soldadura.Core.Modelo;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>
/// Sección transversal del cordón junto al formulario: muestra qué significa cada número.
/// Las cotas verticales se rotulan en una columna a la derecha y las horizontales en filas
/// separadas sobre la pieza, para que ningún rótulo se encime.
/// </summary>
public sealed class DiagramaSeccion : DiagramaBase
{
    public static readonly DependencyProperty ModeloReferenciaProperty =
        Prop<ModeloReferencia, DiagramaSeccion>(nameof(ModeloReferencia), ModeloReferencia.DatumPlanoExterno);
    public static readonly DependencyProperty EspesorProperty = Prop<double, DiagramaSeccion>(nameof(Espesor), 3d);
    public static readonly DependencyProperty ProfundidadObjetivoProperty = Prop<double, DiagramaSeccion>(nameof(ProfundidadObjetivo), 0d);
    public static readonly DependencyProperty ProfundidadMinimaProperty = Prop<double?, DiagramaSeccion>(nameof(ProfundidadMinima), null);
    public static readonly DependencyProperty ProfundidadMaximaProperty = Prop<double?, DiagramaSeccion>(nameof(ProfundidadMaxima), null);
    public static readonly DependencyProperty AnchoObjetivoProperty = Prop<double?, DiagramaSeccion>(nameof(AnchoObjetivo), null);
    public static readonly DependencyProperty ExcesoMaximoProperty = Prop<double?, DiagramaSeccion>(nameof(ExcesoMaximo), null);
    public static readonly DependencyProperty BordeCercanoProperty = Prop<double?, DiagramaSeccion>(nameof(BordeCercano), null);
    public static readonly DependencyProperty BordeLejanoProperty = Prop<double?, DiagramaSeccion>(nameof(BordeLejano), null);
    public static readonly DependencyProperty ProfundidadProperty = Prop<double?, DiagramaSeccion>(nameof(Profundidad), null);
    public static readonly DependencyProperty ExcesoProperty = Prop<double?, DiagramaSeccion>(nameof(Exceso), null);
    public static readonly DependencyProperty CampoResaltadoProperty = Prop<string, DiagramaSeccion>(nameof(CampoResaltado), "");

    public ModeloReferencia ModeloReferencia { get => (ModeloReferencia)GetValue(ModeloReferenciaProperty); set => SetValue(ModeloReferenciaProperty, value); }
    public double Espesor { get => (double)GetValue(EspesorProperty); set => SetValue(EspesorProperty, value); }
    public double ProfundidadObjetivo { get => (double)GetValue(ProfundidadObjetivoProperty); set => SetValue(ProfundidadObjetivoProperty, value); }
    public double? ProfundidadMinima { get => (double?)GetValue(ProfundidadMinimaProperty); set => SetValue(ProfundidadMinimaProperty, value); }
    public double? ProfundidadMaxima { get => (double?)GetValue(ProfundidadMaximaProperty); set => SetValue(ProfundidadMaximaProperty, value); }
    public double? AnchoObjetivo { get => (double?)GetValue(AnchoObjetivoProperty); set => SetValue(AnchoObjetivoProperty, value); }
    public double? ExcesoMaximo { get => (double?)GetValue(ExcesoMaximoProperty); set => SetValue(ExcesoMaximoProperty, value); }
    public double? BordeCercano { get => (double?)GetValue(BordeCercanoProperty); set => SetValue(BordeCercanoProperty, value); }
    public double? BordeLejano { get => (double?)GetValue(BordeLejanoProperty); set => SetValue(BordeLejanoProperty, value); }
    public double? Profundidad { get => (double?)GetValue(ProfundidadProperty); set => SetValue(ProfundidadProperty, value); }
    public double? Exceso { get => (double?)GetValue(ExcesoProperty); set => SetValue(ExcesoProperty, value); }
    /// <summary>Nombre de la propiedad cuya cota se destaca, o "".</summary>
    public string CampoResaltado { get => (string)GetValue(CampoResaltadoProperty); set => SetValue(CampoResaltadoProperty, value); }

    public DiagramaSeccion() : base("Sección transversal del cordón de soldadura") { }

    protected override Size TamPreferido => new(380, 270);

    private bool Res(string campo) => CampoResaltado == campo;
    private Pen Cota(string campo) => Res(campo) ? Lapiz(PincelPrimario, 2.5) : Lapiz(PincelSecundario, 1);
    private Brush Tinta(string campo) => Res(campo) ? PincelPrimario : PincelTexto;
    private FormattedText Rotulo(string texto, string campo) => Texto(texto, Tinta(campo), negrita: Res(campo));

    /// <summary>Rótulo de la columna derecha: altura que señala y desde qué x sale su guía.</summary>
    private sealed record Lateral(FormattedText Texto, string Campo, double Y, double XOrigen);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(PincelFondo, null, new Rect(0, 0, w, h));
        if (w < 40 || h < 40) return;

        bool textos = w >= 220 && h >= 160;
        var modelo = ModeloReferencia;
        bool conDatum = modelo != ModeloReferencia.SoloCordon;

        // Medidas a dibujar: las reales y, si faltan, unas esquemáticas proporcionales al espesor.
        double t = Positivo(Espesor) ?? 3;
        double? vCerca = BordeCercano is double c && Valido(c) ? c : null;
        double? vLejos = BordeLejano is double l && Valido(l) ? l : null;
        double anchoBase = Positivo(AnchoObjetivo)
            ?? (vCerca.HasValue && vLejos.HasValue ? Positivo(Math.Abs(vLejos.Value - vCerca.Value)) : null)
            ?? t * 0.6;
        double cerca = Positivo(vCerca) ?? (Positivo(vLejos) is double vl ? Math.Max(vl - anchoBase, vl * 0.3) : t * 0.8);
        double lejos = Positivo(vLejos) ?? cerca + anchoBase;
        if (lejos < cerca) (cerca, lejos) = (lejos, cerca);
        double ancho = lejos - cerca > 1e-9 ? lejos - cerca : anchoBase;
        // Límite de proporciones para que un dato disparatado no borre el resto del dibujo.
        ancho = Math.Clamp(ancho, t * 0.08, t * 6);
        cerca = Math.Clamp(cerca, t * 0.15, t * 8);
        lejos = cerca + ancho;

        double prof = Positivo(Profundidad) ?? Positivo(ProfundidadObjetivo) ?? t * 0.6;
        double profDib = Math.Clamp(prof, t * 0.03, t * 1.15);
        double? exc = Positivo(Exceso);
        double excDib = Math.Clamp(exc ?? Positivo(ExcesoMaximo) ?? t * 0.08, t * 0.02, t * 0.35);

        // Zonas.
        int filas = conDatum ? (AnchoObjetivo.HasValue || Res("AnchoObjetivo") ? 3 : 2) : 1;
        const double altoFila = 19;
        double izq = textos ? 26 : 6;
        double colDer = textos ? Math.Min(112, w * 0.36) : 6;
        double arriba = textos ? filas * altoFila + 8 : 6;
        double abajo = textos ? 24 : 6;
        double anchoZona = w - izq - colDer, altoZona = h - arriba - abajo;
        if (anchoZona < 20 || altoZona < 20) return;

        double margenDer = Math.Max(ancho * 0.9, t * 0.7);
        double totalX = lejos + margenDer;
        double sx = anchoZona / totalX;
        // El hueco sobre la superficie incluye la línea de exceso máximo, para que no pise las cotas.
        double sobre = excDib;
        if (Positivo(ExcesoMaximo) is not null || Res("ExcesoMaximo"))
            sobre = Math.Max(sobre, Math.Clamp(Positivo(ExcesoMaximo) ?? t * 0.12, 0, t * 0.35));
        double sy = altoZona / (t * 1.18 + sobre);
        sx = Math.Min(sx, sy * 2.5);
        sy = Math.Min(sy, sx * 2.5);

        double xDatum = izq + Math.Max((anchoZona - totalX * sx) / 2, 0);
        double ySup = arriba + sobre * sy + 3;
        double yBase = ySup + t * sy;
        double x1 = xDatum + cerca * sx, x2 = xDatum + lejos * sx, xc = (x1 + x2) / 2;
        double xFin = xDatum + totalX * sx;
        double yFondo = ySup + profDib * sy;
        double yCorona = ySup - excDib * sy;

        // Pieza.
        double xPieza = modelo == ModeloReferencia.RadialDesdeCentro ? xDatum + Math.Min((x1 - xDatum) * 0.35, 30) : xDatum;
        var borde = Lapiz(PincelSecundario, 1);
        if (modelo == ModeloReferencia.ContornoPieza)
        {
            double panza = Math.Min((x1 - xDatum) * 0.35, 16);
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new Point(xDatum, ySup), true, true);
                s.LineTo(new Point(xFin, ySup), true, false);
                s.LineTo(new Point(xFin, yBase), true, false);
                s.LineTo(new Point(xDatum, yBase), true, false);
                s.BezierTo(new Point(xDatum + panza, ySup + (yBase - ySup) * 0.7),
                           new Point(xDatum + panza, ySup + (yBase - ySup) * 0.3),
                           new Point(xDatum, ySup), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(PincelPieza, borde, g);
        }
        else
            dc.DrawRectangle(PincelPieza, borde, new Rect(xPieza, ySup, Math.Max(xFin - xPieza, 0), t * sy));

        // Cordón: clavo estrecho con corona.
        double mitad = (x2 - x1) / 2;
        var cordon = new StreamGeometry();
        using (var s = cordon.Open())
        {
            s.BeginFigure(new Point(x1, ySup), true, true);
            s.QuadraticBezierTo(new Point(xc, ySup - 2 * (ySup - yCorona)), new Point(x2, ySup), true, true);
            s.BezierTo(new Point(xc + mitad * 0.35, ySup + (yFondo - ySup) * 0.2),
                       new Point(xc + mitad * 0.45, ySup + (yFondo - ySup) * 0.65),
                       new Point(xc + mitad * 0.18, ySup + (yFondo - ySup) * 0.93), true, true);
            s.QuadraticBezierTo(new Point(xc, yFondo + (yFondo - ySup) * 0.07),
                                new Point(xc - mitad * 0.18, ySup + (yFondo - ySup) * 0.93), true, true);
            s.BezierTo(new Point(xc - mitad * 0.45, ySup + (yFondo - ySup) * 0.65),
                       new Point(xc - mitad * 0.35, ySup + (yFondo - ySup) * 0.2),
                       new Point(x1, ySup), true, true);
        }
        cordon.Freeze();
        dc.DrawGeometry(PincelCordon, Lapiz(PincelTexto, 1), cordon);

        DibujarDatum(dc, modelo, xDatum, ySup, yBase);

        // ── Cotas verticales y límites, con rótulo en la columna derecha ──
        var laterales = new List<Lateral>();

        void LineaLimite(string campo, string nombre, double? valor, Brush color, double esquematico, params double[] guiones)
        {
            if (valor is null && !Res(campo)) return;
            double v = valor ?? esquematico;
            double y = ySup + Math.Clamp(v, 0, t * 1.15) * sy;
            dc.DrawLine(Lapiz(Res(campo) ? PincelPrimario : color, Res(campo) ? 2.5 : 1.3, guiones),
                        new Point(Math.Max(x1 - 24, xPieza), y), new Point(xFin, y));
            laterales.Add(new(Rotulo($"{nombre} {(valor is null ? "—" : Mm(v))}", campo), campo, y, xFin));
        }

        LineaLimite("ProfundidadMinima", "Mín.", Positivo(ProfundidadMinima), PincelAviso, t * 0.4, 6, 3);
        LineaLimite("ProfundidadObjetivo", "Objetivo", Positivo(ProfundidadObjetivo), PincelOk, t * 0.6, 2, 2);
        LineaLimite("ProfundidadMaxima", "Máx.", Positivo(ProfundidadMaxima), PincelError, t * 0.85, 6, 3);

        // Profundidad medida: flecha a la derecha del cordón.
        double xProf = Math.Min(x2 + 12, xFin - 4);
        var guia = Lapiz(PincelTexto, 0.8, 1, 2);
        dc.DrawLine(guia, new Point(xc, yFondo), new Point(xProf + 4, yFondo));
        DobleFlecha(dc, "Profundidad", new Point(xProf, ySup), new Point(xProf, yFondo));
        laterales.Add(new(Rotulo($"Prof. {(Positivo(Profundidad) is double pv ? Mm(pv) : "—")}", "Profundidad"),
                          "Profundidad", (ySup + yFondo) / 2, xProf));

        // Exceso (y su máximo).
        double xExc = Math.Min(x2 + 6, xFin - 4);
        dc.DrawLine(guia, new Point(xc, yCorona), new Point(xExc + 4, yCorona));
        DobleFlecha(dc, "Exceso", new Point(xExc, ySup), new Point(xExc, yCorona));
        laterales.Add(new(Rotulo($"Exceso {(Exceso is double ev && Valido(ev) ? Mm(ev) : "—")}", "Exceso"),
                          "Exceso", yCorona, xExc));
        if (Positivo(ExcesoMaximo) is not null || Res("ExcesoMaximo"))
        {
            double y = ySup - Math.Clamp(Positivo(ExcesoMaximo) ?? t * 0.12, 0, t * 0.35) * sy;
            y = Math.Max(y, 2);
            dc.DrawLine(Lapiz(Res("ExcesoMaximo") ? PincelPrimario : PincelError, Res("ExcesoMaximo") ? 2.5 : 1.3, 4, 2),
                        new Point(x1 - 8, y), new Point(x2 + 8, y));
            laterales.Add(new(Rotulo($"Exc. máx. {(Positivo(ExcesoMaximo) is double em ? Mm(em) : "—")}", "ExcesoMaximo"),
                              "ExcesoMaximo", y, x2 + 8));
        }

        // Espesor: en el extremo derecho de la pieza.
        DobleFlecha(dc, "Espesor", new Point(xFin - 1, ySup), new Point(xFin - 1, yBase));
        laterales.Add(new(Rotulo($"Espesor {(Positivo(Espesor) is double es ? Mm(es) : "—")}", "Espesor"),
                          "Espesor", yBase - 6, xFin));

        if (textos) DibujarLaterales(dc, laterales, xFin, w, h);

        // ── Cotas horizontales: una fila por cota ──
        void Horizontal(int fila, string campo, double desde, double hasta, string texto)
        {
            double y = textos ? fila * altoFila + altoFila + 1 : Math.Max(yCorona - 5 - (filas - fila) * 5, 2);
            var ext = Lapiz(Res(campo) ? PincelPrimario : PincelBorde, Res(campo) ? 1.5 : 1);
            dc.DrawLine(ext, new Point(desde, y - 3), new Point(desde, ySup));
            dc.DrawLine(ext, new Point(hasta, y - 3), new Point(hasta, ySup));
            DobleFlecha(dc, campo, new Point(desde, y), new Point(hasta, y));
            if (!textos) return;
            var ft = Rotulo(texto, campo);
            double x = Math.Clamp((desde + hasta) / 2 - ft.Width / 2, 2, Math.Max(w - ft.Width - 2, 2));
            dc.DrawText(ft, new Point(x, y - ft.Height - 1));
        }

        if (conDatum)
        {
            Horizontal(0, "BordeLejano", xDatum, x2, $"Borde lejano {(vLejos is double a ? Mm(a) : "—")}");
            Horizontal(1, "BordeCercano", xDatum, x1, $"Borde cercano {(vCerca is double b ? Mm(b) : "—")}");
            if (filas == 3)
                Horizontal(2, "AnchoObjetivo", x1, x2, $"Ancho obj. {(Positivo(AnchoObjetivo) is double an ? Mm(an) : "—")}");
        }
        else
        {
            double? medido = vCerca.HasValue && vLejos.HasValue ? Math.Abs(vLejos.Value - vCerca.Value) : null;
            string texto = Res("AnchoObjetivo") || medido is null
                ? $"Ancho {(Positivo(AnchoObjetivo) is double an ? "obj. " + Mm(an) : "—")}"
                : $"Ancho {Mm(medido.Value)}";
            string campo = CampoResaltado is "BordeCercano" or "BordeLejano" ? CampoResaltado : "AnchoObjetivo";
            Horizontal(0, campo, x1, x2, texto);
        }

        if (textos)
        {
            var nota = Texto(modelo switch
            {
                ModeloReferencia.DatumPlanoExterno => "Datum: cara plana externa · mm",
                ModeloReferencia.RadialDesdeCentro => "Datum: eje / centro de la pieza · mm",
                ModeloReferencia.DosFeatures => "Datum: línea entre dos features · mm",
                ModeloReferencia.ContornoPieza => "Datum: contorno de la pieza · mm",
                _ => "Sin datum: solo geometría del cordón · mm"
            }, PincelSecundario);
            nota.MaxTextWidth = w - 12;
            nota.MaxLineCount = 1;
            nota.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(nota, new Point(6, h - nota.Height - 3));
        }
    }

    private void DibujarDatum(DrawingContext dc, ModeloReferencia modelo, double x, double ySup, double yBase)
    {
        var arriba = new Point(x, Math.Max(ySup - 6, 0));
        switch (modelo)
        {
            case ModeloReferencia.DatumPlanoExterno:
                dc.DrawLine(Lapiz(PincelError, 3), arriba, new Point(x, yBase + 3));
                break;
            case ModeloReferencia.RadialDesdeCentro:
                dc.DrawLine(Lapiz(PincelError, 2, 8, 2, 2, 2), arriba, new Point(x, yBase + 6));
                break;
            case ModeloReferencia.DosFeatures:
                dc.DrawLine(Lapiz(PincelError, 1.5, 5, 3), arriba, new Point(x, yBase + 4));
                double r = Math.Clamp((yBase - ySup) * 0.12, 2, 6);
                foreach (double f in new[] { 0.25, 0.75 })
                    dc.DrawEllipse(PincelFondo, Lapiz(PincelError, 2), new Point(x, ySup + (yBase - ySup) * f), r, r);
                break;
            case ModeloReferencia.ContornoPieza:
                dc.DrawLine(Lapiz(PincelError, 1.5, 5, 3), arriba, new Point(x, yBase + 4));
                dc.DrawEllipse(PincelError, null, new Point(x, ySup), 3.5, 3.5);
                break;
        }
    }

    private void DobleFlecha(DrawingContext dc, string campo, Point a, Point b)
    {
        var lapiz = Cota(campo);
        dc.DrawLine(lapiz, a, b);
        double largo = Math.Min(Res(campo) ? 9 : 6, (b - a).Length / 2);
        if (largo < 2) return;
        Punta(dc, lapiz.Brush, a, b, largo);
        Punta(dc, lapiz.Brush, b, a, largo);
    }

    /// <summary>Reparte los rótulos de la columna derecha sin encimarlos y traza sus guías.</summary>
    private void DibujarLaterales(DrawingContext dc, List<Lateral> items, double xFin, double w, double h)
    {
        double xTexto = xFin + 12;
        if (w - xTexto < 30) return;

        double alto = items.Max(i => i.Texto.Height);
        double tope = h - 20; // encima de la nota del pie
        int caben = Math.Max((int)(tope / alto), 0);
        // Si no caben todos, sobreviven el resaltado y las medidas principales.
        var orden = items
            .OrderBy(i => Res(i.Campo) ? 0 : i.Campo is "Profundidad" or "Espesor" ? 1 : 2)
            .Take(caben)
            .OrderBy(i => i.Y)
            .ToList();

        var ys = orden.Select(i => i.Y - alto / 2).ToList();
        for (int i = 0; i < ys.Count; i++)
            ys[i] = Math.Max(ys[i], i == 0 ? 0 : ys[i - 1] + alto);
        for (int i = ys.Count - 1; i >= 0; i--)
            ys[i] = Math.Min(ys[i], i == ys.Count - 1 ? tope - alto : ys[i + 1] - alto);

        for (int i = 0; i < orden.Count; i++)
        {
            var it = orden[i];
            var guia = Res(it.Campo) ? Lapiz(PincelPrimario, 1.2) : Lapiz(PincelSecundario, 0.6, 2, 2);
            dc.DrawLine(guia, new Point(it.XOrigen, it.Y), new Point(xTexto - 2, ys[i] + alto / 2));
            it.Texto.MaxTextWidth = w - xTexto - 2;
            it.Texto.MaxLineCount = 1;
            it.Texto.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(it.Texto, new Point(xTexto, ys[i]));
        }
    }
}
