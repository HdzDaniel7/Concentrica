using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;

namespace Soldadura.App.ViewModels;

/// <summary>Respuesta a una pregunta de tres opciones.</summary>
public enum RespuestaDialogo { Si, No, Cancelar }

/// <summary>Todo lo que interrumpe al usuario o toca el sistema; las pruebas lo sustituyen.</summary>
public interface IDialogos
{
    RespuestaDialogo PreguntarSiNoCancelar(string mensaje, string titulo);
    /// <param name="noPorDefecto">true si un Enter accidental no debe aceptar.</param>
    bool Confirmar(string mensaje, string titulo, bool noPorDefecto = false);
    string? ElegirCarpeta(string titulo, string? carpetaInicial = null);
    /// <summary>Uno o varios archivos existentes; vacío si se cancela.</summary>
    IReadOnlyList<string> ElegirArchivos(string titulo, string filtro, string? carpetaInicial);
    string? ElegirDestino(string titulo, string filtro, string nombreSugerido);
    string LeerPortapapeles();
    void CopiarAlPortapapeles(string texto);
    /// <summary>Abre un archivo o carpeta con el programa asociado en Windows.</summary>
    void Abrir(string ruta);
}

internal sealed class DialogosWindows : IDialogos
{
    public RespuestaDialogo PreguntarSiNoCancelar(string mensaje, string titulo) =>
        MessageBox.Show(mensaje, titulo, MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => RespuestaDialogo.Si,
            MessageBoxResult.No => RespuestaDialogo.No,
            _ => RespuestaDialogo.Cancelar
        };

    public bool Confirmar(string mensaje, string titulo, bool noPorDefecto) =>
        MessageBox.Show(mensaje, titulo, MessageBoxButton.YesNo, MessageBoxImage.Question,
            noPorDefecto ? MessageBoxResult.No : MessageBoxResult.Yes) == MessageBoxResult.Yes;

    public string? ElegirCarpeta(string titulo, string? carpetaInicial)
    {
        var dlg = new OpenFolderDialog { Title = titulo, InitialDirectory = Existente(carpetaInicial) };
        return dlg.ShowDialog() == true ? dlg.FolderName : null;
    }

    public IReadOnlyList<string> ElegirArchivos(string titulo, string filtro, string? carpetaInicial)
    {
        var dlg = new OpenFileDialog
        {
            Title = titulo, Filter = filtro, Multiselect = true, InitialDirectory = Existente(carpetaInicial)
        };
        return dlg.ShowDialog() == true ? dlg.FileNames : [];
    }

    private static string Existente(string? carpeta) => System.IO.Directory.Exists(carpeta) ? carpeta : "";

    public string? ElegirDestino(string titulo, string filtro, string nombreSugerido)
    {
        var dlg = new SaveFileDialog { Title = titulo, Filter = filtro, FileName = nombreSugerido };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string LeerPortapapeles() => Clipboard.ContainsText() ? Clipboard.GetText() : "";

    public void CopiarAlPortapapeles(string texto) => Clipboard.SetText(texto);

    public void Abrir(string ruta) => Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
}
