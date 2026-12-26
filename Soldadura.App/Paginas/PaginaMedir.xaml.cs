using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Soldadura.App.Controls;
using Soldadura.App.ViewModels;
using Soldadura.Core.Modelo;

namespace Soldadura.App.Paginas;

public partial class PaginaMedir : UserControl
{
    public static int Cuatro => 4;
    public static int Ocho => 8;

    public static IReadOnlyList<KeyValuePair<CalidadMedicion, string>> Calidades { get; } =
    [
        new(CalidadMedicion.Metrologica, "Metrológica"),
        new(CalidadMedicion.Indicativa, "Indicativa")
    ];

    private VisorImagen? _visor;
    private MainViewModel? _vm;

    public PaginaMedir()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= AlCambiar;
            _vm = DataContext as MainViewModel;
            if (_vm is not null) _vm.PropertyChanged += AlCambiar;
            ActualizarCabecera();
        };
        SizeChanged += (_, e) => columnaDiagramas.Width = new GridLength(e.NewSize.Width < 1050 ? 260 : 320);
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Tipo)) ActualizarCabecera();
    }

    private void ActualizarCabecera() =>
        tabla.Columns[1].Header = _vm?.Tipo == TipoSoldadura.Lineal ? "Posición (mm)" : "Ángulo (°)";

    private void OnModo(object sender, RoutedEventArgs e)
    {
        if (vistaImagen is null) return; // durante la carga del XAML
        bool imagen = modoImagen.IsChecked == true;
        if (imagen)
        {
            tabla.CommitEdit(DataGridEditingUnit.Row, true);
            if (_visor is null && _vm is not null)
                anfitrionVisor.Child = _visor = new VisorImagen { DataContext = _vm.Visor };
        }
        vistaTabla.Visibility = imagen ? Visibility.Collapsed : Visibility.Visible;
        vistaImagen.Visibility = imagen ? Visibility.Visible : Visibility.Collapsed;
        // En imagen la acción principal es crear el corte, no pasar a resultados.
        verResultados.Style = (Style)FindResource(imagen ? "BotonBase" : "BotonPrimario");
        if (imagen) Dispatcher.BeginInvoke(EnfocarVisor, DispatcherPriority.Input);
    }

    /// <summary>Los atajos del visor (1–8, flechas, Ctrl+Z) necesitan el foco.</summary>
    internal void EnfocarVisor()
    {
        if (modoImagen.IsChecked == true) _visor?.Focus();
    }

    private void OnIrImagen(object sender, RoutedEventArgs e) => modoImagen.IsChecked = true;

    private void OnMenu(object sender, RoutedEventArgs e) => MenuBoton.Abrir(sender);

    private void OnCeldaActual(object? sender, EventArgs e)
    {
        if (_vm is null || !tabla.IsKeyboardFocusWithin) return;
        _vm.CampoResaltado = tabla.CurrentCell.Column?.SortMemberPath switch
        {
            nameof(MuestraViewModel.DistanciaBordeCercano) => "BordeCercano",
            nameof(MuestraViewModel.DistanciaBordeLejano) => "BordeLejano",
            nameof(MuestraViewModel.Profundidad) => "Profundidad",
            nameof(MuestraViewModel.ExcesoCordon) => "Exceso",
            nameof(MuestraViewModel.AnchoCordon) => "AnchoObjetivo",
            _ => ""
        };
    }

    /// <summary>Un solo clic entra a editar la celda.</summary>
    private void OnClicTabla(object sender, MouseButtonEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d is not null and not DataGridCell)
            d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        if (d is not DataGridCell { IsEditing: false, IsReadOnly: false, Column: DataGridTextColumn } celda) return;

        celda.Focus();
        tabla.SelectedItem = celda.DataContext;
        tabla.CurrentCell = new DataGridCellInfo(celda);
        tabla.BeginEdit(e);
    }

    /// <summary>Enter en la última fila agrega un corte y sigue en la misma columna.</summary>
    private void OnTeclaTabla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || _vm is null) return;
        var columna = tabla.CurrentCell.Column;
        if (columna is null || tabla.CurrentCell.Item is not MuestraViewModel fila
            || tabla.Items.IndexOf(fila) != tabla.Items.Count - 1) return;

        e.Handled = true;
        if (!tabla.CommitEdit(DataGridEditingUnit.Row, true)) return;
        _vm.AgregarMuestraCommand.Execute(null);
        var nueva = tabla.Items[tabla.Items.Count - 1];
        Dispatcher.BeginInvoke(() =>
        {
            tabla.ScrollIntoView(nueva, columna);
            tabla.CurrentCell = new DataGridCellInfo(nueva, columna);
            tabla.Focus();
            tabla.BeginEdit();
        }, DispatcherPriority.Background);
    }
}
