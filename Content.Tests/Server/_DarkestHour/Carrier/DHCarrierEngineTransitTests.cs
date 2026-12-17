using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server._DarkestHour.Carrier;
using Content.Shared._DarkestHour.Carrier;
using Content.Shared._DarkestHour.Shuttles.Rift;
using NUnit.Framework;

namespace Content.Tests.Server._DarkestHour.Carrier;

/// <summary>
/// Pure transit helpers: polyline progress, intentional low-speed duration, arc + gravity path.
/// Multi-grid motion itself is <c>DHCarrierDecksSystem.SetGroupWorldPosition</c> (hull + decks).
/// </summary>
[TestFixture, TestOf(typeof(DHCarrierEngineSystem))]
[Parallelizable(ParallelScope.All)]
public sealed class DHCarrierEngineTransitTests
{
    [Test]
    public void PointAlongPath_EndpointsAndMidpoint()
    {
        var path = new List<Vector2>
        {
            new(0f, 0f),
            new(100f, 0f),
            new(100f, 100f),
        };

        Assert.That(DHCarrierEngineSystem.PointAlongPath(path, 0f), Is.EqualTo(new Vector2(0f, 0f)));
        Assert.That(DHCarrierEngineSystem.PointAlongPath(path, 1f), Is.EqualTo(new Vector2(100f, 100f)));

        // Total length 200: t=0.25 → 50 along first segment.
        var quarter = DHCarrierEngineSystem.PointAlongPath(path, 0.25f);
        Assert.That(quarter.X, Is.EqualTo(50f).Within(0.01f));
        Assert.That(quarter.Y, Is.EqualTo(0f).Within(0.01f));

        // t=0.75 → 50 along second segment.
        var threeQuarter = DHCarrierEngineSystem.PointAlongPath(path, 0.75f);
        Assert.That(threeQuarter.X, Is.EqualTo(100f).Within(0.01f));
        Assert.That(threeQuarter.Y, Is.EqualTo(50f).Within(0.01f));
    }

    [Test]
    public void TransitDuration_ClampsToIntentionalLowSpeedBand()
    {
        // Short hop: distance 100 m / 80 m/s = 1.25 s → clamp up to 90 s.
        var shortPath = new List<Vector2> { Vector2.Zero, new(100f, 0f) };
        Assert.That(DHCarrierEngineSystem.TransitDurationForPath(shortPath),
            Is.EqualTo(TimeSpan.FromSeconds(90)));

        // Mid hop: 80_000 m / 80 = 1000 s (inside band).
        var midPath = new List<Vector2> { Vector2.Zero, new(80_000f, 0f) };
        Assert.That(DHCarrierEngineSystem.TransitDurationForPath(midPath),
            Is.EqualTo(TimeSpan.FromSeconds(1000)));

        // Long hop: clamp to 1800 s (30 min).
        var longPath = new List<Vector2> { Vector2.Zero, new(1_000_000f, 0f) };
        Assert.That(DHCarrierEngineSystem.TransitDurationForPath(longPath),
            Is.EqualTo(TimeSpan.FromSeconds(1800)));
    }

    [Test]
    public void BuildTransitPath_IsCurvedNotStraightMidpoint()
    {
        var from = new Vector2(0f, 0f);
        var to = new Vector2(100_000f, 0f);
        var path = DHCarrierTransitPath.Build(from, to);

        Assert.That(path.Count, Is.GreaterThan(3));
        Assert.That(path[0], Is.EqualTo(from));
        Assert.That(path[^1], Is.EqualTo(to));

        // Interior points leave the straight chord (sci-fi arc bulge).
        var mid = path[path.Count / 2];
        Assert.That(MathF.Abs(mid.Y), Is.GreaterThan(100f));
    }

    [Test]
    public void BuildTransitPath_MassiveBodiesDeflectInterior()
    {
        var from = new Vector2(-50_000f, 0f);
        var to = new Vector2(50_000f, 0f);
        var star = new DHCelestialBody
        {
            Id = "Star",
            Name = "dh-celestial-tau",
            Kind = DHCelestialKind.Star,
            Position = new Vector2(0f, 5_000f),
            Radius = 20_000f,
        };

        var plain = DHCarrierTransitPath.Build(from, to);
        var bent = DHCarrierTransitPath.Build(from, to, new List<DHCelestialBody> { star });

        Assert.That(plain.Count, Is.EqualTo(bent.Count));
        Assert.That(plain[0], Is.EqualTo(bent[0]));
        Assert.That(plain[^1], Is.EqualTo(bent[^1]));

        var shifted = false;
        for (var i = 1; i < plain.Count - 1; i++)
        {
            if ((plain[i] - bent[i]).LengthSquared() > 1f)
            {
                shifted = true;
                break;
            }
        }

        Assert.That(shifted, Is.True, "Gravity well should nudge at least one interior waypoint.");
    }

    [Test]
    public void NearInsertion_ThresholdIsIntentional()
    {
        Assert.That(DHCarrierTransitPath.NearInsertionMeters, Is.EqualTo(12_000f));
    }
}
