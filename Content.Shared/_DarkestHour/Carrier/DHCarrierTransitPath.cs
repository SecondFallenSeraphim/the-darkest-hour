using System.Numerics;
using Content.Shared._DarkestHour.Shuttles.Rift;

namespace Content.Shared._DarkestHour.Carrier;

/// <summary>
/// Sci-fi cruise transit polylines: orbital-arc waypoints with soft gravity deflection
/// from massive bodies (stars / gas giants). Speeds stay intentionally low on the engine side.
/// </summary>
public static class DHCarrierTransitPath
{
    /// <summary>How close to the insertion marker counts as “already near orbit” (meters).</summary>
    public const float NearInsertionMeters = 12_000f;

    private const int ArcSamples = 8;
    private const float ArcBulge = 0.28f;

    /// <summary>
    /// Build a curved transfer from <paramref name="from"/> to <paramref name="to"/> in system-local coords,
    /// then nudge interior points by gravity wells of massive bodies.
    /// </summary>
    public static List<Vector2> Build(Vector2 from, Vector2 to, IReadOnlyList<DHCelestialBody>? bodies = null)
    {
        var delta = to - from;
        var distance = delta.Length();
        if (distance < 1f)
            return new List<Vector2> { from, to };

        var dir = delta / distance;
        // Perpendicular bulge for a natural orbital-transfer feel (not a straight crawl).
        var perp = new Vector2(-dir.Y, dir.X);
        // Prefer bulge toward the nearer massive body if any, else a stable handedness.
        if (bodies != null)
        {
            var mid = (from + to) * 0.5f;
            DHCelestialBody? attractor = null;
            var best = float.MaxValue;
            foreach (var body in bodies)
            {
                if (body.Kind is not (DHCelestialKind.Star or DHCelestialKind.GasGiant))
                    continue;
                var d = (body.Position - mid).Length();
                if (d < best)
                {
                    best = d;
                    attractor = body;
                }
            }

            if (attractor != null)
            {
                var toward = attractor.Position - mid;
                if (toward.LengthSquared() > 1f && Vector2.Dot(toward, perp) < 0f)
                    perp = -perp;
            }
        }

        var bulge = MathF.Min(distance * ArcBulge, 80_000f);
        var control = (from + to) * 0.5f + perp * bulge;

        var path = new List<Vector2>(ArcSamples + 1) { from };
        for (var i = 1; i < ArcSamples; i++)
        {
            var t = i / (float) ArcSamples;
            // Quadratic Bezier: from → control → to.
            var a = Vector2.Lerp(from, control, t);
            var b = Vector2.Lerp(control, to, t);
            path.Add(Vector2.Lerp(a, b, t));
        }

        path.Add(to);

        if (bodies is { Count: > 0 })
            DeflectByGravity(path, bodies);

        return path;
    }

    /// <summary>
    /// Soft gravity influence: massive bodies bend interior waypoints (ends stay fixed).
    /// Push is away from the solid radius so paths skirt stars/giants instead of clipping cores.
    /// </summary>
    public static void DeflectByGravity(List<Vector2> path, IReadOnlyList<DHCelestialBody> bodies)
    {
        if (path.Count < 3)
            return;

        for (var i = 1; i < path.Count - 1; i++)
        {
            var p = path[i];
            var push = Vector2.Zero;
            foreach (var body in bodies)
            {
                if (body.Kind is not (DHCelestialKind.Star or DHCelestialKind.GasGiant))
                    continue;

                var offset = p - body.Position;
                var dist = offset.Length();
                var influence = body.Radius * (body.Kind == DHCelestialKind.Star ? 3.5f : 2.2f);
                if (dist < 1f || dist > influence * 4f)
                    continue;

                var dir = offset / dist;
                // Soft 1/r² falloff inside the influence sphere; stronger near the surface.
                var u = influence / dist;
                var strength = body.Radius * 0.35f * u * u;
                // Prefer skirting outside the body rather than diving through.
                if (dist < body.Radius * 1.15f)
                    strength += (body.Radius * 1.15f - dist);
                push += dir * strength;
            }

            // Cap per-waypoint deflection so the arc stays readable.
            var mag = push.Length();
            if (mag > 1f)
            {
                var cap = 40_000f;
                if (mag > cap)
                    push *= cap / mag;
                path[i] = p + push;
            }
        }
    }
}
