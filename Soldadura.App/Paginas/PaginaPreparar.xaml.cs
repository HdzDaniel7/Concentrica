using System.Windows;
using System.Windows.Controls;
using Soldadura.App.ViewModels;

namespace Soldadura.App.Paginas;

public partial class PaginaPreparar : UserControl
{
    public PaginaPreparar() => InitializeComponent();

    private void OnSalirPieza(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.SugerirPuestaCommand.Execute(null);
    }
}
