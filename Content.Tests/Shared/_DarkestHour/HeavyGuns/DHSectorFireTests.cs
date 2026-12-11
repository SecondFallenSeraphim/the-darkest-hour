using System.Collections.Generic;
using Content.Shared._DarkestHour.HeavyGuns;
using NUnit.Framework;

namespace Content.Tests.Shared._DarkestHour.HeavyGuns;

[TestFixture, TestOf(typeof(DHSectorFire))]
[Parallelizable(ParallelScope.All)]
public sealed class DHSectorFireTests
{
    private static readonly IReadOnlyList<string> Neighbors = new[] { "Spaceport", "Forest" };

    [Test]
    public void FieldGun_SameSector_AlwaysAllowed()
    {
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", null, Neighbors, sameSectorOnly: false), Is.True);
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "MilitaryBase", Neighbors, sameSectorOnly: false), Is.True);
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "", Neighbors, sameSectorOnly: false), Is.True);
    }

    [Test]
    public void FieldGun_AdjacentNeighbor_Allowed()
    {
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "Spaceport", Neighbors, sameSectorOnly: false), Is.True);
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "Forest", Neighbors, sameSectorOnly: false), Is.True);
    }

    [Test]
    public void FieldGun_NonAdjacent_Rejected()
    {
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "DesertRls", Neighbors, sameSectorOnly: false), Is.False);
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "Spaceport", neighbors: null, sameSectorOnly: false), Is.False);
        Assert.That(DHSectorFire.AllowsTarget(null, "Spaceport", Neighbors, sameSectorOnly: false), Is.False);
    }

    [Test]
    public void Mortar_SameSectorOnly_BlocksAdjacent()
    {
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "MilitaryBase", Neighbors, sameSectorOnly: true), Is.True);
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", null, Neighbors, sameSectorOnly: true), Is.True);
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "Spaceport", Neighbors, sameSectorOnly: true), Is.False);
        Assert.That(DHSectorFire.AllowsTarget("MilitaryBase", "Forest", Neighbors, sameSectorOnly: true), Is.False);
    }

    [Test]
    public void IsCrossSector_DetectsHop()
    {
        Assert.That(DHSectorFire.IsCrossSector("A", "B"), Is.True);
        Assert.That(DHSectorFire.IsCrossSector("A", "A"), Is.False);
        Assert.That(DHSectorFire.IsCrossSector("A", null), Is.False);
        Assert.That(DHSectorFire.IsCrossSector(null, "B"), Is.False);
    }
}
