using Content.Shared._WG.TitleScreen;
using NUnit.Framework;

namespace Content.Tests._WG.TitleScreen;

/// <summary>The neon rule's effect names, waits and shapes.</summary>
[TestFixture]
[TestOf(typeof(WGNeonTimings))]
public sealed class WGNeonTimingsTest
{
    [Test]
    public void IdsRoundTrip()
    {
        foreach (var effect in WGNeonTimings.All)
        {
            Assert.That(WGNeonTimings.TryParse(WGNeonTimings.Id(effect), out var parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(effect));
        }

        Assert.That(WGNeonTimings.TryParse("confetti", out _), Is.False);
    }

    [Test]
    public void OnlyRandomEffectsWait()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Pulse, 1f, 0.5f), Is.Null);
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Charge, 1f, 0.5f), Is.Null);
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 0f, 0.5f), Is.Null, "a rate of zero turns random effects off");
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 1f, 0f), Is.EqualTo(45f));
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 1f, 1f), Is.EqualTo(90f));
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 2f, 0f), Is.EqualTo(22.5f), "twice the rate, half the wait");
            Assert.That(WGNeonTimings.NextWait(WGNeonEffect.Sweep, 100f, 0f), Is.EqualTo(45f / WGNeonTimings.MaxRandomRate));
        });
    }

    [Test]
    public void Shapes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGNeonTimings.StutterBrightness(0.05f), Is.LessThan(1f));
            Assert.That(WGNeonTimings.StutterBrightness(0.9f), Is.EqualTo(1f), "a stutter settles");
            Assert.That(WGNeonTimings.TicksStrength(0f), Is.Zero);
            Assert.That(WGNeonTimings.TicksStrength(0.5f), Is.EqualTo(1f));
            Assert.That(WGNeonTimings.TicksStrength(1f), Is.Zero);
            Assert.That(WGNeonTimings.SweepCentre(0f), Is.LessThan(0f), "the sweep starts off the rule");
            Assert.That(WGNeonTimings.SweepCentre(1f), Is.GreaterThan(1f), "and ends off it");
            Assert.That(WGNeonTimings.ChargeStrength(0.01f), Is.GreaterThan(WGNeonTimings.ChargeStrength(0.5f)));
            Assert.That(WGNeonTimings.ChargeStrength(-1f), Is.Zero, "nothing when no charge is playing");
        });
    }

    [Test]
    public void SettingsCloneIsIndependent()
    {
        var settings = new WGNeonSettings();
        var copy = settings.Clone();
        copy.Enabled.Remove(WGNeonEffect.Sweep);
        copy.RandomRate = 3f;
        Assert.That(settings.Enabled, Does.Contain(WGNeonEffect.Sweep));
        Assert.That(settings.RandomRate, Is.EqualTo(1f));
        Assert.That(settings.Enabled, Has.Count.EqualTo(WGNeonTimings.All.Length), "every effect starts enabled");
    }
}
