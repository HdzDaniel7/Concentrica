using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Soldadura.App.Controls.Diagramas;

/// <summary>Base de las plantas (polar y lineal): puntos con clic y tooltip.</summary>
public abstract class DiagramaPlantaBase : DiagramaBase
{
    public static readonly DependencyProperty PuntosProperty =
        Prop<IReadOnlyList<PuntoPolar>?, DiagramaPlantaBase>(nameof(Puntos), null,
            (d, _) => ((DiagramaPlantaBase)d).CerrarAyuda());
    public static readonly DependencyProperty PuntoClicCommandProperty =
        Prop<ICommand?, DiagramaPlantaBase>(nameof(PuntoClicCommand), null);

    public IReadOnlyList<PuntoPolar>? Puntos
    {
        get => (IReadOnlyList<PuntoPolar>?)GetValue(PuntosProperty);
        set => SetValue(PuntosProperty, value);
    }

    /// <summary>Se ejecuta al hacer clic sobre un punto; parámetro = número de muestra.</summary>
    public ICommand? PuntoClicCommand
    {
        get => (ICommand?)GetValue(PuntoClicCommandProperty);
        set => SetValue(PuntoClicCommandProperty, value);
    }

    /// <summary>Posiciones en pantalla dibujadas en el último render (para el clic).</summary>
    protected readonly List<(Point Pos, PuntoPolar Punto)> Zonas = [];

    private readonly ToolTip _ayuda = new() { Placement = PlacementMode.Mouse };
    private PuntoPolar? _sobre;

    protected DiagramaPlantaBase(string nombre) : base(nombre)
    {
        Unloaded += (_, _) => CerrarAyuda();
    }

    protected abstract string TextoAyuda(PuntoPolar p);

    public PuntoPolar? PuntoEn(Point pos) => Zonas
        .Select(z => (z.Punto, Distancia: (z.Pos - pos).Length))
        .Where(z => z.Distancia <= 10)
        .OrderBy(z => z.Distancia)
        .Select(z => z.Punto)
        .FirstOrDefault();

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = PuntoEn(e.GetPosition(this));
        if (Equals(p, _sobre)) return;
        CerrarAyuda();
        if (p is null) return;
        _sobre = p;
        Cursor = Cursors.Hand;
        _ayuda.PlacementTarget = this;
        _ayuda.Content = TextoAyuda(p);
        _ayuda.IsOpen = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        CerrarAyuda();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (PuntoEn(e.GetPosition(this)) is { } p && PuntoClicCommand?.CanExecute(p.Numero) == true)
        {
            PuntoClicCommand.Execute(p.Numero);
            e.Handled = true;
        }
    }

    private void CerrarAyuda()
    {
        _sobre = null;
        _ayuda.IsOpen = false;
        ClearValue(CursorProperty);
    }

    protected static string NombreEstado(EstadoPunto e) => e switch
    {
        EstadoPunto.Ok => "dentro de especificación",
        EstadoPunto.Revisar => "revisar",
        EstadoPunto.Fuera => "fuera de especificación",
        _ => "sin datos"
    };

    protected void Marcador(DrawingContext dc, Point c, PuntoPolar p)
    {
        if (p.Seleccionado)
            dc.DrawEllipse(null, Lapiz(PincelPrimario, 2.5), c, 9, 9);
        Brush relleno = p.Estado switch
        {
            EstadoPunto.Ok => PincelOk,
            EstadoPunto.Revisar => PincelAviso,
            EstadoPunto.Fuera => PincelError,
            _ => PincelFondo
        };
        var borde = Lapiz(p.Estado == EstadoPunto.SinDatos ? PincelSecundario : PincelTexto, 1);
        // La forma acompaña al color: rombo = fuera, cuadrado = revisar, círculo = bien / sin datos.
        if (p.Estado == EstadoPunto.Fuera)
            dc.DrawGeometry(relleno, borde, Poligono(true,
                [new(c.X, c.Y - 6.5), new(c.X + 6.5, c.Y), new(c.X, c.Y + 6.5), new(c.X - 6.5, c.Y)]));
        else if (p.Estado == EstadoPunto.Revisar)
            dc.DrawRectangle(relleno, borde, new Rect(c.X - 4.5, c.Y - 4.5, 9, 9));
        else
            dc.DrawEllipse(relleno, borde, c, 5, 5);
    }

    /// <summary>Factor «redondo» (1, 2, 5, 10…) no mayor que el pedido.</summary>
    protected static double FactorRedondo(double f)
    {
        if (!(f >= 1) || !double.IsFinite(f)) return 1;
        double pot = Math.Pow(10, Math.Floor(Math.Log10(f)));
        double m = f / pot;
        return (m >= 5 ? 5 : m >= 2 ? 2 : 1) * pot;
    }
}
