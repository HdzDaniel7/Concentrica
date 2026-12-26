using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Soldadura.App.ViewModels;

namespace Soldadura.App.Paginas;

/// <summary>Visible si el valor es true, texto no vacío, número distinto de 0, lista con elementos u objeto.</summary>
public sealed class VisibleSi : IValueConverter
{
    public bool Invertir { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool hay = value switch
        {
            null => false,
            bool b => b,
            string s => s.Length > 0,
            int n => n != 0,
            ICollection c => c.Count > 0,
            _ => true
        };
        return hay != Invertir ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Para RadioButton ligado a un enum: marcado si el valor coincide con el parámetro.</summary>
public sealed class Igual : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Equals(value, parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is not null ? parameter : Binding.DoNothing;
}

public sealed class Negar : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is false;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is false;
}

/// <summary>Una medida en 0 todavía no se ha capturado: el diagrama la trata como ausente.</summary>
public sealed class CeroANulo : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double d && d != 0 ? d : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Al enfocar un campo marca qué cota debe resaltar el diagrama.</summary>
public static class Resaltar
{
    public static readonly DependencyProperty CampoProperty = DependencyProperty.RegisterAttached(
        "Campo", typeof(string), typeof(Resaltar), new PropertyMetadata(null, AlAsignar));

    public static void SetCampo(DependencyObject d, string value) => d.SetValue(CampoProperty, value);
    public static string? GetCampo(DependencyObject d) => (string?)d.GetValue(CampoProperty);

    private static void AlAsignar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;
        el.GotKeyboardFocus -= AlEnfocar;
        el.GotKeyboardFocus += AlEnfocar;
    }

    private static void AlEnfocar(object sender, KeyboardFocusChangedEventArgs e)
    {
        var el = (FrameworkElement)sender;
        if (Window.GetWindow(el)?.DataContext is MainViewModel vm) vm.CampoResaltado = GetCampo(el) ?? "";
    }
}

/// <summary>Botón que abre su menú contextual con clic o teclado.</summary>
public static class MenuBoton
{
    public static void Abrir(object sender)
    {
        if (sender is not Button { ContextMenu: { } menu } boton) return;
        menu.DataContext = boton.DataContext;
        menu.PlacementTarget = boton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
