using System.Windows;

namespace Soldadura.App;

internal static class ThemeManager
{
    public static void Aplicar(bool oscuro)
    {
        string nombre = oscuro ? "TemaOscuro" : "TemaClaro";
        var uri = new Uri($"/Concentrica;component/Temas/{nombre}.xaml", UriKind.Relative);

        var dicts = Application.Current.Resources.MergedDictionaries;
        var viejo = dicts.FirstOrDefault(d => d.Source?.ToString().Contains("Temas/Tema") == true);
        if (viejo != null) dicts.Remove(viejo);
        dicts.Add(new ResourceDictionary { Source = uri });
    }
}
