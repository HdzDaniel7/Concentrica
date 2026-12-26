using System.Globalization;
using System.Windows.Data;

namespace Soldadura.App.Imagen;

/// <summary>true → " (opcional)".</summary>
public sealed class TextoOpcional : IValueConverter
{
    public static TextoOpcional Instancia { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "(opcional)" : "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
