using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using Soldadura.App.Visor3D;

namespace Soldadura.App.Controls;

public partial class VistaWeld3D : UserControl
{
    private bool _camaraInicializada;

    public VistaWeld3D()
    {
        InitializeComponent();

        SizeChanged += (_, _) => ActualizarLabels();
        if (viewport.Camera is not null)
            viewport.Camera.Changed += (_, _) => ActualizarLabels();

        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is Visor3DViewModel oldVm)
            {
                oldVm.PropertyChanged -= OnVmPropertyChanged;
                oldVm.ObtenerSnapshot = null;
                oldVm.FijarVisible(false);
            }
            if (e.NewValue is Visor3DViewModel newVm)
            {
                newVm.PropertyChanged += OnVmPropertyChanged;
                newVm.ObtenerSnapshot = RenderABytes;
                newVm.FijarVisible(IsVisible);
                ReconstruirLabels();
            }
        };

        IsVisibleChanged += (_, _) =>
        {
            (DataContext as Visor3DViewModel)?.FijarVisible(IsVisible);
            // Tras hacerse visible la proyección aún no es válida hasta el siguiente layout.
            if (IsVisible) Dispatcher.BeginInvoke(ActualizarLabels, System.Windows.Threading.DispatcherPriority.Loaded);
        };
    }

    // ── Cámara ───────────────────────────────────────────────────────────────────

    private void OnIsometrica(object sender, RoutedEventArgs e) => VistaIsometrica();
    private void OnSuperior(object sender, RoutedEventArgs e) => VistaSuperior();
    private void OnLateral(object sender, RoutedEventArgs e) => VistaLateral();
    private void OnAjustar(object sender, RoutedEventArgs e) => Reencuadrar();

    /// <summary>Vuelve a encuadrar la pieza conservando el ángulo de vista.</summary>
    internal void Reencuadrar()
    {
        if (viewport.Camera is PerspectiveCamera cam) Encuadrar(cam.LookDirection, cam.UpDirection);
    }

    internal void VistaIsometrica()
    {
        double yaw = 225.0 * Math.PI / 180.0, pitch = 35.0 * Math.PI / 180.0;
        var haciaCamara = new Vector3D(Math.Cos(pitch) * Math.Cos(yaw), Math.Cos(pitch) * Math.Sin(yaw), Math.Sin(pitch));
        Encuadrar(-haciaCamara, new Vector3D(0, 0, 1));
    }

    /// <summary>Planta: marca 0° (+X) arriba, 90° a la derecha.</summary>
    internal void VistaSuperior() => Encuadrar(new Vector3D(0, 0, -1), new Vector3D(1, 0, 0));

    internal void VistaLateral() => Encuadrar(new Vector3D(1, 0, 0), new Vector3D(0, 0, 1));

    /// <summary>Coloca la cámara mirando al centro de la escena, a la distancia que encuadra la pieza.</summary>
    private void Encuadrar(Vector3D direccion, Vector3D arriba)
    {
        if (DataContext is not Visor3DViewModel vm || viewport.Camera is not PerspectiveCamera cam) return;
        if (direccion.LengthSquared < 1e-12) return;
        direccion.Normalize();

        // Se encuadra la escena completa (incluida la profundidad de los cordones), no solo el anillo.
        var caja = vm.Modelo.Bounds;
        var centro = caja.IsEmpty
            ? new Point3D()
            : new Point3D(caja.X + caja.SizeX / 2, caja.Y + caja.SizeY / 2, caja.Z + caja.SizeZ / 2);
        double radio = caja.IsEmpty
            ? vm.RadioRef * 1.7
            : new Vector3D(caja.SizeX, caja.SizeY, caja.SizeZ).Length / 2;

        // FieldOfView es horizontal: en paneles anchos hay que alejarse según la proporción.
        double aspecto = ActualWidth > 1 && ActualHeight > 1 ? ActualWidth / ActualHeight : 4.0 / 3.0;
        double d = radio * 0.9 / Math.Tan(45.0 / 2 * Math.PI / 180.0) * Math.Max(1, aspecto * 0.85);

        cam.FieldOfView   = 45;
        cam.Position      = centro - direccion * d;
        cam.LookDirection = direccion * d;
        cam.UpDirection   = arriba;
    }

    /// <summary>Renderiza la escena con una vista temporal, para exportar sin haber abierto la pestaña 3D.</summary>
    internal static byte[]? CapturarSinVista(Visor3DViewModel vm)
    {
        var temporal = new VistaWeld3D { DataContext = vm };
        try { return temporal.RenderABytes(); }
        finally { temporal.DataContext = null; }
    }

    // Resolución fija del render para el PDF (4:3), independiente del tamaño del panel.
    private const int RenderAncho = 1000;
    private const int RenderAlto  = 750;

    /// <summary>
    /// Renderiza la escena 3D a PNG en memoria a una resolución FIJA, independiente del tamaño
    /// (o visibilidad) del panel en pantalla. Compone un viewport off-screen con un clon del modelo
    /// y de la cámara actual, el fondo de la vista y las etiquetas reproyectadas. Devuelve null si
    /// no hay escena que renderizar.
    /// </summary>
    private byte[]? RenderABytes()
    {
        if (DataContext is not Visor3DViewModel vm) return null;
        vm.ConstruirSiPendiente();
        if (!vm.HayDatos) return null;
        if (viewport.Camera is null) return null;
        // Vista creada solo para exportar: aún no ha encuadrado la pieza.
        if (!_camaraInicializada && vm.Labels.Count > 0)
        {
            VistaIsometrica();
            _camaraInicializada = true;
        }

        const int w = RenderAncho, h = RenderAlto;

        // Viewport off-screen: mismo modelo (clonado para no compartir árbol visual) y la cámara
        // actual del usuario (clonada). Los parámetros de cámara no dependen del tamaño del panel,
        // así que la vista se conserva aunque el panel esté colapsado.
        var vp = new Viewport3D { Width = w, Height = h, ClipToBounds = true };
        vp.Camera = (Camera)viewport.Camera.Clone();
        vp.Children.Add(new ModelVisual3D { Content = vm.Modelo.Clone() });

        var host = new Grid
        {
            Width = w,
            Height = h,
            Background = new SolidColorBrush(Visor3DColores.Fondo)
        };
        host.Children.Add(vp);

        // Primer layout para que el viewport tenga matriz de proyección válida.
        host.Measure(new Size(w, h));
        host.Arrange(new Rect(0, 0, w, h));
        host.UpdateLayout();

        // Etiquetas: reproyectadas contra el viewport off-screen ya dimensionado.
        var canvas = ConstruirCanvasEtiquetas(vp, vm, w, h);
        if (canvas is not null)
        {
            host.Children.Add(canvas);
            host.Measure(new Size(w, h));
            host.Arrange(new Rect(0, 0, w, h));
            host.UpdateLayout();
        }

        var rt = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rt.Render(host);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rt));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static Canvas? ConstruirCanvasEtiquetas(Viewport3D vp, Visor3DViewModel vm, double w, double h)
    {
        if (vm.Labels.Count == 0) return null;

        var canvas = new Canvas { Width = w, Height = h, IsHitTestVisible = false };
        foreach (var lbl in vm.Labels)
        {
            var pt2d = Viewport3DHelper.Point3DtoPoint2D(vp, new Point3D(lbl.X, lbl.Y, lbl.Z));
            if (double.IsNaN(pt2d.X) || double.IsNaN(pt2d.Y)) continue;

            var tb = CrearEtiqueta(lbl.Texto);
            Canvas.SetLeft(tb, pt2d.X + 6);
            Canvas.SetTop(tb, pt2d.Y - 8);
            canvas.Children.Add(tb);
        }
        return canvas;
    }

    // Sin efectos (sombra): se rasterizan por software en cada movimiento de cámara.
    private static TextBlock CrearEtiqueta(string texto) => new()
    {
        Text       = texto,
        Foreground = Brushes.White,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize   = 11,
        FontWeight = FontWeights.SemiBold
    };

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Visor3DViewModel.Labels)) return;

        if (!_camaraInicializada && DataContext is Visor3DViewModel vm && vm.Labels.Count > 0)
        {
            VistaIsometrica();
            _camaraInicializada = true;
        }

        ReconstruirLabels();
    }

    /// <summary>Crea los textos solo cuando cambian las etiquetas.</summary>
    private void ReconstruirLabels()
    {
        labelCanvas.Children.Clear();
        if (DataContext is not Visor3DViewModel vm) return;
        foreach (var lbl in vm.Labels)
            labelCanvas.Children.Add(CrearEtiqueta(lbl.Texto));
        ActualizarLabels();
    }

    /// <summary>Al mover la cámara solo se reposicionan los textos existentes.</summary>
    private void ActualizarLabels()
    {
        if (DataContext is not Visor3DViewModel vm || labelCanvas.Children.Count != vm.Labels.Count) return;

        for (int i = 0; i < vm.Labels.Count; i++)
        {
            var lbl = vm.Labels[i];
            var tb = labelCanvas.Children[i];
            var pt = Viewport3DHelper.Point3DtoPoint2D(viewport.Viewport, new Point3D(lbl.X, lbl.Y, lbl.Z));
            bool visible = double.IsFinite(pt.X) && double.IsFinite(pt.Y);
            tb.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible) continue;
            Canvas.SetLeft(tb, pt.X + 6);
            Canvas.SetTop(tb, pt.Y - 8);
        }
    }
}
