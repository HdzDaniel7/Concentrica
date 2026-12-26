using System.Globalization;
using System.IO;

namespace Soldadura.App.Imagen;

/// <summary>Imágenes halladas en una carpeta y, si no hay ninguna, qué contiene en su lugar.</summary>
/// <param name="EnSubcarpetas">true si la carpeta no tenía imágenes propias y se tomaron de sus subcarpetas.</param>
/// <param name="OtrosArchivos">Extensiones no compatibles encontradas, de más a menos frecuente.</param>
internal sealed record ResultadoBusqueda(
    IReadOnlyList<string> Imagenes, bool EnSubcarpetas, bool Recortada, IReadOnlyList<(string Extension, int Cantidad)> OtrosArchivos);

/// <summary>Lista las imágenes que el visor puede abrir.</summary>
internal static class BuscadorImagenes
{
    /// <summary>Límites para no recorrer un disco entero si se elige una carpeta muy general.</summary>
    private const int ProfundidadMaxima = 4;
    private const int MaximoArchivos = 20_000;

    /// <summary>WebP, HEIC/HEIF y AVIF dependen de extensiones de Windows; el resto se abre siempre.</summary>
    private static readonly HashSet<string> RequierenExtension =
        new(StringComparer.OrdinalIgnoreCase) { ".webp", ".heic", ".heif", ".avif" };

    private static readonly HashSet<string> Extensiones = new(RequierenExtension, StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".tif", ".tiff", ".bmp", ".dib", ".gif", ".jxr", ".wdp", ".hdp"
    };

    public const string FormatosLegibles = "PNG, JPG/JPEG, TIFF, BMP, GIF, WebP, HEIC, AVIF y JPEG XR";

    public static string FiltroDialogo { get; } =
        $"Imágenes|{string.Join(';', Extensiones.Order().Select(e => "*" + e))}|Todos los archivos|*.*";

    /// <summary>Orden natural: «corte2» antes que «corte10».</summary>
    private static readonly StringComparer Orden =
        StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    public static bool EsCompatible(string ruta) => Extensiones.Contains(Path.GetExtension(ruta));

    public static bool RequiereExtensionDeWindows(string ruta) => RequierenExtension.Contains(Path.GetExtension(ruta));

    public static IReadOnlyList<string> Ordenar(IEnumerable<string> rutas) => rutas.Order(Orden).ToList();

    /// <summary>
    /// Imágenes de la carpeta; solo si no tiene ninguna, las de sus subcarpetas.
    /// Lanza si la propia carpeta no se puede leer; las subcarpetas inaccesibles se saltan.
    /// </summary>
    public static ResultadoBusqueda Buscar(string carpeta)
    {
        var propios = Directory.EnumerateFiles(carpeta).ToList();
        var imagenes = propios.Where(EsCompatible).ToList();
        if (imagenes.Count > 0) return new(Ordenar(imagenes), false, false, []);

        var opciones = new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = ProfundidadMaxima, IgnoreInaccessible = true
        };
        var todos = Directory.EnumerateFiles(carpeta, "*", opciones).Take(MaximoArchivos + 1).ToList();
        bool recortada = todos.Count > MaximoArchivos;
        // Los overlays son copias ya marcadas que genera la propia aplicación: no se miden.
        imagenes = todos.Where(f => EsCompatible(f) && !EsOverlay(f)).ToList();

        var otros = todos.Where(f => !EsCompatible(f))
            .GroupBy(f => Path.GetExtension(f).ToLowerInvariant())
            .Where(g => g.Key.Length > 1)
            .Select(g => (g.Key, g.Count()))
            .OrderByDescending(g => g.Item2).ThenBy(g => g.Key)
            .ToList();
        return new(Ordenar(imagenes), imagenes.Count > 0, recortada, otros);
    }

    /// <summary>
    /// La misma carpeta en el otro lado de OneDrive: con la copia de seguridad activada pueden coexistir
    /// «Usuario\Desktop» y «Usuario\OneDrive\Desktop», y una de las dos puede estar vacía.
    /// null si no hay equivalente.
    /// </summary>
    public static string? CarpetaGemela(string carpeta, string? perfilUsuario, string? oneDrive)
    {
        if (string.IsNullOrWhiteSpace(perfilUsuario) || string.IsNullOrWhiteSpace(oneDrive)) return null;
        // OneDrive suele estar dentro del perfil: se comprueba primero.
        string? gemela = Relativa(oneDrive, carpeta) is { } enNube ? Path.Combine(perfilUsuario, enNube)
            : Relativa(perfilUsuario, carpeta) is { } local ? Path.Combine(oneDrive, local)
            : null;
        return Directory.Exists(gemela) ? gemela : null;
    }

    private static string? Relativa(string raiz, string carpeta)
    {
        string r = Path.GetRelativePath(raiz, carpeta);
        return r is "." or ".." || Path.IsPathRooted(r) || r.StartsWith(".." + Path.DirectorySeparatorChar) ? null : r;
    }

    private static bool EsOverlay(string ruta) =>
        string.Equals(Path.GetFileName(Path.GetDirectoryName(ruta)), "overlays", StringComparison.OrdinalIgnoreCase);
}
