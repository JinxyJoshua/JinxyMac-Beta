using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Xunit;

namespace JinxyMac.Core.Tests;

public class CannonBreakerTests
{
    /// <summary>Runs a hold through the timer a millisecond at a time and says when it clicked.</summary>
    private static List<long> Clicks(int heldMs, int afterMs = 30, int holds = 1)
    {
        var timer = new LaunchTimer();
        var at = new List<long>();
        long now = 1000;
        for (int h = 0; h < holds; h++)
        {
            for (int i = 0; i < 1500; i++, now++)
                if (timer.Step(i < heldMs, now, afterMs)) at.Add(now - (1000 + h * 1500));
        }
        return at;
    }

    [Fact]
    public void ItClicksRightAfterTheHoldLaunchesYou() =>
        Assert.Equal(LaunchTimer.HoldMs + 30, Assert.Single(Clicks(heldMs: 900)));

    /// <summary>People let go the instant they launch. The click still has to come.</summary>
    [Fact]
    public void LettingGoAsYouLaunchStillClicks() =>
        Assert.Equal(LaunchTimer.HoldMs + 30, Assert.Single(Clicks(heldMs: LaunchTimer.HoldMs + 5)));

    /// <summary>Breaking it before launching would leave nothing to launch from.</summary>
    [Theory]
    [InlineData(50)]
    [InlineData(250)]
    [InlineData(390)]
    public void LettingGoTooEarlyNeverClicks(int held) => Assert.Empty(Clicks(held));

    [Fact]
    public void EveryLaunchGetsItsOwnClick() => Assert.Equal(3, Clicks(heldMs: 500, holds: 3).Count);

    private static (int Downs, int Ups, long First) Launch(int clicks, Func<long, long> seenAt)
    {
        var sent = new List<(bool Down, long At)>();
        long start = Environment.TickCount64;
        using (var breaker = new CannonBreaker(
                   () => Environment.TickCount64 - start is > 60 and < 620,
                   () => seenAt(Environment.TickCount64),
                   down => { lock (sent) sent.Add((down, Environment.TickCount64 - start - 60)); }) { Clicks = clicks })
            Thread.Sleep(1100);

        return (sent.Count(s => s.Down), sent.Count(s => !s.Down), sent.Count == 0 ? -1 : sent[0].At);
    }

    [Fact]
    public void ItClicksAsManyTimesAsItWasToldAndAlwaysLetsGo()
    {
        (int downs, int ups, long first) = Launch(3, now => now);

        Assert.Equal((3, 3), (downs, ups));
        Assert.InRange(first, LaunchTimer.HoldMs, LaunchTimer.HoldMs + 120);
    }

    /// <summary>Holding the same key anywhere else, or in chat, is not a launch.</summary>
    [Fact]
    public void ItDoesNothingWithoutTheCannonOnScreen() => Assert.Equal((0, 0, -1), Launch(1, now => now - 5000));
}
