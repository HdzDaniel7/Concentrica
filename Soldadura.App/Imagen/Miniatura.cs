using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Soldadura.App.Imagen;

/// <summary>
/// Miniatura que se decodifica en segundo plano. Con la lista virtualizada y en modo reciclaje solo
/// existen las visibles; la caché es pequeña y acotada.
/// </summary>
public sealed class Miniatura : ContentControl
{
    private const int Alto = 96;
    private const int CapacidadCache = 120;

    private static readonly SemaphoreSlim _turnos = new(2, 2); // los TIFF grandes pesan al decodificar
    private static readonly Dictionary<string, LinkedListNode<(string Clave, BitmapSource Imagen)>> _indice = new();
    private static readonly LinkedList<(string Clave, BitmapSource Imagen)> _recientes = new();

    public static readonly DependencyProperty RutaProperty = DependencyProperty.Register(
        nameof(Ruta), typeof(string), typeof(Miniatura),
        new PropertyMetadata(null, (d, e) => _ = ((Miniatura)d).CargarAsync()));

    public string? Ruta
    {
        get => (string?)GetValue(RutaProperty);
        set => SetValue(RutaProperty, value);
    }

    public Miniatura()
    {
        Height = 72;
        Focusable = false;
    }

    private async Task CargarAsync()
    {
        string? ruta = Ruta;
        Content = null;
        if (string.IsNullOrEmpty(ruta)) return;

        string clave;
        try { clave = $"{ruta}|{File.GetLastWriteTimeUtc(ruta).Ticks}"; }
        catch (Exception) { clave = ruta; }

        if (_indice.TryGetValue(clave, out var nodo))
        {
            _recientes.Remove(nodo);
            _recientes.AddFirst(nodo);
            Mostrar(nodo.Value.Imagen);
            return;
        }

        await _turnos.WaitAsync();
        ResultadoCarga r;
        try
        {
            if (Ruta != ruta) return; // el contenedor ya se recicló: no decodificar
            r = await Task.Run(() => CargadorImagen.Cargar(ruta, altoMiniatura: Alto));
        }
        finally { _turnos.Release(); }

        if (r.Imagen is not null) Guardar(clave, r.Imagen);
        if (Ruta != ruta) return;
        if (r.Imagen is not null) Mostrar(r.Imagen);
        else
        {
            var aviso = new TextBlock
            {
                Text = "✕ No legible", HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, ToolTip = r.Error
            };
            aviso.SetResourceReference(TextBlock.ForegroundProperty, "PincelError");
            Content = aviso;
        }
    }

    private void Mostrar(BitmapSource imagen) => Content = new Image { Source = imagen, Stretch = Stretch.Uniform };

    private static void Guardar(string clave, BitmapSource imagen)
    {
        if (_indice.ContainsKey(clave)) return;
        _indice[clave] = _recientes.AddFirst((clave, imagen));
        while (_indice.Count > CapacidadCache)
        {
            _indice.Remove(_recientes.Last!.Value.Clave);
            _recientes.RemoveLast();
        }
    }
}
