using System.IO;
using System.Windows;
using System.Windows.Threading;
using Soldadura.App.ViewModels;

namespace Soldadura.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private bool _mostrandoError;

    protected override void OnStartup(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        DispatcherUnhandledException += AlFallar;
        base.OnStartup(e);
    }

    private void AlFallar(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        string registro = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Concentrica", "errores.log");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(registro)!);
            File.AppendAllText(registro, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{e.Exception}\n\n");
        }
        catch (Exception) { }

        bool borrador = false;
        try
        {
            if (MainWindow?.DataContext is MainViewModel vm)
            {
                vm.GuardarBorradorYa();
                borrador = vm.HayCambios;
            }
        }
        catch (Exception) { }

        e.Handled = true;
        if (_mostrandoError) return;
        _mostrandoError = true;

        bool arrancando = MainWindow is not { IsLoaded: true };
        MessageBox.Show(
            (arrancando ? "Concéntrica no pudo arrancar." : "Ocurrió un error inesperado; puedes seguir trabajando.")
            + $"\n\n{e.Exception.Message}"
            + (borrador ? "\n\nSe guardó un borrador de recuperación." : "")
            + $"\n\nDetalle en: {registro}",
            "Concéntrica", MessageBoxButton.OK, MessageBoxImage.Warning);
        _mostrandoError = false;

        // Sin ventana principal el proceso quedaría vivo e invisible.
        if (arrancando) Shutdown(1);
    }
}
