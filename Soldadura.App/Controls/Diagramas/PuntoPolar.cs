namespace Soldadura.App.Controls.Diagramas;

/// <summary>Semáforo de un punto de muestra en los diagramas de planta.</summary>
public enum EstadoPunto { SinDatos, Ok, Revisar, Fuera }

/// <summary>
/// Muestra para los diagramas: en circular, <paramref name="AnguloGrados"/> es el ángulo y
/// <paramref name="Posicion"/> el radio de la línea central; en lineal, posición a lo largo y
/// posición central.
/// </summary>
public record PuntoPolar(int Numero, double AnguloGrados, double Posicion, EstadoPunto Estado, bool Seleccionado);
