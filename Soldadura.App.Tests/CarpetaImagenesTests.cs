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
    public async Task AlRenombrarElEstudio_LasImagenesAbiertasSiguenYConservanMarcas()
    {
        string vieja = Carpeta("A", "Puesta1");
        Imagen(vieja, "a.png");
        Imagen(vieja, "b.png");
        await Elegir(vieja);
        _visor.RutaSeleccionada = Path.Combine(vieja, "b.png");
        _visor.FijarPunto(2, 3);

        string nueva = Path.Combine(Carpeta("B"), "Puesta2");
        Directory.Move(vieja, nueva);
        _visor.CarpetaMovida(vieja, nueva);

        Assert.All(_visor.Miniaturas, r => Assert.True(File.Exists(r)));
        Assert.Equal(Path.Combine(nueva, "b.png"), _visor.RutaSeleccionada);
        Assert.NotNull(_visor.Marca(Herramienta.DatumA));
    }

    private string FotoNikon(string nombre, string descripcion, uint anchoExif = 8)
    {
        var m = new BitmapMetadata("jpg");
        m.SetQuery("/app1/ifd/{ushort=270}", descripcion);
        m.SetQuery("/app1/ifd/{ushort=37390}", 5847UL | (1UL << 32));
        m.SetQuery("/app1/ifd/{ushort=37392}", (ushort)2);
        m.SetQuery("/app1/ifd/exif/{ushort=40962}", anchoExif);
        m.SetQuery("/app1/ifd/exif/{ushort=42036}", "Plan 1x");
        var c = new JpegBitmapEncoder();
        c.Frames.Add(BitmapFrame.Create(
            BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgr24, null, new byte[8 * 3 * 6], 8 * 3), null, m, null));
        string ruta = Path.Combine(Carpeta(), nombre);
        using var f = File.Create(ruta);
        c.Save(f);
        return ruta;
    }

    [Fact]
    public void EscalaNikon_SeLeeDeLosMetadatos_YSeDescartaSiNoEsFiable()
    {
        const string nikon = "Camera Name: Nikon DS-Fi3\r\n Microscope: SMZ Microscope\r\n  Zoom: 1.00x\r\n";
        var e = LectorMetadatos.LeerEscala(FotoNikon("a.jpg", nikon));
        Assert.NotNull(e);
        Assert.Equal(25.4 / 5847, e.MmPorPixel, 9);
        Assert.Equal("Plan 1x, zoom 1.00x", e.Optica);

        Assert.Null(LectorMetadatos.LeerEscala(FotoNikon("b.jpg", nikon, anchoExif: 16))); // redimensionada
        Assert.Null(LectorMetadatos.LeerEscala(FotoNikon("c.jpg", "Nikon D90")));           // cámara de fotos
        Assert.Null(LectorMetadatos.LeerEscala(Imagen(Carpeta(), "d.png")));
    }

    [Fact]
    public async Task EscalaDeLaImagen_SeOfrecePeroNoSeAplicaSola()
    {
        FotoNikon("a.jpg", "Nikon DS-Fi3 Microscope: SMZ");
        double antes = _visor.EscalaMmPorPixel;
        await Elegir(Carpeta());
        for (int i = 0; i < 100 && _visor.SugerenciaEscala is null; i++) await Task.Delay(20);

        Assert.NotNull(_visor.SugerenciaEscala);
        Assert.Equal(antes, _visor.EscalaMmPorPixel);
        Assert.False(_visor.EscalaConfirmada);

        _visor.UsarEscalaDeImagenCommand.Execute(null);
        Assert.Equal(25.4 / 5847, _visor.EscalaMmPorPixel, 9);
        Assert.True(_visor.EscalaConfirmada);
        Assert.Null(_visor.SugerenciaEscala);

        _visor.EscalaMmPorPixel = 0.01; // una escala distinta vuelve a avisar
        Assert.Contains("distinta", _visor.SugerenciaEscala);
    }

    [Fact]
    public void Guia_SigueLaMarcaQueToca_YRecuerdaSiSeOculto()
    {
        Assert.True(_visor.GuiaVisible);
        var avisos = new List<Herramienta?>();
        _visor.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(_visor.PasoActivo)) avisos.Add(_visor.PasoActivo); };
        _visor.FijarPunto(1, 1);
        Assert.Equal(Herramienta.DatumB, avisos[^1]);

        _visor.GuiaVisible = false;
        Assert.False(ConfiguracionApp.Cargar(Path.Combine(_raiz, "config.json")).GuiaMarcas);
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
