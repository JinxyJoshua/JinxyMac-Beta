using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Xunit;

namespace JinxyMac.Core.Tests;

public class CrossbowSwitcherTests
{
    private const int Bow = '4', Sword = '1';

    private sealed record Sent(string What, double At);

    private static List<Sent> Run(int ms, bool shoots = true, Func<bool>? waits = null, object? gate = null, int swordMs = 120)
    {
        var sent = new List<Sent>();
        var clock = Stopwatch.StartNew();
        void Note(string what) { lock (sent) sent.Add(new Sent(what, clock.Elapsed.TotalMilliseconds)); }

        using (new CrossbowSwitcher(Bow, Sword, CrossbowSwitcher.BestBowMs, swordMs, () => shoots, waits ?? (() => false), gate ?? new object(),
                   (key, down) => Note((key == Bow ? "bow " : "sword ") + (down ? "down" : "up")), down => Note(down ? "shot" : "shot up")))
            Thread.Sleep(ms);
        return sent;
    }

    [Fact]
    public void EverySwapIsExactlyOneShotWithTheCrossbowInHand()
    {
        List<Sent> sent = Run(1000);
        string[] one = { "bow down", "bow up", "shot", "shot up", "sword down", "sword up" };

        Assert.Equal(0, sent.Count % one.Length);
        Assert.True(sent.Count >= one.Length * 4, $"only {sent.Count} sent");
        foreach (Sent[] swap in sent.Chunk(one.Length))
        {
            Assert.Equal(one, swap.Select(s => s.What));
            Assert.True(swap[2].At - swap[0].At >= CrossbowSwitcher.BestBowMs - 0.5, "shot before the crossbow was out");
            Assert.True(swap[4].At - swap[2].At >= CrossbowSwitcher.ShotMs - 0.5, "put away before the shot was seen");
        }
    }

    /// <summary>Sooner than the cooldown is a shot wasted, so late is allowed and early is not.</summary>
    [Fact]
    public void ShotsKeepToTheSchedule()
    {
        double every = CrossbowSwitcher.BestBowMs + CrossbowSwitcher.ShotMs + 120;
        double[] shots = Run(2500).Where(s => s.What == "shot").Select(s => s.At).ToArray();
        double[] gaps = shots.Zip(shots.Skip(1), (a, b) => b - a).OrderBy(g => g).ToArray();

        Assert.True(gaps.Length >= 10);

        // How tight the schedule can be held depends on the wait underneath it.
        // On a Mac that is mach_wait_until and lands inside a millisecond; on
        // anything else PreciseWait falls back to an ordinary sleep, which on
        // Windows rounds to about 15 ms and so runs every cycle late. The claim
        // is about the Mac, where this ships — the looser bound elsewhere still
        // catches a schedule that has stopped being a schedule.
        double slack = PreciseWait.HighResolutionAvailable ? 1 : 20;

        Assert.InRange(gaps[gaps.Length / 2], every - slack, every + slack);

        // Never early, whatever the platform: a shot inside the cooldown is a
        // shot wasted, which is the whole reason the timing is counted this way.
        Assert.True(gaps[0] >= every - 8, $"one came {every - gaps[0]:0.0} ms early");
    }

    [Fact]
    public void TheBestNumbersAreJustPastTheCooldown() =>
        Assert.InRange(CrossbowSwitcher.BestBowMs + CrossbowSwitcher.ShotMs + CrossbowSwitcher.BestSwordMs,
            CrossbowSwitcher.CooldownMs + 20, CrossbowSwitcher.CooldownMs + 40);

    [Fact]
    public void TheClickerIsHeldOffWhileTheCrossbowIsOut()
    {
        var gate = new object();
        int inside = 0, clicks = 0;
        bool stop = false;
        var out_ = false;
        var clicker = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                lock (gate)
                {
                    clicks++;
                    if (Volatile.Read(ref out_)) inside++;
                }
                Thread.Sleep(1);
            }
        });
        clicker.Start();
        using (new CrossbowSwitcher(Bow, Sword, 35, 60, () => true, () => false, gate,
                   (key, down) => { if (down) Volatile.Write(ref out_, key == Bow); }, _ => { }))
            Thread.Sleep(800);
        Volatile.Write(ref stop, true);
        clicker.Join();

        Assert.Equal(0, inside);
        Assert.True(clicks > 20);
    }

    [Fact]
    public void StoppingHalfWayPutsTheSwordBackWithNothingHeld()
    {
        for (int at = 5; at <= 65; at += 12)
        {
            List<Sent> sent = Run(at, swordMs: 1000);
            Assert.Equal("sword up", sent[^1].What);
            foreach (string what in new[] { "bow", "sword" })
                Assert.Equal(sent.Count(s => s.What == what + " down"), sent.Count(s => s.What == what + " up"));
            Assert.Equal(sent.Count(s => s.What == "shot"), sent.Count(s => s.What == "shot up"));
        }
    }

    [Fact]
    public void ItOnlySwapsWhenTheShootingIsLeftToThePlayer() =>
        Assert.DoesNotContain(Run(400, shoots: false), s => s.What.StartsWith("shot"));

    [Fact]
    public void NothingIsPressedWhileItWaits() => Assert.Empty(Run(300, waits: () => true));
}
