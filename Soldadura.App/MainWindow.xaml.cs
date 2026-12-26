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
        SizeChanged += (_, e) => AjustarRiel(e.NewSize.Width);
        PreviewKeyDown += AlTeclear;
        AjustarRiel(Width);
        Mostrar(vm.PaginaActual);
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
                _ => new PaginaEstudios()
            };
            _paginas[pagina] = vista;
            anfitrion.Children.Add(vista);
        }
        foreach (var (clave, control) in _paginas)
            control.Visibility = clave == pagina ? Visibility.Visible : Visibility.Collapsed;

        if (pagina == Pagina.Tendencia) _vm.Tendencia.AnalizarTendenciaCommand.Execute(null);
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
