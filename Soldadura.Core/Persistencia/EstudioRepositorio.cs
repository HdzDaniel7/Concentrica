using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Soldadura.Core.Modelo;

namespace Soldadura.Core.Persistencia;

/// <summary>
/// Historial en carpetas locales (esquema cerrado, sección 10):
///   &lt;Raíz&gt;/&lt;idPieza&gt;/Puesta&lt;n&gt;_&lt;AAAA-MM-DD&gt;/ { datos.json, imagenes/, overlays/ }
/// La app elige la Raíz; aquí solo se resuelven rutas saneadas y se lee/escribe.
/// </summary>
public sealed class EstudioRepositorio
{
    public const string ArchivoDatos = "datos.json";
    public const string CarpetaImagenes = "imagenes";
    public const string CarpetaOverlays = "overlays";

    /// <summary>Ruta de la carpeta de un estudio dentro de la raíz (no la crea).</summary>
    public string RutaEstudio(string raiz, Estudio estudio)
    {
        ArgumentNullException.ThrowIfNull(estudio);
        return Path.Combine(raiz, Sanear(estudio.IdPieza), Sanear(estudio.NombreCarpetaSugerido));
    }

    /// <summary>
    /// Guarda el estudio en su carpeta (la crea junto a imagenes/ y overlays/) y deja
    /// <see cref="Estudio.Carpeta"/> apuntando a ella. Devuelve la ruta de la carpeta.
    /// Las imágenes con ruta absoluta se copian a imagenes/ y la propiedad pasa a ruta relativa.
    /// Si <see cref="Estudio.Carpeta"/> era otra (cambió id/puesta/fecha), las imágenes y overlays
    /// relativos se copian desde la carpeta original.
    /// </summary>
    public string Guardar(string raiz, Estudio estudio)
    {
        string carpeta = RutaEstudio(raiz, estudio);
        string origen = estudio.Carpeta;
        Directory.CreateDirectory(carpeta);
        Directory.CreateDirectory(Path.Combine(carpeta, CarpetaImagenes));
        Directory.CreateDirectory(Path.Combine(carpeta, CarpetaOverlays));

        if (!string.IsNullOrWhiteSpace(origen) && !MismaRuta(origen, carpeta))
            TrasladarRelativas(origen, carpeta, estudio.Muestras);
        CopiarImagenes(carpeta, estudio.Muestras);

        estudio.Carpeta = carpeta;
        ArchivoSeguro.EscribirTexto(Path.Combine(carpeta, ArchivoDatos), EstudioJson.Guardar(estudio));
        return carpeta;
    }

    /// <summary>Sobreescribe solo datos.json (para actualizar RutaOverlay después de generar los PNGs).</summary>
    public void ActualizarDatos(string carpeta, Estudio estudio)
    {
        estudio.Carpeta = carpeta;
        ArchivoSeguro.EscribirTexto(Path.Combine(carpeta, ArchivoDatos), EstudioJson.Guardar(estudio));
    }

    /// <summary>
    /// true si la carpeta destino del estudio ya tiene datos.json y no es la carpeta que se está
    /// editando (<paramref name="carpetaActual"/>): guardar sobrescribiría otro estudio.
    /// </summary>
    public bool ExisteOtroEstudio(string raiz, Estudio estudio, string? carpetaActual)
    {
        string destino = RutaEstudio(raiz, estudio);
        if (!File.Exists(Path.Combine(destino, ArchivoDatos))) return false;
        return string.IsNullOrWhiteSpace(carpetaActual) || !MismaRuta(destino, carpetaActual);
    }

    /// <summary>Siguiente número de puesta libre para la pieza (máximo existente + 1, o 1).</summary>
    public int SiguientePuesta(string raiz, string idPieza)
    {
        string carpetaPieza = Path.Combine(raiz, Sanear(idPieza));
        if (!Directory.Exists(carpetaPieza)) return 1;

        int maximo = 0;
        foreach (string carpeta in Directory.EnumerateDirectories(carpetaPieza))
        {
            var coincidencia = PatronPuesta.Match(Path.GetFileName(carpeta));
            if (coincidencia.Success && int.TryParse(coincidencia.Groups[1].Value, out int n) && n > maximo)
                maximo = n;
        }
        return maximo + 1;
    }

    /// <summary>
    /// Cambia Id de pieza, puesta o fecha de un estudio guardado: mueve su carpeta y actualiza
    /// datos.json. Devuelve la nueva carpeta. Si algo falla, el original queda como estaba.
    /// </summary>
    public string Renombrar(string raiz, string carpeta, string nuevoId, int nuevaPuesta, DateTime nuevaFecha)
    {
        if (string.IsNullOrWhiteSpace(nuevoId))
            throw new ArgumentException("Escribe el Id de la pieza.");
        if (nuevaPuesta < 1)
            throw new ArgumentException("El número de puesta debe ser 1 o mayor.");

        string origen = Path.TrimEndingDirectorySeparator(Path.GetFullPath(carpeta));
        string? piezaOrigen = Path.GetDirectoryName(origen);
        // Solo se mueven carpetas <raíz>/<pieza>/<puesta>.
        if (piezaOrigen is null || Path.GetDirectoryName(piezaOrigen) is not { } abuelo || !MismaRuta(abuelo, raiz))
            throw new ArgumentException("El estudio no está dentro de la carpeta del historial.");

        var estudio = Cargar(origen);
        estudio.IdPieza = nuevoId.Trim();
        estudio.NumeroPuesta = nuevaPuesta;
        estudio.Fecha = nuevaFecha;
        string destino = Path.GetFullPath(RutaEstudio(raiz, estudio));
        string piezaDestino = Path.GetDirectoryName(destino)!;

        if (Directory.Exists(piezaDestino)
            && Directory.EnumerateDirectories(piezaDestino).Any(c => !MismaRuta(c, origen)
                && PatronPuesta.Match(Path.GetFileName(c)) is { Success: true } m
                && int.TryParse(m.Groups[1].Value, out int n) && n == nuevaPuesta))
            throw new InvalidOperationException($"La pieza «{estudio.IdPieza}» ya tiene la puesta {nuevaPuesta}.");

        // Misma carpeta (o solo cambian mayúsculas): basta con reescribir datos.json.
        if (MismaRuta(origen, destino))
        {
            ActualizarDatos(origen, estudio);
            return origen;
        }
        if (Directory.Exists(destino) || File.Exists(destino))
            throw new InvalidOperationException("Ya existe una carpeta con esa pieza, puesta y fecha.");

        bool piezaNueva = !Directory.Exists(piezaDestino);
        Directory.CreateDirectory(piezaDestino);
        try
        {
            Directory.Move(origen, destino);
            try
            {
                RelativizarDentroDe(origen, estudio.Muestras);
                ActualizarDatos(destino, estudio);
            }
            catch
            {
                Directory.Move(destino, origen);
                throw;
            }
        }
        catch
        {
            if (piezaNueva) BorrarSiVacia(piezaDestino);
            throw;
        }

        BorrarSiVacia(piezaOrigen);
        return destino;
    }

    /// <summary>Las rutas absolutas que apuntaban dentro de la carpeta movida pasan a relativas.</summary>
    private static void RelativizarDentroDe(string carpeta, IList<Muestra> muestras)
    {
        string prefijo = carpeta + Path.DirectorySeparatorChar;
        string? Relativa(string? ruta) =>
            ruta is not null && ruta.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase) ? ruta[prefijo.Length..] : ruta;

        foreach (var m in muestras)
        {
            m.RutaImagen = Relativa(m.RutaImagen);
            m.RutaOverlay = Relativa(m.RutaOverlay);
        }
    }

    private static void BorrarSiVacia(string carpeta)
    {
        try
        {
            if (Directory.Exists(carpeta) && !Directory.EnumerateFileSystemEntries(carpeta).Any())
                Directory.Delete(carpeta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // queda una carpeta vacía
    }

    private static readonly Regex PatronPuesta = new(@"^Puesta(\d+)_", RegexOptions.IgnoreCase);

    private static bool MismaRuta(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        StringComparison.OrdinalIgnoreCase);

    private static void TrasladarRelativas(string origen, string destino, IList<Muestra> muestras)
    {
        foreach (var m in muestras)
        {
            m.RutaImagen = Trasladar(origen, destino, m.RutaImagen);
            m.RutaOverlay = Trasladar(origen, destino, m.RutaOverlay);
        }
    }

    /// <summary>Copia un archivo relativo a la nueva carpeta y devuelve su (quizá nueva) ruta relativa.</summary>
    private static string? Trasladar(string origen, string destino, string? relativa)
    {
        if (string.IsNullOrWhiteSpace(relativa) || Path.IsPathRooted(relativa)) return relativa;

        string fuente = Path.Combine(origen, relativa);
        string subcarpeta = Path.GetDirectoryName(relativa) ?? "";
        // Las rutas que se salen de la carpeta del estudio no se tocan.
        if (subcarpeta.Split('/', '\\').Contains("..") || !File.Exists(fuente)) return relativa;

        string carpetaDestino = Path.Combine(destino, subcarpeta);
        Directory.CreateDirectory(carpetaDestino);
        return Path.Combine(subcarpeta, CopiarSinPisar(fuente, carpetaDestino));
    }

    private static void CopiarImagenes(string carpeta, IList<Muestra> muestras)
    {
        string carpetaImg = Path.Combine(carpeta, CarpetaImagenes);
        foreach (var m in muestras)
        {
            if (m.RutaImagen is not { } ruta || !Path.IsPathRooted(ruta) || !File.Exists(ruta))
                continue;
            m.RutaImagen = Path.Combine(CarpetaImagenes, CopiarSinPisar(ruta, carpetaImg));
        }
    }

    /// <summary>
    /// Copia <paramref name="fuente"/> a la carpeta sin sobrescribir otra distinta: reutiliza un
    /// archivo idéntico o usa nombre_2, nombre_3… Devuelve el nombre usado.
    /// </summary>
    private static string CopiarSinPisar(string fuente, string carpetaDestino)
    {
        string baseNombre = Path.GetFileNameWithoutExtension(fuente);
        string extension = Path.GetExtension(fuente);

        for (int i = 1; ; i++)
        {
            string nombre = i == 1 ? baseNombre + extension : $"{baseNombre}_{i}{extension}";
            string destino = Path.Combine(carpetaDestino, nombre);

            if (File.Exists(destino))
            {
                if (MismoContenido(fuente, destino)) return nombre;
                continue;
            }

            string temporal = $"{destino}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.Copy(fuente, temporal);
                File.Move(temporal, destino);
            }
            finally
            {
                if (File.Exists(temporal)) File.Delete(temporal);
            }
            return nombre;
        }
    }

    private static bool MismoContenido(string a, string b)
    {
        if (MismaRuta(a, b)) return true;
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        return Hash(a).AsSpan().SequenceEqual(Hash(b));

        static byte[] Hash(string ruta)
        {
            using var flujo = File.OpenRead(ruta);
            return SHA256.HashData(flujo);
        }
    }

    /// <summary>Carga el estudio cuyo datos.json está en la carpeta dada.</summary>
    public Estudio Cargar(string carpeta)
    {
        string ruta = Path.Combine(carpeta, ArchivoDatos);
        var estudio = EstudioJson.Cargar(File.ReadAllText(ruta));
        estudio.Carpeta = carpeta;
        return estudio;
    }

    private readonly ConcurrentDictionary<string, (DateTime Escritura, long Largo, ResumenEstudio Resumen)> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Carpetas que el último <see cref="Listar"/> no pudo leer.</summary>
    public IReadOnlyList<string> CarpetasIlegibles { get; private set; } = [];

    /// <summary>
    /// Recorre la raíz y devuelve un resumen de cada estudio encontrado, ordenado por fecha
    /// descendente. Las carpetas sin datos.json se omiten; las ilegibles quedan en
    /// <see cref="CarpetasIlegibles"/>. Solo lee los campos del resumen y cachea por
    /// ruta + fecha de escritura + tamaño.
    /// </summary>
    public IReadOnlyList<ResumenEstudio> Listar(string raiz)
    {
        var resumenes = new List<ResumenEstudio>();
        var ilegibles = new List<string>();

        foreach (string carpetaPieza in Subcarpetas(raiz, ilegibles))
        foreach (string carpetaEstudio in Subcarpetas(carpetaPieza, ilegibles))
        {
            try
            {
                var info = new FileInfo(Path.Combine(carpetaEstudio, ArchivoDatos));
                if (!info.Exists) continue;

                if (!_cache.TryGetValue(info.FullName, out var entrada)
                    || entrada.Escritura != info.LastWriteTimeUtc || entrada.Largo != info.Length)
                {
                    entrada = (info.LastWriteTimeUtc, info.Length, LeerResumen(info, carpetaEstudio));
                    _cache[info.FullName] = entrada;
                }
                resumenes.Add(entrada.Resumen);
            }
            catch (Exception)
            {
                // Un estudio dañado o bloqueado no debe tumbar el historial completo.
                ilegibles.Add(carpetaEstudio);
            }
        }

        CarpetasIlegibles = ilegibles;
        return resumenes.OrderByDescending(r => r.Fecha).ThenBy(r => r.IdPieza).ToList();
    }

    private static IReadOnlyList<string> Subcarpetas(string carpeta, List<string> ilegibles)
    {
        if (!Directory.Exists(carpeta)) return [];
        try
        {
            return Directory.GetDirectories(carpeta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ilegibles.Add(carpeta);
            return [];
        }
    }

    /// <summary>Lee de datos.json solo lo que muestra el historial (sin materializar el estudio).</summary>
    private static ResumenEstudio LeerResumen(FileInfo info, string carpetaEstudio)
    {
        using var flujo = info.OpenRead();
        using var documento = JsonDocument.Parse(flujo);
        var raiz = documento.RootElement;

        // Los nombres son los que escribe EstudioJson (camelCase).
        string idPieza = raiz.TryGetProperty("idPieza", out var id) ? id.GetString() ?? "" : "";
        int puesta = raiz.TryGetProperty("numeroPuesta", out var n) ? n.GetInt32() : 0;
        DateTime fecha = raiz.TryGetProperty("fecha", out var f) ? f.GetDateTime() : info.LastWriteTime;
        string? zona = raiz.TryGetProperty("zonaPieza", out var z) ? z.GetString() : null;
        int muestras = raiz.TryGetProperty("muestras", out var m) && m.ValueKind != JsonValueKind.Null
            ? m.GetArrayLength() : 0;

        return new ResumenEstudio(idPieza, puesta, fecha, zona, muestras, carpetaEstudio);
    }

    private static readonly string[] NombresReservados =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    ];

    /// <summary>
    /// Convierte un texto en un nombre de archivo/carpeta válido en Windows: sustituye caracteres
    /// inválidos por '_', quita puntos y espacios finales (incluye "." y "..") y antepone '_' a los
    /// nombres reservados (CON, NUL, COM1…).
    /// </summary>
    public static string Sanear(string nombre)
    {
        var invalidos = Path.GetInvalidFileNameChars();
        var chars = nombre.Select(c => invalidos.Contains(c) ? '_' : c).ToArray();
        string limpio = new string(chars).Trim().TrimEnd('.', ' ');
        if (limpio.Length == 0) return "_";

        string antesDelPunto = limpio.Split('.')[0].TrimEnd();
        return NombresReservados.Contains(antesDelPunto, StringComparer.OrdinalIgnoreCase)
            ? "_" + limpio
            : limpio;
    }
}
