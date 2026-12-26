using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Soldadura.App.Imagen;
using Soldadura.App.ViewModels;

namespace Soldadura.App.Tests;

/// <summary>Abrir imágenes con los mismos comandos que usan los botones del visor.</summary>
public sealed class CarpetaImagenesTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("concentrica-img-").FullName;
    private readonly DialogosFalsos _dialogos = new();
    private readonly VisorImagenViewModel _visor;

    public CarpetaImagenesTests()
    {
        _visor = new MainViewModel(
            ConfiguracionApp.Cargar(Path.Combine(_raiz, "config.json")), _dialogos,
            Path.Combine(_raiz, "borrador.json")).Visor;
    }

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    private string Carpeta(params string[] partes) =>
        Directory.CreateDirectory(Path.Combine([_raiz, "fotos", .. partes])).FullName;

    private static string Imagen(string carpeta, string nombre)
    {
        BitmapEncoder codificador = Path.GetExtension(nombre).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" or ".jpe" or ".jfif" => new JpegBitmapEncoder(),
            ".tif" or ".tiff" => new TiffBitmapEncoder(),
            ".bmp" or ".dib" => new BmpBitmapEncoder(),
            ".gif" => new GifBitmapEncoder(),
            ".jxr" or ".wdp" or ".hdp" => new WmpBitmapEncoder(),
            _ => new PngBitmapEncoder()
        };
        codificador.Frames.Add(BitmapFrame.Create(
            BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgr24, null, new byte[8 * 3 * 6], 8 * 3)));
        string ruta = Path.Combine(carpeta, nombre);
        using var f = File.Create(ruta);
        codificador.Save(f);
        return ruta;
    }

    private async Task Elegir(string carpeta)
    {
        _dialogos.Carpeta = carpeta;
        await _visor.ElegirCarpetaCommand.ExecuteAsync(null);
    }

    [Theory]
    [InlineData("a.png")] [InlineData("a.PNG")] [InlineData("a.jpg")] [InlineData("a.JPEG")] [InlineData("a.jpe")]
    [InlineData("a.jfif")] [InlineData("a.tif")] [InlineData("a.tiff")] [InlineData("a.bmp")] [InlineData("a.dib")]
    [InlineData("a.gif")] [InlineData("a.jxr")] [InlineData("a.wdp")]
    public async Task CadaFormatoSeListaYSeAbre(string nombre)
    {
        string ruta = Imagen(Carpeta(), nombre);
        await Elegir(Carpeta());

        Assert.Equal(ruta, _visor.RutaSeleccionada);
        var r = CargadorImagen.Cargar(ruta);
        Assert.Null(r.Error);
        Assert.Equal((8, 6), (r.AnchoOriginal, r.AltoOriginal));
    }

    [Fact]
    public async Task SinImagenesPropias_TomaLasDeSubcarpetasSinOverlays()
    {
        string buena = Imagen(Carpeta("Puesta1", "imagenes"), "c.jpg");
        Imagen(Carpeta("Puesta1", "overlays"), "c_overlay.png");
        await Elegir(Carpeta());

        Assert.Equal(new[] { buena }, _visor.Miniaturas);
        Assert.Contains("subcarpetas", _visor.Estado);
    }

    [Fact]
    public async Task ConImagenesPropias_NoMezclaSubcarpetas_YOrdenaPorNumero()
    {
        Imagen(Carpeta("otra"), "x.png");
        string diez = Imagen(Carpeta(), "corte10.png"), dos = Imagen(Carpeta(), "corte2.png");
        await Elegir(Carpeta());
        Assert.Equal(new[] { dos, diez }, _visor.Miniaturas);
    }

    [Fact]
    public async Task CarpetaVacia_LoDiceEnElLienzo()
    {
        await Elegir(Carpeta());
        Assert.Null(_visor.RutaSeleccionada);
        Assert.Contains("«fotos» no contiene imágenes", _visor.AvisoVacio);
    }

    [Fact]
    public async Task FormatoNoCompatible_DiceCualHay()
    {
        File.WriteAllText(Path.Combine(Carpeta(), "a.nd2"), "x");
        await Elegir(Carpeta());
        Assert.Contains("1 .nd2", _visor.AvisoVacio);
    }

    [Fact]
    public async Task CarpetaInexistente_AvisaSinLanzar()
    {
        await Elegir(Path.Combine(_raiz, "no-existe"));
        Assert.Contains("No se pudo leer", _visor.AvisoVacio);
    }

    [Fact]
    public async Task UnaImagen_AbreSuCarpetaYLaSelecciona_VariasSoloEsas()
    {
        string a = Imagen(Carpeta(), "a.png"), b = Imagen(Carpeta(), "b.png"), c = Imagen(Carpeta(), "c.png");

        _dialogos.Archivos = [b];
        await _visor.ElegirImagenesCommand.ExecuteAsync(null);
        Assert.Equal(new[] { a, b, c }, _visor.Miniaturas);
        Assert.Equal(b, _visor.RutaSeleccionada);

        _dialogos.Archivos = [c, a];
        await _visor.ElegirImagenesCommand.ExecuteAsync(null);
        Assert.Equal(new[] { a, c }, _visor.Miniaturas);
    }

    [Theory]
    [InlineData(true, true)] [InlineData(false, true)] [InlineData(true, false)]
    public async Task CarpetaVaciaConGemelaEnOneDrive_OfreceLaQueTieneImagenes(bool vaciaEnOneDrive, bool acepta)
    {
        string local = Carpeta("Desktop", "B CORTADA D"), nube = Carpeta("OneDrive", "Desktop", "B CORTADA D");
        string foto = Imagen(vaciaEnOneDrive ? local : nube, "corte.jpg");
        _visor.RaicesUsuario = (Carpeta(), Carpeta("OneDrive"));
        _dialogos.RespuestaConfirmar = acepta;
        await Elegir(vaciaEnOneDrive ? nube : local);

        Assert.Contains(Path.GetDirectoryName(foto)!, _dialogos.UltimaConfirmacion);
        Assert.Equal(acepta ? foto : null, _visor.RutaSeleccionada);
        if (!acepta) Assert.Contains(nube, _visor.AvisoVacio); // la ruta completa distingue una de otra
    }

    [Fact]
    public async Task Cancelar_NoCambiaNada()
    {
        string a = Imagen(Carpeta(), "a.png");
        await Elegir(Carpeta());
        _dialogos.Carpeta = null;
        await _visor.ElegirCarpetaCommand.ExecuteAsync(null);
        await _visor.ElegirImagenesCommand.ExecuteAsync(null);
        Assert.Equal(a, _visor.RutaSeleccionada);
    }

    [Fact]
    public async Task RecuerdaLaUltimaCarpetaConImagenes()
    {
        Imagen(Carpeta(), "a.png");
        await Elegir(Carpeta());
        Assert.Equal(Carpeta(), ConfiguracionApp.Cargar(Path.Combine(_raiz, "config.json")).UltimaCarpetaImagenes);
    }
}
