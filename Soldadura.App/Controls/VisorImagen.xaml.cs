using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Soldadura.App.Imagen;
using Soldadura.App.ViewModels;
using Soldadura.Core.Imagen;

namespace Soldadura.App.Controls;

/// <summary>
/// Lienzo de imagen con zoom (rueda, centrado en el cursor), pan (arrastre), ajustar-a-ventana y 1:1.
/// El lienzo mide exactamente PixelWidth×PixelHeight (sea cual sea el DPI del archivo), así que sus
/// coordenadas son píxeles. El overlay se crea una sola vez y después solo se reposiciona.
/// La matemática px→mm vive en Soldadura.Core/Imagen; aquí solo la interacción.
/// </summary>
public partial class VisorImagen : UserControl
{
    private const double FactorZoom = 1.15;
    private const double UmbralClicPx = 3;
    private const double RadioMarcaPx = 10;

    private VisorImagenViewModel? _vm;
    private bool _arrastrando;
    private bool _movido;
    private bool _ajustado = true;
    private Point _ultimo;
    private Point _inicio;
    private Herramienta? _marcaPulsada;
    private Vector _desfase;

    // --- Elementos del overlay ---
    private sealed record Cota(Line Linea, Line Tick, Border Etiqueta, TextBlock Texto);
    private sealed record Punto(Ellipse Aro, Line Horizontal, Line Vertical, TextBlock Nombre);

    private readonly Line _datum;
    private readonly Line _superficie;
    private readonly Line _calibracion;
    private readonly Cota[] _cotas;
    private readonly Punto[] _puntos;
    private readonly Ellipse[] _extremos;

    public VisorImagen()
    {
        InitializeComponent();

        _datum = Linea(Brushes.Yellow, 1.5);
        _datum.StrokeDashArray = new DoubleCollection { 4, 3 };
        _superficie = Linea(Brushes.Lime, 1.5);
        _cotas = new[] { NuevaCota(Brushes.Orange), NuevaCota(Brushes.Orange), NuevaCota(Brushes.Cyan), NuevaCota(Brushes.Magenta) };
        _calibracion = Linea(Brushes.White, 2);
        _extremos = new[] { Aro(), Aro() };
        foreach (var a in _extremos) a.Stroke = Brushes.White;
        _puntos = Enumerable.Range(0, 8).Select(_ =>
        {
            var p = new Punto(Aro(), Linea(Brushes.White, 1), Linea(Brushes.White, 1),
                new TextBlock { FontSize = 11, FontWeight = FontWeights.Bold, Visibility = Visibility.Collapsed });
            overlay.Children.Add(p.Nombre);
            return p;
        }).ToArray();

        DataContextChanged += (_, _) => Conectar(DataContext as VisorImagenViewModel);
        Loaded += (_, _) =>
        {
            Conectar(DataContext as VisorImagenViewModel);
            _vm?.RefrescarCatalogoCommand.Execute(null);
        };
        Unloaded += (_, _) => Conectar(null);
        PreviewKeyDown += OnTecla;
        // Tras un clic de ratón en un botón, el foco vuelve al visor para que sigan los atajos.
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) =>
        {
            if (InputManager.Current.MostRecentInputDevice is MouseDevice) Focus();
        }));
    }

    private void OnArrastrar(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnSoltar(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_vm is not null && e.Data.GetData(DataFormats.FileDrop) is string[] rutas)
            await _vm.AbrirRutasAsync(rutas);
    }

    private void Conectar(VisorImagenViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.MarcasCambiadas -= OnMarcasCambiadas;
        }
        _vm = vm;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.MarcasCambiadas += OnMarcasCambiadas;
        }
        MostrarImagen();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VisorImagenViewModel.ImagenActual))
            MostrarImagen();
        else if (e.PropertyName == nameof(VisorImagenViewModel.ColorMarca))
            ActualizarOverlay();
        else if (e.PropertyName == nameof(VisorImagenViewModel.GuiaAmpliada) && _vm?.GuiaAmpliada == true)
            Dispatcher.BeginInvoke(() => cerrarGuia.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        else if (e.PropertyName == nameof(VisorImagenViewModel.RutaSeleccionada) && _vm?.RutaSeleccionada is { } ruta)
            miniaturas.ScrollIntoView(ruta);
    }

    private void OnMarcasCambiadas(object? sender, EventArgs e) => ActualizarOverlay();

    private void MostrarImagen()
    {
        _arrastrando = false;
        _marcaPulsada = null;
        var bmp = _vm?.ImagenActual;
        imagen.Source = bmp;
        // Tamaño explícito en píxeles: sin esto, una imagen de 300 DPI se dibujaría a otro tamaño.
        lienzo.Width = imagen.Width = bmp?.PixelWidth ?? 0;
        lienzo.Height = imagen.Height = bmp?.PixelHeight ?? 0;
        _ajustado = true;
        Ajustar();
    }

    // --- Zoom / pan ---

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (imagen.Source is null) return;
        double factor = e.Delta > 0 ? FactorZoom : 1.0 / FactorZoom;
        Point cursor = e.GetPosition(viewport);

        double wx = (cursor.X - traslado.X) / escala.ScaleX;
        double wy = (cursor.Y - traslado.Y) / escala.ScaleY;

        double s = Math.Clamp(escala.ScaleX * factor, 0.02, 50);
        escala.ScaleX = escala.ScaleY = s;
        traslado.X = cursor.X - wx * s;
        traslado.Y = cursor.Y - wy * s;
        _ajustado = false;
        ActualizarVista();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        if (imagen.Source is null || _vm is null) return;
        _arrastrando = true;
        _movido = false;
        _inicio = _ultimo = e.GetPosition(viewport);

        Point px = e.GetPosition(lienzo);
        _marcaPulsada = _vm.ModoCalibracion ? null : _vm.BuscarMarca(px.X, px.Y, RadioMarcaPx / escala.ScaleX);
        if (_marcaPulsada is { } h && _vm.Marca(h) is { } m)
            _desfase = new Point(m.X, m.Y) - px;
        viewport.CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_arrastrando || _vm is null) return;
        Point p = e.GetPosition(viewport);
        Vector d = p - _ultimo;
        _ultimo = p;
        if (!_movido)
        {
            if ((p - _inicio).Length <= UmbralClicPx) return;
            _movido = true;
            d = p - _inicio;
            if (_marcaPulsada is { } inicial) _vm.IniciarArrastre(inicial);
        }

        if (_marcaPulsada is { } h)
        {
            Point destino = e.GetPosition(lienzo) + _desfase;
            _vm.MoverMarca(h, destino.X, destino.Y);
        }
        else
        {
            traslado.X += d.X;
            traslado.Y += d.Y;
            _ajustado = false;
            ActualizarOverlay();
        }
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_arrastrando) return;
        _arrastrando = false;
        viewport.ReleaseMouseCapture();
        if (_movido || _vm is null) return;

        if (_marcaPulsada is { } h && _vm.PasoActivo is null)
            _vm.SeleccionarMarca(h);
        else
        {
            Point px = e.GetPosition(lienzo); // coords de píxel (antes del RenderTransform)
            _vm.FijarPunto(px.X, px.Y);
        }
    }

    private void OnLostCapture(object sender, MouseEventArgs e) => _arrastrando = false;

    private void OnAjustar(object sender, RoutedEventArgs e)
    {
        _ajustado = true;
        Ajustar();
    }

    private void OnUnoAUno(object sender, RoutedEventArgs e)
    {
        if (imagen.Source is null) return;
        _ajustado = false;
        escala.ScaleX = escala.ScaleY = 1;
        Centrar();
    }

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // En ventanas pequeñas la guía se encoge para no tapar la pieza.
        guia.Width = Math.Clamp(e.NewSize.Width * 0.3, 156, 220);
        guia.Height = guia.Width * 0.72;
        if (_ajustado) Ajustar(); // si el usuario hizo zoom, se respeta
    }

    private void Ajustar()
    {
        if (imagen.Source is BitmapSource bmp && viewport.ActualWidth > 0 && viewport.ActualHeight > 0)
        {
            double s = Math.Min(viewport.ActualWidth / bmp.PixelWidth, viewport.ActualHeight / bmp.PixelHeight);
            escala.ScaleX = escala.ScaleY = s > 0 ? s : 1;
        }
        Centrar();
    }

    private void Centrar()
    {
        if (imagen.Source is BitmapSource bmp)
        {
            traslado.X = (viewport.ActualWidth - bmp.PixelWidth * escala.ScaleX) / 2;
            traslado.Y = (viewport.ActualHeight - bmp.PixelHeight * escala.ScaleY) / 2;
        }
        ActualizarVista();
    }

    private void ActualizarVista()
    {
        textoZoom.Text = imagen.Source is null ? "" : $"{escala.ScaleX * 100:0} %";
        // Muy ampliada: píxeles nítidos para marcar con precisión.
        RenderOptions.SetBitmapScalingMode(imagen,
            escala.ScaleX >= 3 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        ActualizarOverlay();
    }

    // --- Teclado ---

    private void OnTecla(object sender, KeyEventArgs e)
    {
        if (_vm is null) return;
        if (_vm.GuiaAmpliada)
        {
            // Con el ejemplo delante, los atajos no deben tocar las marcas que no se ven.
            if (e.Key is Key.Escape or Key.Enter)
            {
                _vm.GuiaAmpliada = false;
                e.Handled = true;
                Focus();
            }
            else if (e.Key is not (Key.Tab or Key.Space or Key.Up or Key.Down or Key.PageUp or Key.PageDown)) e.Handled = true;
            return;
        }
        var foco = Keyboard.FocusedElement;

        if (foco is TextBox caja)
        {
            if (e.Key == Key.Enter && ReferenceEquals(caja, cajaAngulo))
            {
                caja.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                e.Handled = Ejecutar(_vm.CrearMuestraCommand);
            }
            return; // el resto de teclas son del cuadro de texto
        }
        if (foco is ComboBox or ComboBoxItem) return;

        bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (control)
        {
            if (e.Key == Key.Z) e.Handled = Ejecutar(_vm.DeshacerCommand);
            else if (e.Key == Key.Y) e.Handled = Ejecutar(_vm.RehacerCommand);
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;

        int numero = e.Key is >= Key.D1 and <= Key.D8 ? e.Key - Key.D1
            : e.Key is >= Key.NumPad1 and <= Key.NumPad8 ? e.Key - Key.NumPad1 : -1;
        if (numero >= 0)
        {
            _vm.ActivarPasoCommand.Execute((Herramienta)numero);
            e.Handled = true;
            return;
        }

        e.Handled = e.Key switch
        {
            Key.Left => Ejecutar(_vm.ImagenAnteriorCommand),
            Key.Right => Ejecutar(_vm.ImagenSiguienteCommand),
            Key.Delete => Ejecutar(_vm.EliminarMarcaCommand),
            Key.R => Ejecutar(_vm.UsarPuntoAnteriorCommand),
            Key.Escape when _vm.ModoCalibracion => Ejecutar(_vm.CancelarCalibracionCommand),
            Key.Enter when foco is not ButtonBase => Ejecutar(_vm.CrearMuestraCommand),
            _ => false
        };
    }

    private static bool Ejecutar(ICommand comando)
    {
        if (comando.CanExecute(null)) comando.Execute(null);
        return true;
    }

    // --- Overlay (tamaño constante en pantalla) ---

    private Line Linea(Brush color, double grosor)
    {
        var l = new Line { Stroke = color, StrokeThickness = grosor, Visibility = Visibility.Collapsed };
        overlay.Children.Add(l);
        return l;
    }

    private Ellipse Aro()
    {
        var a = new Ellipse { Width = 10, Height = 10, StrokeThickness = 2, Visibility = Visibility.Collapsed };
        overlay.Children.Add(a);
        return a;
    }

    private Cota NuevaCota(Brush color)
    {
        var texto = new TextBlock { Foreground = color, FontSize = 11, FontFamily = new FontFamily("Consolas") };
        var etiqueta = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), Padding = new Thickness(3, 0, 3, 0),
            Child = texto, Visibility = Visibility.Collapsed
        };
        var cota = new Cota(Linea(color, 1.5), Linea(color, 1.5), etiqueta, texto);
        overlay.Children.Add(etiqueta);
        return cota;
    }

    private void ActualizarOverlay()
    {
        bool visible = _vm is not null && imagen.Source is not null;
        double s = escala.ScaleX;
        Point? Pantalla(Punto2D? p) => visible && p is { } q ? new Point(q.X * s + traslado.X, q.Y * s + traslado.Y) : null;
        Point? De(Herramienta h) => Pantalla(_vm?.Marca(h));

        var datumA = De(Herramienta.DatumA);
        var datumB = De(Herramienta.DatumB);
        var supA = De(Herramienta.SuperficieA);
        var supB = De(Herramienta.SuperficieB);
        Recta(_datum, datumA, datumB);
        Recta(_superficie, supA, supB);

        Acotar(_cotas[0], Herramienta.BordeCercano, datumA, datumB, "BC");
        Acotar(_cotas[1], Herramienta.BordeLejano, datumA, datumB, "BL");
        Acotar(_cotas[2], Herramienta.Fondo, supA, supB, "P");
        Acotar(_cotas[3], Herramienta.Corona, supA, supB, "E");

        Brush pincel = _vm?.PincelMarca ?? Brushes.Yellow;
        for (int i = 0; i < _puntos.Length; i++)
        {
            var p = _puntos[i];
            var h = (Herramienta)i;
            if (De(h) is not { } c)
            {
                p.Aro.Visibility = p.Horizontal.Visibility = p.Vertical.Visibility = p.Nombre.Visibility = Visibility.Collapsed;
                continue;
            }
            bool elegida = _vm!.MarcaSeleccionada == h;
            double r = elegida ? 8 : 5;
            p.Aro.Width = p.Aro.Height = r * 2;
            p.Aro.StrokeThickness = elegida ? 3 : 2;
            p.Aro.Stroke = p.Horizontal.Stroke = p.Vertical.Stroke = p.Nombre.Foreground = pincel;
            Colocar(p.Aro, c.X - r, c.Y - r);
            Trazar(p.Horizontal, new Point(c.X - 3, c.Y), new Point(c.X + 3, c.Y));
            Trazar(p.Vertical, new Point(c.X, c.Y - 3), new Point(c.X, c.Y + 3));
            p.Nombre.Text = _vm.Pasos[i].NombreCorto;
            Colocar(p.Nombre, c.X + 9, c.Y - 16);
        }

        var c1 = Pantalla(_vm?.CalibPunto1);
        var c2 = Pantalla(_vm?.CalibPunto2);
        if (c1 is { } a && c2 is { } b) Trazar(_calibracion, a, b);
        else _calibracion.Visibility = Visibility.Collapsed;
        Extremo(_extremos[0], c1);
        Extremo(_extremos[1], c2);

        void Recta(Line linea, Point? a, Point? b)
        {
            if (a is { } p && b is { } q && imagen.Source is BitmapSource bmp)
            {
                // Se recorta al rectángulo de la imagen (en coordenadas de pantalla).
                Vector origen = new(traslado.X, traslado.Y);
                if (GeometriaOverlay.Extender(p - origen, q - origen, bmp.PixelWidth * s, bmp.PixelHeight * s) is (var i, var f))
                {
                    Trazar(linea, i + origen, f + origen);
                    return;
                }
            }
            linea.Visibility = Visibility.Collapsed;
        }

        void Acotar(Cota cota, Herramienta h, Point? a, Point? b, string prefijo)
        {
            if (De(h) is not { } m || a is not { } p || b is not { } q || (q - p).Length < 1e-9)
            {
                cota.Linea.Visibility = cota.Tick.Visibility = cota.Etiqueta.Visibility = Visibility.Collapsed;
                return;
            }
            Point pie = GeometriaOverlay.Pie(m, p, q);
            var normal = new Vector(p.Y - q.Y, q.X - p.X);
            normal.Normalize();
            Trazar(cota.Linea, m, pie);
            Trazar(cota.Tick, pie + normal * 6, pie - normal * 6);
            cota.Texto.Text = $"{prefijo} {(m - pie).Length / s * _vm!.EscalaMmPorPixel:0.000} mm";
            cota.Etiqueta.Visibility = Visibility.Visible;
            Colocar(cota.Etiqueta, (m.X + pie.X) / 2 + 4, (m.Y + pie.Y) / 2 - 8);
        }
    }

    private static void Extremo(Ellipse aro, Point? p)
    {
        aro.Visibility = p is null ? Visibility.Collapsed : Visibility.Visible;
        if (p is { } c) Colocar(aro, c.X - 5, c.Y - 5);
    }

    private static void Trazar(Line l, Point a, Point b)
    {
        l.X1 = a.X; l.Y1 = a.Y; l.X2 = b.X; l.Y2 = b.Y;
        l.Visibility = Visibility.Visible;
    }

    private static void Colocar(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        e.Visibility = Visibility.Visible;
    }
}
