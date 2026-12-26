using System.Text.Json;
using System.Text.Json.Serialization;
using Soldadura.Core.Modelo;

namespace Soldadura.Core.Persistencia;

/// <summary>
/// Catálogo de plantillas de perfil persistidas en &lt;Raíz&gt;/perfiles-soldadura/&lt;slug&gt;.json.
/// Una plantilla es independiente de los estudios: es una PLANTILLA de configuración reutilizable.
/// </summary>
public sealed class PerfilRepositorio
{
    public const string NombreCarpeta = "perfiles-soldadura";

    private static readonly JsonSerializerOptions _opciones = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Ruta base (sin sufijo) del archivo JSON de una plantilla dentro de la raíz dada.</summary>
    public static string RutaArchivo(string raiz, string nombre) =>
        Path.Combine(raiz, NombreCarpeta, EstudioRepositorio.Sanear(nombre) + ".json");

    /// <summary>
    /// Guarda (o sobreescribe) la plantilla con ese <see cref="PlantillaPerfil.Nombre"/>. Si dos
    /// nombres distintos producen el mismo archivo, se usa un sufijo (_2, _3…).
    /// </summary>
    public void Guardar(string raiz, PlantillaPerfil perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        Directory.CreateDirectory(Path.Combine(raiz, NombreCarpeta));

        string? ruta = Buscar(raiz, perfil.Nombre);
        if (ruta is null)
        {
            string baseRuta = RutaArchivo(raiz, perfil.Nombre);
            ruta = baseRuta;
            for (int i = 2; File.Exists(ruta); i++)
                ruta = $"{baseRuta[..^".json".Length]}_{i}.json";
        }

        ArchivoSeguro.EscribirTexto(ruta, JsonSerializer.Serialize(perfil, _opciones));
    }

    /// <summary>Carga la plantilla con ese nombre.</summary>
    public PlantillaPerfil Cargar(string raiz, string nombre)
    {
        string ruta = Buscar(raiz, nombre)
            ?? throw new FileNotFoundException($"No existe la plantilla «{nombre}».", RutaArchivo(raiz, nombre));
        return Leer(ruta) ?? throw new InvalidDataException($"El archivo de perfil estaba vacío: {ruta}");
    }

    private static PlantillaPerfil? Leer(string ruta) =>
        JsonSerializer.Deserialize<PlantillaPerfil>(File.ReadAllText(ruta), _opciones);

    /// <summary>Archivo cuyo campo Nombre coincide exactamente; null si no hay.</summary>
    private static string? Buscar(string raiz, string nombre)
    {
        string directorio = Path.Combine(raiz, NombreCarpeta);
        if (!Directory.Exists(directorio)) return null;

        string directa = RutaArchivo(raiz, nombre);
        return Directory.EnumerateFiles(directorio, "*.json")
            .OrderByDescending(r => string.Equals(r, directa, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(r =>
            {
                try { return Leer(r)?.Nombre == nombre; }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    return false;
                }
            });
    }

    /// <summary>
    /// Lista los nombres de las plantillas disponibles (campo Nombre del JSON), ordenados
    /// alfabéticamente. Los archivos con JSON inválido se omiten en silencio.
    /// </summary>
    public IReadOnlyList<string> Listar(string raiz)
    {
        string directorio = Path.Combine(raiz, NombreCarpeta);
        if (!Directory.Exists(directorio))
            return [];

        var nombres = new List<string>();
        foreach (string archivo in Directory.EnumerateFiles(directorio, "*.json"))
        {
            try
            {
                var perfil = JsonSerializer.Deserialize<PlantillaPerfil>(
                    File.ReadAllText(archivo), _opciones);
                if (perfil?.Nombre is { Length: > 0 } n)
                    nombres.Add(n);
            }
            catch { }
        }
        nombres.Sort(StringComparer.CurrentCultureIgnoreCase);
        return nombres;
    }

    /// <summary>Cambia el nombre de una plantilla. Rechaza nombres que ya use otra (sin distinguir mayúsculas).</summary>
    public void Renombrar(string raiz, string nombre, string nuevoNombre)
    {
        nuevoNombre = nuevoNombre?.Trim() ?? "";
        if (nuevoNombre.Length == 0) throw new ArgumentException("Escribe el nombre nuevo.");
        string origen = Buscar(raiz, nombre)
            ?? throw new FileNotFoundException($"No existe la plantilla «{nombre}».", RutaArchivo(raiz, nombre));
        if (Listar(raiz).Any(n => n != nombre && string.Equals(n, nuevoNombre, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Ya hay una plantilla llamada «{nuevoNombre}».");

        var perfil = Leer(origen) ?? throw new InvalidDataException($"El archivo de perfil estaba vacío: {origen}");
        perfil.Nombre = nuevoNombre;

        string baseRuta = RutaArchivo(raiz, nuevoNombre);
        string destino = baseRuta;
        for (int i = 2; File.Exists(destino) && !string.Equals(destino, origen, StringComparison.OrdinalIgnoreCase); i++)
            destino = $"{baseRuta[..^".json".Length]}_{i}.json";

        ArchivoSeguro.EscribirTexto(destino, JsonSerializer.Serialize(perfil, _opciones));
        if (string.Equals(destino, origen, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            File.Delete(origen);
        }
        catch
        {
            File.Delete(destino);
            throw;
        }
    }

    /// <summary>Elimina la plantilla con ese nombre. No lanza si no existe.</summary>
    public void Eliminar(string raiz, string nombre)
    {
        if (Buscar(raiz, nombre) is { } ruta)
            File.Delete(ruta);
    }
}
