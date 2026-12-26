using System.Windows;

namespace Soldadura.App.Imagen;

/// <summary>Geometría de dibujo compartida por el overlay en pantalla y el PNG.</summary>
internal static class GeometriaOverlay
{
    /// <summary>Pie de la perpendicular de <paramref name="p"/> sobre la recta a-b.</summary>
    public static Point Pie(Point p, Point a, Point b)
    {
        Vector d = b - a;
        if (d.LengthSquared < 1e-12) return a;
        double t = Vector.Multiply(p - a, d) / d.LengthSquared;
        return a + d * t;
    }

    /// <summary>Recorta la recta a-b al rectángulo [0,w]×[0,h]; null si no lo cruza.</summary>
    public static (Point, Point)? Extender(Point a, Point b, double w, double h)
    {
        Vector d = b - a;
        if (d.LengthSquared < 1e-12) return null;

        double tMin = double.NegativeInfinity, tMax = double.PositiveInfinity;
        if (!Recortar(a.X, d.X, w, ref tMin, ref tMax) || !Recortar(a.Y, d.Y, h, ref tMin, ref tMax))
            return null;
        return tMin < tMax ? (a + d * tMin, a + d * tMax) : null;

        static bool Recortar(double origen, double dir, double limite, ref double min, ref double max)
        {
            if (Math.Abs(dir) < 1e-9) return origen >= -0.5 && origen <= limite + 0.5;
            double t1 = -origen / dir, t2 = (limite - origen) / dir;
            min = Math.Max(min, Math.Min(t1, t2));
            max = Math.Min(max, Math.Max(t1, t2));
            return true;
        }
    }
}
