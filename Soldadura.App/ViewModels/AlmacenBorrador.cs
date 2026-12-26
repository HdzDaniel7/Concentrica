using System.IO;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.ViewModels;

/// <summary>
/// Borrador de recuperación (borrador.json). Un borrador de una sesión anterior que el usuario aún
/// no ha contestado nunca se sobrescribe: antes se aparta con otro nombre.
/// </summary>
internal sealed class AlmacenBorrador
{
    private const string PrefijoApartado = "borrador-anterior-";

    private readonly object _candado = new();
    private long _generacion;

    public AlmacenBorrador(string ruta)
    {
        Ruta = ruta;
        Pendiente = File.Exists(ruta) ? ruta : BuscarApartado();
    }

    public string Ruta { get; }

    /// <summary>Borrador anterior sin contestar; null si no hay.</summary>
    public string? Pendiente { get; private set; }

    /// <summary>Cambia cada vez que se elimina el borrador: anula escrituras en vuelo.</summary>
    public long Generacion => Interlocked.Read(ref _generacion);

    public void Escribir(string json, long generacion)
    {
        lock (_candado)
        {
            if (generacion != Generacion) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Ruta)!);
            if (Pendiente == Ruta) Apartar();
            ArchivoSeguro.EscribirTexto(Ruta, json);
        }
    }

    /// <summary>Borra el borrador de esta sesión (no el que está pendiente de respuesta).</summary>
    public void EliminarPropio()
    {
        lock (_candado)
        {
            Interlocked.Increment(ref _generacion);
            if (Pendiente != Ruta && File.Exists(Ruta)) File.Delete(Ruta);
        }
    }

    public void EliminarPendiente()
    {
        lock (_candado)
        {
            if (Pendiente is not null && File.Exists(Pendiente)) File.Delete(Pendiente);
            Pendiente = BuscarApartado();
        }
    }

    private void Apartar()
    {
        string destino = Path.Combine(Path.GetDirectoryName(Ruta)!,
            $"{PrefijoApartado}{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        File.Move(Ruta, destino);
        Pendiente = destino;
    }

    private string? BuscarApartado()
    {
        string? carpeta = Path.GetDirectoryName(Ruta);
        if (carpeta is null || !Directory.Exists(carpeta)) return null;
        return Directory.EnumerateFiles(carpeta, PrefijoApartado + "*.json").OrderDescending().FirstOrDefault();
    }
}
