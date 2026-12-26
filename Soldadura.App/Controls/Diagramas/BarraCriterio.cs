using System.Windows;
using System.Windows.Media;
using Soldadura.Core.Normas;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>Medidor horizontal de un criterio: zona pasa, zona revisar, zona no pasa y marcador del valor.</summary>
public sealed class BarraCriterio : DiagramaBase
{
    public static readonly DependencyProperty ValorProperty = Prop<double, BarraCriterio>(nameof(Valor), double.NaN, Anunciar);
    public static readonly DependencyProperty LimiteProperty = Prop<double, BarraCriterio>(nameof(Limite), double.NaN, Anunciar);
    public static readonly DependencyProperty MargenProperty = Prop<double, BarraCriterio>(nameof(Margen), 0d);
    public static readonly DependencyProperty EsMinimoProperty = Prop<bool, BarraCriterio>(nameof(EsMinimo), false, Anunciar);
    public static readonly DependencyProperty EstadoProperty = Prop<Veredicto, BarraCriterio>(nameof(Estado), Veredicto.Pasa, Anunciar);

    public double Valor { get => (double)GetValue(ValorProperty); set => SetValue(ValorProperty, value); }
    public double Limite { get => (double)GetValue(LimiteProperty); set => SetValue(LimiteProperty, value); }
    public double Margen { get => (double)GetValue(MargenProperty); set => SetValue(MargenProperty, value); }
    public bool EsMinimo { get => (bool)GetValue(EsMinimoProperty); set => SetValue(EsMinimoProperty, value); }
    public Veredicto Estado { get => (Veredicto)GetValue(EstadoProperty); set => SetValue(EstadoProperty, value); }

    public BarraCriterio() : base("Medidor de criterio") { }

    protected override Size TamPreferido => new(140, 14);

    private static void Anunciar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var b = (BarraCriterio)d;
        System.Windows.Automation.AutomationProperties.SetName(b,
            $"Criterio: valor {Mm(b.Valor, "0.000")}, {(b.EsMinimo ? "mínimo" : "máximo")} {Mm(b.Limite, "0.000")}, {b.Estado}");
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 8 || h < 4) return;

        double alto = Math.Min(h - 2, 8), y = (h - alto) / 2;
        var barra = new Rect(0, y, w, alto);
        if (!Valido(Limite))
        {
            dc.DrawRectangle(Translucido(PincelSecundario, 0.25), null, barra);
            return;
        }

        double margen = Valido(Margen) ? Math.Abs(Margen) : 0;
        bool hayValor = Valido(Valor);
        double min = Math.Min(0, Math.Min(Limite - margen, hayValor ? Valor : 0));
        double max = Math.Max((Limite + margen) * 1.35, hayValor ? Valor * 1.1 : 0);
        if (max - min < 1e-9) max = min + 1;
        double X(double v) => Math.Clamp((v - min) / (max - min), 0, 1) * w;

        double a = X(Limite - margen), b = X(Limite + margen);
        if (margen > 0 && b - a < 4) // que la banda de revisión siempre se vea
        {
            double c = (a + b) / 2;
            a = Math.Max(c - 2, 0);
            b = Math.Min(c + 2, w);
        }

        Brush bajo = EsMinimo ? PincelError : PincelOk, alta = EsMinimo ? PincelOk : PincelError;
        dc.DrawRectangle(Translucido(bajo, 0.4), null, new Rect(0, y, a, alto));
        dc.DrawRectangle(Translucido(PincelAviso, 0.65), null, new Rect(a, y, b - a, alto));
        dc.DrawRectangle(Translucido(alta, 0.4), null, new Rect(b, y, w - b, alto));
        dc.DrawLine(Lapiz(PincelTexto, 1), new Point(X(Limite), y), new Point(X(Limite), y + alto));

        if (!hayValor) return;
        Brush estado = Estado switch
        {
            Veredicto.Pasa => PincelOk,
            Veredicto.Revisar => PincelAviso,
            _ => PincelError
        };
        double x = Math.Clamp(X(Valor), 3, w - 3);
        dc.DrawRoundedRectangle(estado, Lapiz(PincelTexto, 1), new Rect(x - 3, 0.5, 6, h - 1), 2, 2);
    }
}
