using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.App.Imagen;
using Soldadura.Core.Imagen;
using Soldadura.Core.Modelo;
using PerfilMicroscopioModel = Soldadura.Core.Imagen.PerfilMicroscopio;

namespace Soldadura.App.ViewModels;

/// <summary>Marca de medición que se puede fijar con un clic, en orden.</summary>
public enum Herramienta
{
    DatumA,
    DatumB,
    BordeCercano,
    BordeLejano,
    SuperficieA,
    SuperficieB,
    Fondo,
    Corona
}

/// <summary>Color de los marcadores de medición sobre la imagen (elegible por el usuario).</summary>
public enum ColorMarca { Blanco, Verde, Amarillo, Rojo, Azul, Negro }

/// <summary>Mapea cada <see cref="ColorMarca"/> a un color visible para dibujar las marcas.</summary>
public static class ColoresMarca
{
    public static Color Media(ColorMarca c) => c switch
    {
        ColorMarca.Blanco   => Colors.White,
        ColorMarca.Verde    => Color.FromRgb(0x2E, 0xCC, 0x40),
        ColorMarca.Amarillo => Colors.Yellow,
        ColorMarca.Rojo     => Color.FromRgb(0xFF, 0x41, 0x36),
        ColorMarca.Azul     => Color.FromRgb(0x1E, 0x90, 0xFF),
        ColorMarca.Negro    => Colors.Black,
        _                   => Colors.Yellow
    };
}

public enum EstadoPaso { Pendiente, Actual, Hecho }

/// <summary>Un paso de la lista guiada de marcas.</summary>
public sealed partial class PasoMarca : ObservableObject
{
    public required Herramienta Herramienta { get; init; }
    public required string Nombre { get; init; }
    public required string NombreCorto { get; init; }
    public required string Instruccion { get; init; }
    public bool Opcional { get; init; }
    public int Numero => (int)Herramienta + 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Simbolo))]
    private EstadoPaso _estado;

    public string Simbolo => Estado switch { EstadoPaso.Hecho => "✓", EstadoPaso.Actual => "▶", _ => Numero.ToString() };
}

/// <summary>
/// Visor de imágenes del microscopio + MedicionEnPantalla (fase 3, opcional).
/// Elige carpeta, muestra miniaturas, guía las marcas datum/bordes/superficie/fondo/corona y
/// crea o actualiza una muestra del estudio con las medidas (y las coordenadas en píxeles).
/// Las marcas se conservan por imagen durante la sesión, con deshacer/rehacer.
/// </summary>
public partial class VisorImagenViewModel : ObservableObject
{
    private const int TotalMarcas = 8;
    private const int LimiteDeshacer = 100;
    private const string AvisoInicial = "Abre las imágenes del microscopio: elígelas, elige su carpeta o arrástralas aquí.";

    private sealed record Instantanea(Punto2D?[] Puntos, Herramienta? Paso);

    private sealed class SesionImagen
    {
        public Punto2D?[] Puntos = new Punto2D?[TotalMarcas];
        public Herramienta? Paso = Herramienta.DatumA;
        public readonly List<Instantanea> Deshacer = new();
        public readonly List<Instantanea> Rehacer = new();
    }

    private readonly MainViewModel _main;
    private readonly Dictionary<string, SesionImagen> _sesiones = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _turnoCarga = new(1, 1);
    private SesionImagen _sesion = new();
    private int _cargaActual;
    private int _busquedaActual;

    public VisorImagenViewModel(MainViewModel main)
    {
        _main = main;
        _guiaVisible = main.GuiaMarcasVisible;
        Pasos = new[]
        {
            Paso(Herramienta.DatumA, "Datum · punto A", "Datum A", "Clic en la cara exterior recta de la pieza, cerca de un extremo."),
            Paso(Herramienta.DatumB, "Datum · punto B", "Datum B", "Otro clic en la misma cara, lo más lejos posible del punto A."),
            Paso(Herramienta.BordeCercano, "Borde cercano", "Cercano", "Borde del cordón más próximo a la cara exterior, en su parte angosta (no en la boca ancha)."),
            Paso(Herramienta.BordeLejano, "Borde lejano", "Lejano", "El borde de enfrente, a la misma altura que el borde cercano."),
            Paso(Herramienta.SuperficieA, "Superficie · punto A", "Sup. A", "Superficie de la pieza sin fundir, a un lado del cordón."),
            Paso(Herramienta.SuperficieB, "Superficie · punto B", "Sup. B", "La misma superficie, al otro lado del cordón."),
            Paso(Herramienta.Fondo, "Fondo de fusión", "Fondo", "Punto más profundo del cordón."),
            Paso(Herramienta.Corona, "Cresta del cordón", "Corona", "Punto más alto del cordón, si sobresale de la superficie.", opcional: true)
        };
        Refrescar();

        static PasoMarca Paso(Herramienta h, string nombre, string corto, string instruccion, bool opcional = false) =>
            new() { Herramienta = h, Nombre = nombre, NombreCorto = corto, Instruccion = instruccion, Opcional = opcional };
    }

    // --- Imagen ---
    [ObservableProperty] private string _carpetaImagenes = "";
    [ObservableProperty] private string? _rutaSeleccionada;
    [ObservableProperty] private BitmapSource? _imagenActual;
    [ObservableProperty] private string? _errorImagen;
    [ObservableProperty] private bool _cargando;

    /// <summary>Texto del lienzo cuando no hay imagen: qué hacer o por qué la carpeta no sirvió.</summary>
    [ObservableProperty] private string _avisoVacio = AvisoInicial;

    // --- Microscopio / escala (valor inicial del ejemplo: 230 px = 1 mm, sin confirmar) ---
    [ObservableProperty] private string _perfilMicroscopio = "Nikon";
    [ObservableProperty] private string _objetivo = "";
    [ObservableProperty] private double _calibPixeles;
    [ObservableProperty] private double _calibMm = 1.0;
    [ObservableProperty] private bool _escalaConfirmada;
    private double _escalaMmPorPixel = 1.0 / 230.0;

    /// <summary>mm por píxel. Se rechazan cero, negativos, NaN e infinito.</summary>
    public double EscalaMmPorPixel
    {
        get => _escalaMmPorPixel;
        set
        {
            if (!EsEscalaValida(value))
            {
                Estado = "La escala (mm/px) debe ser un número mayor que cero.";
                OnPropertyChanged(); // devuelve el valor vigente al cuadro de texto
                return;
            }
            EscalaConfirmada = true;
            if (SetProperty(ref _escalaMmPorPixel, value)) Refrescar();
            ActualizarSugerenciaEscala();
        }
    }

    // --- Escala escrita por el microscopio en la imagen: se ofrece, nunca se aplica sola ---
    private EscalaDeImagen? _escalaDeImagen;

    /// <summary>Aviso con la escala de la imagen cuando falta confirmar o difiere de la vigente; null si no hay nada que decir.</summary>
    [ObservableProperty] private string? _sugerenciaEscala;

    private void ActualizarSugerenciaEscala()
    {
        if (_escalaDeImagen is not { } e)
        {
            SugerenciaEscala = null;
            return;
        }
        bool difiere = Math.Abs(e.MmPorPixel / EscalaMmPorPixel - 1) > 0.005;
        string optica = e.Optica.Length > 0 ? $" ({e.Optica})" : "";
        SugerenciaEscala = EscalaConfirmada && !difiere ? null
            : $"La imagen trae su escala: {e.MmPorPixel:0.000000} mm/px{optica}."
              + (difiere ? $" La vigente es distinta: {EscalaMmPorPixel:0.000000}." : "");
    }

    [RelayCommand]
    private void UsarEscalaDeImagen()
    {
        if (_escalaDeImagen is not { } e) return;
        EscalaMmPorPixel = e.MmPorPixel;
        Estado = $"Escala de la imagen aplicada: {e.MmPorPixel:0.000000} mm/px.";
    }

    // --- Calibración con dos clics ---
    [ObservableProperty] private bool _modoCalibracion;
    public Punto2D? CalibPunto1 { get; private set; }
    public Punto2D? CalibPunto2 { get; private set; }

    /// <summary>Ángulo/posición del corte para la muestra que se cree desde la imagen.</summary>
    [ObservableProperty] private double _angulo;

    [ObservableProperty] private string _estado = "Sin imágenes abiertas.";
    [ObservableProperty] private string _medidasPreview = "";
    [ObservableProperty] private string _pista = "";

    /// <summary>Color elegido por el usuario para los marcadores de medición sobre la imagen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PincelMarca))]
    private ColorMarca _colorMarca = ColorMarca.Amarillo;

    /// <summary>Brocha del color de marca seleccionado (para el overlay en pantalla).</summary>
    public Brush PincelMarca => new SolidColorBrush(ColoresMarca.Media(ColorMarca));

    /// <summary>Color de marca seleccionado (para el overlay PNG que se guarda).</summary>
    public Color ColorMarcaMedia => ColoresMarca.Media(ColorMarca);

    partial void OnColorMarcaChanged(ColorMarca value) => _main.PersistirColorMarca(value.ToString());

    // --- Guía de dónde va cada marca ---
    /// <summary>Guía pequeña sobre la imagen; se recuerda entre sesiones.</summary>
    [ObservableProperty] private bool _guiaVisible;
    /// <summary>Ejemplo grande con todas las marcas explicadas.</summary>
    [ObservableProperty] private bool _guiaAmpliada;
    /// <summary>La cara exterior queda a la derecha de la foto.</summary>
    [ObservableProperty] private bool _guiaEspejo;

    partial void OnGuiaVisibleChanged(bool value) => _main.PersistirGuia(value);

    [RelayCommand] private void AmpliarGuia() => GuiaAmpliada = true;
    [RelayCommand] private void CerrarGuia() => GuiaAmpliada = false;

    [ObservableProperty] private PerfilMicroscopioModel? _perfilSeleccionado;

    partial void OnPerfilSeleccionadoChanged(PerfilMicroscopioModel? value)
    {
        EliminarPerfilCommand.NotifyCanExecuteChanged();
        AplicarPerfil(value);
    }

    /// <summary>Confirmación Sí/No (sustituible en pruebas).</summary>
    public Func<string, bool> Confirmar { get; set; } = mensaje =>
        MessageBox.Show(mensaje, "Concéntrica", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    public ObservableCollection<string> Miniaturas { get; } = new();
    public ObservableCollection<PerfilMicroscopioModel> CatalogoPerfiles { get; } = new();
    public IReadOnlyList<PasoMarca> Pasos { get; }

    /// <summary>Paso que recibirá el próximo clic; null = en reposo (no se sobrescribe nada).</summary>
    public Herramienta? PasoActivo => _sesion.Paso;

    /// <summary>Marca elegida para Supr.</summary>
    public Herramienta? MarcaSeleccionada { get; private set; }

    public Punto2D? Marca(Herramienta h) => _sesion.Puntos[(int)h];

    /// <summary>Las marcas, la selección o la calibración cambiaron: hay que reposicionar el overlay.</summary>
    public event EventHandler? MarcasCambiadas;

    /// <summary>Olvida las marcas de todas las imágenes (estudio nuevo o abierto).</summary>
    public void ReiniciarMarcas()
    {
        _sesiones.Clear();
        _sesion = new SesionImagen();
        if (RutaSeleccionada is { } ruta) _sesiones[ruta] = _sesion;
        MarcaSeleccionada = null;
        CancelarCalibracionInterna();
        Refrescar();
    }

    // ── Carpeta e imagen ─────────────────────────────────────────────────────────

    [RelayCommand]
    private async Task ElegirCarpeta()
    {
        if (_main.Dialogos.ElegirCarpeta("Elige la carpeta de imágenes del microscopio", _main.UltimaCarpetaImagenes) is { } carpeta)
            await AbrirCarpetaAsync(carpeta);
    }

    /// <summary>Elegir archivos viéndolos: con uno se abre toda su carpeta; con varios, solo esos.</summary>
    [RelayCommand]
    private async Task ElegirImagenes()
    {
        var rutas = _main.Dialogos.ElegirArchivos(
            "Elige una o varias imágenes", BuscadorImagenes.FiltroDialogo, _main.UltimaCarpetaImagenes);
        await AbrirRutasAsync(rutas);
    }

    /// <summary>Abre lo elegido o soltado sobre el visor: una carpeta, una imagen (con sus vecinas) o varias.</summary>
    public async Task AbrirRutasAsync(IReadOnlyList<string> rutas)
    {
        if (rutas.Count == 0) return;
        if (Directory.Exists(rutas[0]))
        {
            await AbrirCarpetaAsync(rutas[0]);
            return;
        }
        var imagenes = BuscadorImagenes.Ordenar(rutas.Where(BuscadorImagenes.EsCompatible));
        string carpeta = Path.GetDirectoryName(rutas[0]) ?? "";
        if (imagenes.Count == 0)
        {
            _busquedaActual++; // descarta una búsqueda de carpeta aún en curso
            Mostrar(carpeta, imagenes, null,
                $"«{Path.GetFileName(rutas[0])}» no es una imagen compatible. Formatos: {BuscadorImagenes.FormatosLegibles}.");
        }
        else if (imagenes.Count == 1)
            await AbrirCarpetaAsync(carpeta, imagenes[0]);
        else
        {
            _busquedaActual++;
            Mostrar(carpeta, imagenes, null, $"{imagenes.Count} imágenes.");
        }
    }

    private async Task AbrirCarpetaAsync(string carpeta, string? seleccionar = null)
    {
        int turno = ++_busquedaActual;
        AvisoVacio = $"Buscando imágenes en «{NombreCarpeta(carpeta)}»…";
        ResultadoBusqueda r;
        (string Carpeta, ResultadoBusqueda Resultado)? gemela = null;
        try
        {
            r = await Task.Run(() => BuscadorImagenes.Buscar(carpeta));
            if (r.Imagenes.Count == 0) gemela = await Task.Run(() => BuscarEnGemela(carpeta));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (turno == _busquedaActual)
                AvisoVacio = Estado = $"No se pudo leer la carpeta «{NombreCarpeta(carpeta)}»: {ex.Message}";
            return;
        }
        if (turno != _busquedaActual) return; // el usuario ya eligió otra
        if (gemela is { } g && _main.Dialogos.Confirmar(
                $"Esta carpeta no tiene imágenes:\n{carpeta}\n\n" +
                $"Hay otra con el mismo nombre que sí tiene ({Cuenta(g.Resultado.Imagenes.Count)}):\n{g.Carpeta}\n\n¿Abrir esa?",
                "Carpeta duplicada en OneDrive"))
            (carpeta, r) = (g.Carpeta, g.Resultado);
        Mostrar(carpeta, r.Imagenes, seleccionar, Describir(carpeta, r));
    }

    /// <summary>Raíces donde puede estar duplicada una carpeta (sustituibles en pruebas).</summary>
    internal (string? Perfil, string? OneDrive) RaicesUsuario { get; set; } =
        (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("OneDrive"));

    private (string, ResultadoBusqueda)? BuscarEnGemela(string carpeta)
    {
        if (BuscadorImagenes.CarpetaGemela(carpeta, RaicesUsuario.Perfil, RaicesUsuario.OneDrive) is not { } otra) return null;
        try
        {
            var r = BuscadorImagenes.Buscar(otra);
            return r.Imagenes.Count > 0 ? (otra, r) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Un estudio se renombró: las imágenes abiertas que estaban dentro cambian de ruta y conservan sus marcas.</summary>
    internal void CarpetaMovida(string anterior, string nueva)
    {
        string prefijo = Path.TrimEndingDirectorySeparator(anterior) + Path.DirectorySeparatorChar;
        bool Dentro(string ruta) => ruta.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase);
        string Trasladar(string ruta) => Dentro(ruta) ? Path.Combine(nueva, ruta[prefijo.Length..]) : ruta;

        foreach (string ruta in _sesiones.Keys.Where(Dentro).ToList())
        {
            _sesiones.Remove(ruta, out var sesion);
            _sesiones[Trasladar(ruta)] = sesion!;
        }
        if (!Miniaturas.Any(Dentro)) return;
        string? seleccionada = RutaSeleccionada is { } s ? Trasladar(s) : null;
        Mostrar(Trasladar(CarpetaImagenes), Miniaturas.Select(Trasladar).ToList(), seleccionada, Estado);
    }

    private void Mostrar(string carpeta, IReadOnlyList<string> imagenes, string? seleccionar, string mensaje)
    {
        CarpetaImagenes = carpeta;
        if (imagenes.Count > 0) _main.RecordarCarpetaImagenes(carpeta);
        RutaSeleccionada = null;
        Miniaturas.Clear();
        foreach (string f in imagenes) Miniaturas.Add(f);
        RutaSeleccionada = seleccionar is null
            ? imagenes.FirstOrDefault()
            : imagenes.FirstOrDefault(f => string.Equals(f, seleccionar, StringComparison.OrdinalIgnoreCase)) ?? imagenes.FirstOrDefault();
        AvisoVacio = imagenes.Count == 0 ? mensaje : AvisoInicial;
        Estado = mensaje;
    }

    private static string Describir(string carpeta, ResultadoBusqueda r)
    {
        string nombre = NombreCarpeta(carpeta);
        if (r.Imagenes.Count > 0)
            return r.EnSubcarpetas
                ? $"{Cuenta(r.Imagenes.Count)} en las subcarpetas de «{nombre}»."
                : $"{Cuenta(r.Imagenes.Count)}.";
        string formatos = $"Formatos que se pueden abrir: {BuscadorImagenes.FormatosLegibles}.";
        if (r.OtrosArchivos.Count == 0)
            return $"La carpeta «{nombre}» no contiene imágenes, tampoco en sus subcarpetas. Ruta: {carpeta}. {formatos}";
        string otros = string.Join(", ", r.OtrosArchivos.Take(4).Select(o => $"{o.Cantidad} {o.Extension}"));
        return $"La carpeta «{nombre}» no contiene imágenes compatibles{(r.Recortada ? " entre los archivos revisados" : "")}. Ruta: {carpeta}. " +
               $"Hay: {otros}. {formatos} Si son del microscopio, expórtalas como TIFF o PNG.";
    }

    private static string Cuenta(int n) => n == 1 ? "1 imagen" : $"{n} imágenes";

    private static string NombreCarpeta(string carpeta) =>
        Path.GetFileName(Path.TrimEndingDirectorySeparator(carpeta)) is { Length: > 0 } n ? n : carpeta;

    [RelayCommand]
    private void ImagenAnterior() => MoverImagen(-1);

    [RelayCommand]
    private void ImagenSiguiente() => MoverImagen(1);

    private void MoverImagen(int delta)
    {
        if (Miniaturas.Count == 0) return;
        int i = RutaSeleccionada is null ? -1 : Miniaturas.IndexOf(RutaSeleccionada);
        RutaSeleccionada = Miniaturas[Math.Clamp(i + delta, 0, Miniaturas.Count - 1)];
    }

    partial void OnRutaSeleccionadaChanged(string? value)
    {
        // Cada imagen conserva sus marcas durante la sesión.
        if (value is null) _sesion = new SesionImagen();
        else if (_sesiones.TryGetValue(value, out var guardada)) _sesion = guardada;
        else _sesiones[value] = _sesion = new SesionImagen();

        MarcaSeleccionada = null;
        CancelarCalibracionInterna();
        Estado = value is null ? "" : $"Imagen: {Path.GetFileName(value)}";
        _ = CargarImagenAsync(value);
        Refrescar();
    }

    private async Task CargarImagenAsync(string? ruta)
    {
        int turno = ++_cargaActual;
        ImagenActual = null; // sin imagen vieja: ningún clic puede caer en la equivocada
        ErrorImagen = null;
        _escalaDeImagen = null;
        ActualizarSugerenciaEscala();
        Cargando = ruta is not null;
        if (ruta is null) return;

        ResultadoCarga r;
        EscalaDeImagen? escala;
        await _turnoCarga.WaitAsync();
        try
        {
            if (turno != _cargaActual) return;
            (r, escala) = await Task.Run(() => (CargadorImagen.Cargar(ruta), LectorMetadatos.LeerEscala(ruta)));
        }
        finally { _turnoCarga.Release(); }
        if (turno != _cargaActual) return; // el usuario ya pasó a otra imagen

        Cargando = false;
        ErrorImagen = r.Error;
        ImagenActual = r.Imagen;
        _escalaDeImagen = escala;
        ActualizarSugerenciaEscala();
        if (r.Error is not null) Estado = r.Error;
        Refrescar();
    }

    // ── Marcas ───────────────────────────────────────────────────────────────────

    /// <summary>Fija el punto del paso activo (o de la calibración) en el píxel dado.</summary>
    public void FijarPunto(double x, double y)
    {
        if (ImagenActual is { } img && (x < 0 || y < 0 || x > img.PixelWidth || y > img.PixelHeight))
            return;
        var p = new Punto2D(x, y);

        if (ModoCalibracion)
        {
            FijarPuntoCalibracion(p);
            return;
        }
        if (PasoActivo is not { } paso)
        {
            Estado = "No hay paso activo: elige un paso de la lista para volver a marcarlo.";
            return;
        }
        Poner(paso, p);
    }

    private void Poner(Herramienta paso, Punto2D p)
    {
        GuardarInstantanea();
        _sesion.Puntos[(int)paso] = p;
        MarcaSeleccionada = paso;
        _sesion.Paso = SiguienteSinMarcar(paso);
        Refrescar();
    }

    private Herramienta? SiguienteSinMarcar(Herramienta desde)
    {
        for (int k = 1; k < TotalMarcas; k++)
        {
            int i = ((int)desde + k) % TotalMarcas;
            if (_sesion.Puntos[i] is null) return (Herramienta)i;
        }
        return null;
    }

    [RelayCommand]
    private void ActivarPaso(Herramienta paso)
    {
        CancelarCalibracionInterna();
        _sesion.Paso = paso;
        MarcaSeleccionada = Marca(paso) is null ? null : paso;
        Refrescar();
    }

    /// <summary>Copia el punto del paso anterior (en algunos modelos dos marcas coinciden).</summary>
    [RelayCommand]
    private void UsarPuntoAnterior()
    {
        if (ModoCalibracion || PasoActivo is not { } paso) return;
        if (paso == Herramienta.DatumA || Marca(paso - 1) is not { } anterior)
        {
            Estado = "No hay un punto anterior que copiar.";
            return;
        }
        Poner(paso, anterior);
    }

    /// <summary>Marca más cercana al píxel dentro del radio; prefiere la seleccionada.</summary>
    public Herramienta? BuscarMarca(double x, double y, double radioPx)
    {
        Herramienta? mejor = null;
        double distancia = radioPx;
        for (int i = TotalMarcas - 1; i >= 0; i--)
        {
            if (_sesion.Puntos[i] is not { } p) continue;
            double d = GeometriaImagen.Distancia(p, new Punto2D(x, y));
            if (d > radioPx) continue;
            if (MarcaSeleccionada == (Herramienta)i) return MarcaSeleccionada;
            if (d < distancia || mejor is null) { mejor = (Herramienta)i; distancia = d; }
        }
        return mejor;
    }

    public void SeleccionarMarca(Herramienta h)
    {
        MarcaSeleccionada = h;
        Refrescar();
    }

    /// <summary>Registra el estado previo antes de arrastrar una marca.</summary>
    public void IniciarArrastre(Herramienta h)
    {
        GuardarInstantanea();
        SeleccionarMarca(h);
    }

    public void MoverMarca(Herramienta h, double x, double y)
    {
        if (ImagenActual is { } img)
        {
            x = Math.Clamp(x, 0, img.PixelWidth);
            y = Math.Clamp(y, 0, img.PixelHeight);
        }
        _sesion.Puntos[(int)h] = new Punto2D(x, y);
        Refrescar();
    }

    [RelayCommand]
    private void EliminarMarca()
    {
        var objetivo = MarcaSeleccionada ?? PasoActivo;
        if (objetivo is not { } h || Marca(h) is null) return;
        GuardarInstantanea();
        _sesion.Puntos[(int)h] = null;
        _sesion.Paso = h;
        MarcaSeleccionada = null;
        Refrescar();
    }

    [RelayCommand]
    private void LimpiarMarcas()
    {
        CancelarCalibracionInterna();
        if (_sesion.Puntos.Any(p => p is not null)) GuardarInstantanea();
        _sesion.Puntos = new Punto2D?[TotalMarcas];
        _sesion.Paso = Herramienta.DatumA;
        MarcaSeleccionada = null;
        Refrescar();
    }

    private Instantanea Actual() => new((Punto2D?[])_sesion.Puntos.Clone(), _sesion.Paso);

    private void GuardarInstantanea()
    {
        _sesion.Deshacer.Add(Actual());
        if (_sesion.Deshacer.Count > LimiteDeshacer) _sesion.Deshacer.RemoveAt(0);
        _sesion.Rehacer.Clear();
    }

    [RelayCommand(CanExecute = nameof(PuedeDeshacer))]
    private void Deshacer() => Restaurar(_sesion.Deshacer, _sesion.Rehacer);

    [RelayCommand(CanExecute = nameof(PuedeRehacer))]
    private void Rehacer() => Restaurar(_sesion.Rehacer, _sesion.Deshacer);

    private bool PuedeDeshacer() => _sesion.Deshacer.Count > 0;
    private bool PuedeRehacer() => _sesion.Rehacer.Count > 0;

    private void Restaurar(List<Instantanea> origen, List<Instantanea> destino)
    {
        if (origen.Count == 0) return;
        destino.Add(Actual());
        var i = origen[^1];
        origen.RemoveAt(origen.Count - 1);
        _sesion.Puntos = (Punto2D?[])i.Puntos.Clone();
        _sesion.Paso = i.Paso;
        MarcaSeleccionada = null;
        Refrescar();
    }

    private MarcasMedicion Marcas() => new()
    {
        DatumA = Marca(Herramienta.DatumA),
        DatumB = Marca(Herramienta.DatumB),
        BordeCercano = Marca(Herramienta.BordeCercano),
        BordeLejano = Marca(Herramienta.BordeLejano),
        SuperficieA = Marca(Herramienta.SuperficieA),
        SuperficieB = Marca(Herramienta.SuperficieB),
        Fondo = Marca(Herramienta.Fondo),
        Corona = Marca(Herramienta.Corona),
        EscalaMmPorPixel = EscalaMmPorPixel
    };

    private void Refrescar()
    {
        if (Pasos is null) return;
        foreach (var paso in Pasos)
            paso.Estado = paso.Herramienta == PasoActivo ? EstadoPaso.Actual
                : Marca(paso.Herramienta) is null ? EstadoPaso.Pendiente : EstadoPaso.Hecho;

        var med = Marcas().AMedicion();
        if (med is null)
            MedidasPreview = "Marca datum A/B y ambos bordes para ver medidas.";
        else
        {
            string prof = med.ProfundidadMm is double p ? $"{p:0.000} mm" : "— (Sup. + Fondo)";
            string exc = med.ExcesoCordonMm is double e ? $"{e:0.000} mm" : "— (Sup. + Corona)";
            MedidasPreview =
                $"Borde cercano: {med.DistanciaBordeCercanoMm:0.000} mm\n" +
                $"Borde lejano:  {med.DistanciaBordeLejanoMm:0.000} mm\n" +
                $"Profundidad:   {prof}\n" +
                $"Exceso cordón: {exc}";
        }

        Pista = ModoCalibracion
            ? CalibPunto1 is null ? "Calibración: clic en el primer extremo de la longitud conocida."
                : CalibPunto2 is null ? "Calibración: clic en el segundo extremo."
                : "Calibración: escribe los mm reales y pulsa Aplicar (Esc cancela)."
            : PasoActivo is { } h
                ? $"{(int)h + 1}/8 · {Pasos[(int)h].Nombre}{(Pasos[(int)h].Opcional ? " (opcional)" : "")}: {Pasos[(int)h].Instruccion}"
                : "Marcas completas. Crea la muestra (Enter) o elige un paso para corregirlo.";

        OnPropertyChanged(nameof(PasoActivo));
        CrearMuestraCommand.NotifyCanExecuteChanged();
        ActualizarMuestraCommand.NotifyCanExecuteChanged();
        DeshacerCommand.NotifyCanExecuteChanged();
        RehacerCommand.NotifyCanExecuteChanged();
        MarcasCambiadas?.Invoke(this, EventArgs.Empty);
    }

    // ── Muestras ─────────────────────────────────────────────────────────────────

    private bool PuedeVolcar() => Marcas().TieneBase;

    private static bool MismaImagen(string? a, string? b) =>
        string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Siempre CREA una muestra nueva (un corte = una imagen) y la deja seleccionada.</summary>
    [RelayCommand(CanExecute = nameof(PuedeVolcar))]
    private void CrearMuestra()
    {
        if (Marcas().AMedicion() is not { } med)
        {
            Estado = "Marca datum A/B y ambos bordes antes de crear.";
            return;
        }
        if (RutaSeleccionada is not null
            && _main.Muestras.FirstOrDefault(m => m.RutaImagen is not null && MismaImagen(m.RutaImagen, RutaSeleccionada)) is { } previa
            && !Confirmar($"La muestra #{previa.NumeroMuestra} ya usa esta imagen. ¿Crear otra muestra con ella?"))
            return;

        var vm = new MuestraViewModel
        {
            NumeroMuestra = _main.Muestras.Count + 1,
            AnguloOPosicion = Angulo
        };
        Volcar(vm, med);
        _main.Muestras.Add(vm);
        _main.MuestraSeleccionada = vm;
        Estado = $"Muestra #{vm.NumeroMuestra} creada (ángulo {Angulo:0.#}).{Faltantes(med, nueva: true)}";
        SugerirAngulo();
    }

    /// <summary>Vuelca la medición sobre la muestra ya seleccionada en la tabla (corrección).</summary>
    [RelayCommand(CanExecute = nameof(PuedeVolcar))]
    private void ActualizarMuestra()
    {
        if (_main.MuestraSeleccionada is not { } vm)
        {
            Estado = "No hay muestra seleccionada en la tabla. Usa 'Crear muestra'.";
            return;
        }
        if (Marcas().AMedicion() is not { } med)
        {
            Estado = "Marca datum A/B y ambos bordes antes de actualizar.";
            return;
        }
        if (vm.RutaImagen is not null && RutaSeleccionada is not null && !MismaImagen(vm.RutaImagen, RutaSeleccionada)
            && !Confirmar($"La muestra #{vm.NumeroMuestra} está ligada a «{Path.GetFileName(vm.RutaImagen)}». " +
                          $"¿Sustituirla por «{Path.GetFileName(RutaSeleccionada)}»?"))
            return;

        Volcar(vm, med);
        Estado = $"Muestra #{vm.NumeroMuestra} actualizada.{Faltantes(med, nueva: false)}";
    }

    private static string Faltantes(MedicionEnPantalla med, bool nueva)
    {
        var faltan = new List<string>();
        if (med.ProfundidadMm is null) faltan.Add("profundidad (falta Fondo o superficie)");
        if (med.ExcesoCordonMm is null) faltan.Add("exceso de cordón (falta Corona o superficie)");
        if (faltan.Count == 0) return "";
        return $" Sin medir: {string.Join(" y ", faltan)}; {(nueva ? "quedó en 0" : "se conservó el valor anterior")}.";
    }

    private void Volcar(MuestraViewModel vm, MedicionEnPantalla med)
    {
        var m = new Muestra();
        med.AplicarA(m);

        vm.ModoCaptura = ModoCaptura.MedicionEnPantalla;
        vm.EscalaMmPorPixel = EscalaMmPorPixel;
        vm.DistanciaBordeCercano = m.DistanciaBordeCercano;
        vm.DistanciaBordeLejano = m.DistanciaBordeLejano;
        if (med.ProfundidadMm is double) vm.Profundidad = m.Profundidad;
        if (med.ExcesoCordonMm is double) vm.ExcesoCordon = m.ExcesoCordon;
        vm.MarcasMedicion = m.MarcasMedicion;
        vm.RutaOverlay = null; // el overlay anterior ya no corresponde
        if (RutaSeleccionada is not null)
            vm.RutaImagen = RutaSeleccionada; // ruta absoluta; EstudioRepositorio la relativizará al guardar
    }

    /// <summary>Avanza el ángulo con el paso entre las dos últimas muestras (90° por defecto en circular).</summary>
    private void SugerirAngulo()
    {
        var m = _main.Muestras;
        bool circular = _main.Tipo == TipoSoldadura.Circular;
        double paso = m.Count >= 2 ? m[^1].AnguloOPosicion - m[^2].AnguloOPosicion : 0;
        if (circular && paso == 0) paso = 90;
        double siguiente = m[^1].AnguloOPosicion + paso;
        Angulo = circular ? ((siguiente % 360) + 360) % 360 : siguiente;
    }

    // ── Calibración ──────────────────────────────────────────────────────────────

    [RelayCommand]
    private void IniciarCalibracion()
    {
        CancelarCalibracionInterna();
        ModoCalibracion = true;
        Refrescar();
    }

    [RelayCommand]
    private void CancelarCalibracion()
    {
        CancelarCalibracionInterna();
        Refrescar();
    }

    private void CancelarCalibracionInterna()
    {
        ModoCalibracion = false;
        CalibPunto1 = CalibPunto2 = null;
        CalibPixeles = 0;
    }

    private void FijarPuntoCalibracion(Punto2D p)
    {
        if (CalibPunto1 is null || CalibPunto2 is not null)
        {
            CalibPunto1 = p;
            CalibPunto2 = null;
            CalibPixeles = 0;
        }
        else
        {
            CalibPunto2 = p;
            CalibPixeles = GeometriaImagen.Distancia(CalibPunto1.Value, p);
        }
        Refrescar();
    }

    [RelayCommand]
    private void Calibrar()
    {
        if (!(CalibPixeles > 0))
        {
            Estado = "Marca con dos clics los extremos de una longitud conocida.";
            return;
        }
        if (!EsEscalaValida(CalibMm / CalibPixeles))
        {
            Estado = "Los mm conocidos deben ser un número mayor que cero.";
            return;
        }
        EscalaMmPorPixel = PerfilMicroscopioModel.CalibrarEscala(CalibPixeles, CalibMm);
        Estado = $"Escala calibrada: {EscalaMmPorPixel:0.######} mm/px.";
        CancelarCalibracion();
    }

    private static bool EsEscalaValida(double v) => double.IsFinite(v) && v > 0;

    // ── Catálogo de perfiles de microscopio ──────────────────────────────────────

    [RelayCommand]
    private void GuardarPerfil()
    {
        var perfil = new PerfilMicroscopioModel
        {
            Nombre = PerfilMicroscopio,
            Objetivo = Objetivo,
            EscalaMmPorPixel = EscalaMmPorPixel
        };
        ModificarCatalogo(lista =>
        {
            lista.RemoveAll(p => p.Nombre == perfil.Nombre && p.Objetivo == perfil.Objetivo);
            lista.Add(perfil);
        }, $"Perfil '{perfil.Nombre} {perfil.Objetivo}' guardado en el catálogo.");
    }

    [RelayCommand(CanExecute = nameof(HayPerfilSeleccionado))]
    private void EliminarPerfil()
    {
        if (PerfilSeleccionado is not { } sel) return;
        if (!Confirmar($"¿Eliminar el perfil '{sel.Nombre} {sel.Objetivo}' del catálogo?")) return;
        ModificarCatalogo(lista => lista.RemoveAll(p => p.Nombre == sel.Nombre && p.Objetivo == sel.Objetivo),
            $"Perfil '{sel.Nombre} {sel.Objetivo}' eliminado.");
    }

    private bool HayPerfilSeleccionado() => PerfilSeleccionado is not null;

    private void ModificarCatalogo(Action<List<PerfilMicroscopioModel>> cambio, string mensaje)
    {
        string? raiz = _main?.RaizHistorial;
        if (string.IsNullOrWhiteSpace(raiz))
        {
            Estado = "Elige la carpeta raíz del historial antes de usar el catálogo.";
            return;
        }
        try
        {
            var lista = CatalogoMicroscopio.Leer(raiz, out var aviso);
            cambio(lista);
            CatalogoMicroscopio.Escribir(raiz, lista);
            RefrescarCatalogoEnUI(lista);
            Estado = aviso is null ? mensaje : $"{aviso} {mensaje}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Estado = $"No se pudo actualizar el catálogo: {ex.Message}";
        }
    }

    [RelayCommand]
    private void RefrescarCatalogo()
    {
        string? raiz = _main?.RaizHistorial;
        if (string.IsNullOrWhiteSpace(raiz)) return;
        try
        {
            RefrescarCatalogoEnUI(CatalogoMicroscopio.Leer(raiz, out var aviso));
            if (aviso is not null) Estado = aviso;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Estado = $"No se pudo leer el catálogo: {ex.Message}";
        }
    }

    [RelayCommand]
    private void AplicarPerfil(PerfilMicroscopioModel? perfil)
    {
        if (perfil is null) return;
        if (!EsEscalaValida(perfil.EscalaMmPorPixel))
        {
            Estado = $"El perfil '{perfil.Nombre} {perfil.Objetivo}' tiene una escala no válida.";
            return;
        }
        PerfilMicroscopio = perfil.Nombre;
        Objetivo = perfil.Objetivo;
        EscalaMmPorPixel = perfil.EscalaMmPorPixel;
        Estado = $"Perfil '{perfil.Nombre} {perfil.Objetivo}': {EscalaMmPorPixel:0.######} mm/px.";
    }

    private void RefrescarCatalogoEnUI(List<PerfilMicroscopioModel> lista)
    {
        CatalogoPerfiles.Clear();
        foreach (var p in lista) CatalogoPerfiles.Add(p);
    }
}
