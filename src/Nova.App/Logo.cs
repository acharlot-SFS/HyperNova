using System.Windows;
using System.Windows.Media;

namespace Nova.App;

/// <summary>
/// Nova's mark, a supernova: a core, the flash across it and the ring thrown outwards.
/// Drawn on a 48 by 48 grid.
/// </summary>
public static class Logo
{
    private static readonly Point Centre = new(24, 24);

    public static Geometry Shape { get; } = Build();

    /// <summary>The core and flash alone, which stay still while the ring turns.</summary>
    public static Geometry Middle { get; } = Frozen(BuildMiddle());

    /// <summary>
    /// The ring with two breaks in it, to be stroked and spun while Nova is working. Each arc
    /// covers 137 degrees, leaving two gaps of 43.
    /// </summary>
    public static Geometry BrokenRing { get; } = Frozen(Geometry.Parse(
        "M39,24 A15,15 0 0 1 13.03,34.23 M9,24 A15,15 0 0 1 34.97,13.77"));

    /// <summary>Shown in place of the logo when something has gone wrong.</summary>
    public static Geometry Warning { get; } = Frozen(Geometry.Parse(
        "F0 M24,5 L46,43 L2,43 Z M21.5,18 L26.5,18 L25.5,30 L22.5,30 Z M21.5,33.5 L26.5,33.5 L26.5,38.5 L21.5,38.5 Z"));

    private static Geometry Build()
    {
        var ring = new CombinedGeometry(GeometryCombineMode.Exclude,
            new EllipseGeometry(Centre, 16.75, 16.75), new EllipseGeometry(Centre, 13.25, 13.25));
        return Frozen(new CombinedGeometry(GeometryCombineMode.Union, ring, BuildMiddle()));
    }

    private static CombinedGeometry BuildMiddle() => new(GeometryCombineMode.Union,
        new EllipseGeometry(Centre, 6, 6),
        Geometry.Parse("M1,24 Q18,22.5 24,20 Q30,22.5 47,24 Q30,25.5 24,28 Q18,25.5 1,24 Z"));

    private static Geometry Frozen(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }
}
