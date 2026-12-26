using System.Windows.Controls;
using System.Windows.Input;
using Soldadura.App.ViewModels;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.Paginas;

public partial class PaginaEstudios : UserControl
{
    public PaginaEstudios() => InitializeComponent();

    private void Abrir()
    {
        if (DataContext is MainViewModel vm) vm.AbrirEstudioCommand.Execute(null);
    }

    private void OnDobleClic(object sender, MouseButtonEventArgs e)
    {
        // Solo sobre una fila: un doble clic en la barra de desplazamiento no abre nada.
        if (ItemsControl.ContainerFromElement(lista, (System.Windows.DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: ResumenEstudio })
            Abrir();
    }

    private void OnTecla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        Abrir();
        e.Handled = true;
    }
}
