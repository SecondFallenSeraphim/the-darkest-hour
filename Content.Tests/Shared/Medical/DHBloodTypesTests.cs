using Content.Shared._DarkestHour.Medical.Blood;
using NUnit.Framework;

namespace Content.Tests.Shared.Medical;

[TestFixture, TestOf(typeof(DHBloodTypes))]
[Parallelizable(ParallelScope.All)]
public sealed class DHBloodTypesTests
{
    [TestCase(null, "A+", true)] // untyped pack → volume restore (CM)
    [TestCase("", "O-", true)]
    [TestCase("O-", null, true)] // no recipient type → allow
    [TestCase("O-", "A+", true)]
    [TestCase("O+", "A+", true)]
    [TestCase("A+", "A+", true)]
    [TestCase("A-", "A+", true)]
    [TestCase("B+", "A+", false)]
    [TestCase("AB+", "O-", false)]
    [TestCase("A+", "O+", false)]
    [TestCase("O+", "O-", false)]
    [TestCase("AB-", "AB+", false)]
    [TestCase("A-", "AB-", true)]
    [TestCase("B-", "AB-", true)]
    [TestCase("O-", "AB-", true)]
    [TestCase("AB-", "AB-", true)]
    [TestCase("A+", "AB+", true)]
    [TestCase("O+", "O+", true)]
    public void CanReceiveMatchesCmSafeBlood(string? donor, string? recipient, bool expected)
    {
        Assert.That(DHBloodTypes.CanReceive(recipient, donor), Is.EqualTo(expected));
    }

    [Test]
    public void AbPlusAcceptsAllStandardTypes()
    {
        var safe = DHBloodTypes.GetSafeDonors("AB+");
        Assert.That(safe, Is.EquivalentTo(new[] { "A-", "A+", "B-", "B+", "O-", "O+", "AB-", "AB+" }));
    }

    [Test]
    public void OMinusOnlyAcceptsOMinus()
    {
        Assert.That(DHBloodTypes.GetSafeDonors("O-"), Is.EquivalentTo(new[] { "O-" }));
    }
}
