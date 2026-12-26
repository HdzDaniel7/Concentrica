namespace Soldadura.Core.Herramientas;

/// <summary>Inclinación estimada de un corte. Factor = cos θ (medido × factor = corregido).</summary>
public sealed record ResultadoInclinacion(bool Valido, double ThetaGrados, double Factor, string Explicacion)
{
    public double Corregir(double medido) => medido * Factor;
}

/// <summary>Cabeceo fuera de plano: las medidas se alargan por 1/cos θ.</summary>
public static class CorreccionInclinacion
{
    public static ResultadoInclinacion Calcular(double real, double medido)
    {
        if (!(real > 0) || !(medido > 0) || !double.IsFinite(real) || !double.IsFinite(medido))
            return Invalido("El tamaño real y el medido deben ser mayores que 0.");
        if (real > medido)
            return Invalido("El tamaño medido no puede ser menor que el real: la inclinación solo alarga. Revisa la escala o los datos.");

        double factor = real / medido;
        return new ResultadoInclinacion(true, Math.Acos(factor) * 180 / Math.PI, factor, "");

        static ResultadoInclinacion Invalido(string porque) => new(false, 0, 1, porque);
    }
}
