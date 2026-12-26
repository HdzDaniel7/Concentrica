using System.IO;
using System.Text.Json;
using Soldadura.Core.Imagen;

namespace Soldadura.App.Imagen;

/// <summary>Catálogo de perfiles de microscopio en &lt;Raíz&gt;/perfiles-microscopio.json.</summary>
internal static class CatalogoMicroscopio
{
    public static string Ruta(string raiz) => Path.Combine(raiz, "perfiles-microscopio.json");

    /// <summary>
    /// Lee el catálogo. Si está dañado lo aparta como .bak (nunca se pisa) y devuelve una lista vacía
    /// con aviso. Los errores de acceso se propagan para que no se sobrescriba lo que no se pudo leer.
    /// </summary>
    public static List<PerfilMicroscopio> Leer(string raiz, out string? aviso)
    {
        aviso = null;
        string ruta = Ruta(raiz);
        if (!File.Exists(ruta)) return new();
        try
        {
            var lista = JsonSerializer.Deserialize<List<PerfilMicroscopio?>>(File.ReadAllText(ruta)) ?? new();
            return lista.OfType<PerfilMicroscopio>().ToList();
        }
        catch (JsonException)
        {
            string copia = ruta + ".bak";
            if (File.Exists(copia)) copia = $"{ruta}.{DateTime.Now:yyyyMMdd-HHmmssfff}.bak";
            File.Move(ruta, copia);
            aviso = $"El catálogo estaba dañado; se conservó como {Path.GetFileName(copia)}.";
            return new();
        }
    }

    /// <summary>Escritura atómica: archivo temporal y luego reemplazo.</summary>
    public static void Escribir(string raiz, List<PerfilMicroscopio> lista)
    {
        string ruta = Ruta(raiz), temporal = ruta + ".tmp";
        Directory.CreateDirectory(raiz);
        File.WriteAllText(temporal, JsonSerializer.Serialize(lista, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporal, ruta, overwrite: true);
    }
}
