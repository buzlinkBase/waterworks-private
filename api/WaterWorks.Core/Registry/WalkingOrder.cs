namespace WaterWorks.Core.Registry;

/// <summary>
/// Zones, routes and the consumers along a route are numbered in tens (10, 20, 30), so a new one can be
/// put between two others without renumbering the rest.
/// </summary>
public static class WalkingOrder
{
    public const int Step = 10;

    /// <summary>The next ten after the highest number in use: 10 when there is none, 60 after 57.</summary>
    public static int Next(int highest) => (Math.Max(0, highest) / Step + 1) * Step;
}
