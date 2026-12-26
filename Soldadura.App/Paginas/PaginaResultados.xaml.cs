using System.Windows;
using System.Windows.Controls;
using Soldadura.App.Controls;
using Soldadura.App.ViewModels;

namespace Soldadura.App.Paginas;

public partial class PaginaResultados : UserControl
{
    public PaginaResultados() => InitializeComponent();

    private void OnCompletar(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.PaginaActual = vm.ErrorPreparar.Length > 0 ? Pagina.Preparar : Pagina.Medir;
    }

    /// <summary>La vista 3D se crea al abrir su pestaña por primera vez.</summary>
    private void OnPestana(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource == pestanas && pestanas.SelectedItem == pestana3D
            && pestana3D.Content is null && DataContext is MainViewModel vm)
            pestana3D.Content = new VistaWeld3D { DataContext = vm.Visor3D };
    }

    private void OnAmpliar(object sender, RoutedEventArgs e)
    {
        bool grande = ampliar.IsChecked == true;
        detalle.Visibility = ajustes.Visibility = grande ? Visibility.Collapsed : Visibility.Visible;
        columnaDetalle.Width = new GridLength(grande ? 0 : 9, GridUnitType.Star);
        columnaHueco.Width = new GridLength(grande ? 0 : 12);
        // El panel cambió de proporción: se vuelve a encuadrar cuando termine el layout.
        if (pestana3D.Content is VistaWeld3D vista)
            Dispatcher.BeginInvoke(vista.Reencuadrar, System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
