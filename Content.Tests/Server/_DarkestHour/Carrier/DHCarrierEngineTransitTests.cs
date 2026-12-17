using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server._DarkestHour.Carrier;
using NUnit.Framework;

namespace Content.Tests.Server._DarkestHour.Carrier;

/// <summary>
/// Pure transit helpers: polyline progress and intentionally low cruise duration clamp.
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
}
