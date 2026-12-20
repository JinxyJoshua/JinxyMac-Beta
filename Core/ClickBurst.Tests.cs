using Xunit;

namespace JinxyMac.Core.Tests;

/// <summary>
/// How a speed and duty cycle become presses: how many go out together, how
/// long each is held, and how long the button then rests.
/// </summary>
/// <remarks>
/// Ported with the engine itself. These are the tests that say the slider's
/// number is the number that goes out, which is the one claim the whole change
/// rests on.
/// </remarks>
public class ClickBurstTests
{
    private static ClickBurst Plan(double cps, double duty) =>
        ClickBurst.From(ClickTimings.Resolve(cps, duty, hitFix: false));

    /// <summary>The whole point: the slider is what gets sent.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(49.9)]
    [InlineData(50)]
    [InlineData(75.65)]
    [InlineData(200)]
    [InlineData(501)]
    [InlineData(1000)]
    public void SendsTheFullSpeedThatWasSet(double cps)
    {
        ClickBurst b = Plan(cps, 0.5);

        Assert.Equal(cps, b.Clicks / (b.Clicks * b.HoldMs + b.RestMs) * 1000, 6);
    }

    [Theory]
    [InlineData(10, 1)]
    [InlineData(49, 1)]
    [InlineData(50, 1)]
    [InlineData(75.65, 1)]
    [InlineData(125, 1)]
    [InlineData(126, 2)]
    [InlineData(500, 2)]
    [InlineData(600, 3)]
    [InlineData(1000, 3)]
    public void GroupsClicksOnceTheyComeFast(double cps, int clicks)
    {
        Assert.Equal(clicks, Plan(cps, 0.5).Clicks);
    }

    [Theory]
    [InlineData(33, 1)]
    [InlineData(49.9, 1)]
    [InlineData(50, 2)]
    [InlineData(85.86, 2)]
    [InlineData(600, 3)]
    public void FastPairsStartSooner(double cps, int clicks)
    {
        ClickBurst b = ClickBurst.From(ClickTimings.Resolve(cps, 0.64, hitFix: false), pairs: true);

        Assert.Equal(clicks, b.Clicks);
        Assert.Equal(cps, b.Clicks / b.LengthMs * 1000, 6);
        Assert.True(b.RestMs >= 0.99);
    }

    /// <summary>Slow clicks are held for exactly the share that was asked for.</summary>
    [Fact]
    public void HoldsForTheDutyCycle()
    {
        ClickBurst b = Plan(10, 0.67);

        Assert.Equal(67, b.HoldMs, 6);
        Assert.Equal(33, b.RestMs, 6);
    }

    /// <summary>
    /// A button that never comes up is one long press, not clicks, so some of
    /// every cycle is kept for letting go whatever the duty cycle says.
    /// </summary>
    [Theory]
    [InlineData(10, 1.0)]
    [InlineData(75.65, 0.9121)]
    [InlineData(75.65, 1.0)]
    [InlineData(500, 1.0)]
    [InlineData(1000, 1.0)]
    public void AlwaysLetsGoBetweenBursts(double cps, double duty)
    {
        ClickBurst b = Plan(cps, duty);

        Assert.True(b.RestMs >= 0.99, $"rest was {b.RestMs}");
        Assert.True(b.HoldMs >= 0);
    }

    [Fact]
    public void ATapHasNoHoldAtAll() => Assert.Equal(0, Plan(20, 0).HoldMs);

    [Fact]
    public void NothingIsPlannedForAZeroSpeed() => Assert.Equal(0, Plan(0, 0.5).Clicks);

    /// <summary>The HitFix and building speeds stay one even click at a time.</summary>
    [Fact]
    public void TheSlowFixedModesAreNotGrouped()
    {
        Assert.Equal(1, ClickBurst.From(ClickTimings.Resolve(100, 0.5, hitFix: true)).Clicks);
        Assert.Equal(1, ClickBurst.From(ClickTimings.Resolve(1000, 0.9, hitFix: true)).Clicks);

        ClickBurst building = Plan(35, 0.01);
        Assert.Equal(1, building.Clicks);
        Assert.Equal(1000.0 / 35 * 0.01, building.HoldMs, 6);
    }

    /// <summary>
    /// Reported in Roblox: clicks going out with other clickers working fine. Two
    /// clicks with nothing between them can be read as one press that never ended.
    /// </summary>
    [Theory]
    [InlineData(50, 0.5)]
    [InlineData(75.65, 0.9121)]
    [InlineData(75.65, 0.02)]
    [InlineData(100, 1.0)]
    [InlineData(125, 0.5)]
    public void EveryPressAndEveryGapIsLongEnoughToBeSeen(double cps, double duty)
    {
        ClickBurst b = Plan(cps, duty);

        Assert.Equal(1, b.Clicks);
        Assert.True(b.HoldMs >= ClickBurst.ShortestMs - 1e-9, $"held {b.HoldMs}");
        Assert.True(b.RestMs >= ClickBurst.ShortestMs - 1e-9, $"rested {b.RestMs}");
    }

    /// <summary>Building taps on purpose, and slow clicks keep what was asked for.</summary>
    [Fact]
    public void SlowClicksAreLeftAlone()
    {
        Assert.Equal(1000.0 / 35 * 0.01, Plan(35, 0.01).HoldMs, 6);
        Assert.Equal(90, Plan(10, 0.9).HoldMs, 6);
    }

    /// <summary>
    /// A single click sent exactly as asked, with no grouping and no stretching,
    /// which is what the slower paths still use.
    /// </summary>
    [Fact]
    public void ASingleClickKeepsTheTimingItWasGiven()
    {
        ClickBurst b = ClickBurst.Single(new ClickTiming(DownMs: 20, PeriodMs: 50));

        Assert.Equal(1, b.Clicks);
        Assert.Equal(20, b.HoldMs, 6);
        Assert.Equal(30, b.RestMs, 6);
        Assert.Equal(50, b.LengthMs, 6);
    }
}
