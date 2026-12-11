using System.Numerics;

namespace Content.Shared._DarkestHour.Aviation;

/// <summary>
/// Инерция авиации по образцу ручного круиза челнока (<c>DHDropshipSystem.Flight.Cruise</c>):
/// скорость набирается к целевому направлению и выбегает при отпускании газа — тот же «momentum / coasting».
/// </summary>
public static class DHAviationInertia
{
    /// <summary>
    /// Шаг инерции за кадр. При наличии желаемого направления разгоняемся к <paramref name="maxSpeed"/>,
    /// иначе гасим скорость с <paramref name="coastDeceleration"/> (выбег).
    /// </summary>
    public static Vector2 Integrate(
        Vector2 velocity,
        Vector2? desiredDirection,
        float maxSpeed,
        float acceleration,
        float coastDeceleration,
        float frameTime)
    {
        Vector2 target;
        float rate;
        if (desiredDirection is { } dir && dir.LengthSquared() > 1e-8f)
        {
            target = Vector2.Normalize(dir) * MathF.Max(0f, maxSpeed);
            rate = MathF.Max(0f, acceleration);
        }
        else
        {
            target = Vector2.Zero;
            rate = MathF.Max(0f, coastDeceleration);
        }

        return StepTowards(velocity, target, rate * MathF.Max(0f, frameTime));
    }

    /// <summary>Сдвиг вектора к цели не быстрее <paramref name="maxDelta"/> за шаг.</summary>
    public static Vector2 StepTowards(Vector2 current, Vector2 target, float maxDelta)
    {
        if (maxDelta <= 0f)
            return current;

        var delta = target - current;
        var length = delta.Length();
        if (length <= maxDelta || length < 1e-8f)
            return target;

        return current + delta * (maxDelta / length);
    }
}
