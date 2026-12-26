using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Soldadura.App.Controls;
using Soldadura.App.Paginas;
using Soldadura.App.ViewModels;

namespace Soldadura.App;

/// <summary>Marco de la aplicación: encabezado, navegación, estado y páginas creadas al visitarlas.</summary>
public partial class MainWindow : Window
{
    private const double AnchoRiel = 208, AnchoRielCompacto = 56, UmbralCompacto = 1200;

    private readonly MainViewModel _vm;
    private readonly Dictionary<Pagina, UserControl> _paginas = new();
    private IInputElement? _focoAntesDeAyuda;

    public MainWindow() : this(new MainViewModel()) { }

    internal MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        vm.CapturarSinVista = () => VistaWeld3D.CapturarSinVista(vm.Visor3D);
        vm.RestaurarVentana(this);
        vm.PropertyChanged += AlCambiar;
        Closing += (_, e) =>
        {
            Confirmar();
            // No cerrar a mitad de un guardado ni perder cambios sin preguntar.
            if (vm.Ocupado || !vm.ConfirmarDescartarCambios()) e.Cancel = true;
            else vm.RecordarVentana(this);
        };
        desplazarTodo.SizeChanged += (_, _) => AjustarEscala();
        PreviewKeyDown += AlTeclear;
        AjustarRiel(Width);
        AjustarEscala();
        Mostrar(vm.PaginaActual);
    }

    /// <summary>Tamaño lógico mínimo del contenido; por debajo aparecen barras de desplazamiento.</summary>
    private const double AnchoMinimo = 1000, AltoMinimo = 590;
    /// <summary>Grosor de las barras (estilo ScrollBar de Controles.xaml).</summary>
    private const double GrosorBarra = 10;

    private void AjustarEscala()
    {
        double s = _vm.EscalaTexto;
        escala.ScaleX = escala.ScaleY = s;
        double ancho = desplazarTodo.ActualWidth, alto = desplazarTodo.ActualHeight;
        if (ancho <= 0 || alto <= 0) return;

        // Las barras se deciden aquí: con «Auto» pueden quedarse puestas al encoger la ventana.
        bool horizontal = ancho / s < AnchoMinimo;
        bool vertical = (alto - (horizontal ? GrosorBarra : 0)) / s < AltoMinimo;
        horizontal = horizontal || (ancho - (vertical ? GrosorBarra : 0)) / s < AnchoMinimo;
        desplazarTodo.HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
        desplazarTodo.VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;

        raiz.Width = Math.Max(Math.Floor((ancho - (vertical ? GrosorBarra : 0)) / s), AnchoMinimo);
        raiz.Height = Math.Max(Math.Floor((alto - (horizontal ? GrosorBarra : 0)) / s), AltoMinimo);
        AjustarRiel(raiz.Width);
    }

    private void AjustarRiel(double ancho)
    {
        bool compacto = ancho < UmbralCompacto;
        Tag = compacto ? "compacto" : "";
        columnaRiel.Width = new GridLength(compacto ? AnchoRielCompacto : AnchoRiel);
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.PaginaActual)) Mostrar(_vm.PaginaActual);
        else if (e.PropertyName == nameof(MainViewModel.EscalaTexto)) AjustarEscala();
    }

    private void Mostrar(Pagina pagina)
    {
        Confirmar();
        _vm.CampoResaltado = "";
        if (!_paginas.TryGetValue(pagina, out var vista))
        {
            vista = pagina switch
            {
                Pagina.Preparar => new PaginaPreparar(),
                Pagina.Medir => new PaginaMedir(),
                Pagina.Resultados => new PaginaResultados(),
                Pagina.Tendencia => new PaginaTendencia(),
                Pagina.Herramientas => new PaginaHerramientas(),
                _ => new PaginaEstudios()
            };
            _paginas[pagina] = vista;
            anfitrion.Children.Add(vista);
        }
        foreach (var (clave, control) in _paginas)
            control.Visibility = clave == pagina ? Visibility.Visible : Visibility.Collapsed;

        if (pagina == Pagina.Tendencia) _vm.Tendencia.AnalizarTendenciaCommand.Execute(null);
        if (pagina == Pagina.Herramientas) _vm.ActualizarHerramientas();
        if (vista is PaginaMedir medir) Dispatcher.BeginInvoke(medir.EnfocarVisor, DispatcherPriority.Input);
    }

    /// <summary>
    /// Lleva a la vista-modelo lo que se esté escribiendo: un atajo de teclado no quita el foco,
    /// así que sin esto se guardaría el valor anterior.
    /// </summary>
    private static void Confirmar()
    {
        if (Keyboard.FocusedElement is not DependencyObject foco) return;
        if (foco is TextBox caja)
            BindingOperations.GetBindingExpression(caja, TextBox.TextProperty)?.UpdateSource();
        for (var d = foco; d is not null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is DataGrid tabla)
            {
                tabla.CommitEdit(DataGridEditingUnit.Cell, true);
                tabla.CommitEdit(DataGridEditingUnit.Row, true);
                break;
            }
    }

    private void AlTeclear(object sender, KeyEventArgs e)
    {
        bool ayuda = panelAyuda.Visibility == Visibility.Visible;
        if (e.Key == Key.F1)
        {
            if (ayuda) CerrarAyuda(); else AbrirAyuda();
            e.Handled = true;
        }
        else if (ayuda)
        {
            if (e.Key == Key.Escape) { CerrarAyuda(); e.Handled = true; }
            // Con la ayuda abierta los atajos no actúan sobre lo que hay detrás.
            else if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 || e.Key == Key.F5) e.Handled = true;
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 || e.Key == Key.F5)
        {
            if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.Z or Key.Y or Key.C or Key.V or Key.X or Key.A) return;
            Confirmar();
            if (e.Key == Key.Enter && _vm.SiguienteCommand.CanExecute(null))
            {
                _vm.SiguienteCommand.Execute(null);
                e.Handled = true;
            }
        }
    }

    private void OnMenu(object sender, RoutedEventArgs e)
    {
        Confirmar();
        MenuBoton.Abrir(sender);
    }

    private void OnAyuda(object sender, RoutedEventArgs e) => AbrirAyuda();
    private void OnCerrarAyuda(object sender, RoutedEventArgs e) => CerrarAyuda();

    internal void AbrirAyuda()
    {
        _focoAntesDeAyuda = Keyboard.FocusedElement;
        panelAyuda.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => cerrarAyuda.Focus(), DispatcherPriority.Input);
    }

    private void CerrarAyuda()
    {
        panelAyuda.Visibility = Visibility.Collapsed;
        _focoAntesDeAyuda?.Focus();
    }
}

/// <summary>Desplaza la ventana entera solo si no cabe; si cabe, no se queda con teclas ni rueda.</summary>
public sealed class DesplazadorVentana : ScrollViewer
{
    private bool HaceFalta => ScrollableWidth > 0.5 || ScrollableHeight > 0.5;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (HaceFalta) base.OnKeyDown(e);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (HaceFalta) base.OnMouseWheel(e);
    }
}
