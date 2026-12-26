namespace Soldadura.Core.Persistencia;

/// <summary>Escritura atómica: un corte de luz o un error no deja el archivo a medias.</summary>
public static class ArchivoSeguro
{
    /// <summary>
    /// Escribe <paramref name="contenido"/> en un temporal de la misma carpeta y lo mueve sobre
    /// <paramref name="ruta"/>.
    /// </summary>
    public static void EscribirTexto(string ruta, string contenido, System.Text.Encoding? codificacion = null)
    {
        string temporal = $"{ruta}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (codificacion is null) File.WriteAllText(temporal, contenido);
            else File.WriteAllText(temporal, contenido, codificacion);
            File.Move(temporal, ruta, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporal)) File.Delete(temporal);
        }
    }
}
