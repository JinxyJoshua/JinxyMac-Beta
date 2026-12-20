using System;

namespace JinxyMac.Core;

/// <summary>
/// One turn of the click loop: so many clicks straight after each other, each
/// held for the same time, then a rest.
/// </summary>
/// <param name="Clicks">Clicks sent back to back.</param>
/// <param name="HoldMs">How long each one is held.</param>
/// <param name="RestMs">How long the button then stays up.</param>
/// <remarks>
/// One at a time and evenly spaced for as long as both halves of a click can be
/// made long enough for a game to see. Faster than that, they go out in small
/// groups: an operating system hands a sleeping thread back about a millisecond
/// late, which is most of a 2 ms cycle, and waking less often is what keeps the
/// speed right.
///
/// <para>The average is never changed to suit the grouping: the rest is whatever
/// is left of the time those clicks were due to take. That is the whole point —
/// the speed on the slider is the speed that goes out.</para>
///
/// <para>Ported from the Windows build unchanged apart from the namespace. It
/// does no platform work at all, which is why it could come across as it is.</para>
/// </remarks>
public readonly record struct ClickBurst(int Clicks, double HoldMs, double RestMs)
{
    /// <summary>The shortest press, and the shortest gap, a single click is given.</summary>
    public const double ShortestMs = 4;

    /// <summary>Faster than this there is no room for both, so clicks go out in pairs.</summary>
    public const double PairsAboveCps = 1000 / (2 * ShortestMs);

    /// <summary>
    /// Where pairs start when they are asked for. Some find they land better, and
    /// some games take two clicks with nothing between them for one, so it is a
    /// choice rather than the default.
    /// </summary>
    public const double PairsWhenAskedFromCps = 50;

    /// <summary>From here up, a very short press is stretched. Slower taps are on purpose.</summary>
    private const double StretchFromCps = 50;

    /// <summary>Past this speed they go out in threes.</summary>
    public const double ThreesAboveCps = 500;

    /// <summary>
    /// Least time the button stays up in a turn. Without it a full duty cycle
    /// is one press that never ends.
    /// </summary>
    private const double MinRestMs = 1.0;

    private const double MinRestShare = 0.1;

    public double LengthMs => Clicks * HoldMs + RestMs;

    /// <summary>One click at a time, with exactly the timing given.</summary>
    public static ClickBurst Single(ClickTiming timing) =>
        new(1, timing.DownMs, timing.PeriodMs - timing.DownMs);

    /// <param name="pairs">Two at a time well before there is any need to.</param>
    public static ClickBurst From(ClickTiming timing, bool pairs = false)
    {
        if (timing.PeriodMs <= 0) return default;

        // Compared with a hair of tolerance, so a speed sitting on a boundary
        // does not fall either side of it on a rounding error.
        double cps = timing.Cps + 1e-9;

        int clicks = cps > ThreesAboveCps + 1e-6
            ? 3
            : cps > PairsAboveCps + 1e-6 || (pairs && cps >= PairsWhenAskedFromCps)
                ? 2
                : 1;

        double length = clicks * timing.PeriodMs;

        double rest = Math.Max(
            clicks == 1 ? Math.Min(ShortestMs, length / 2) : MinRestMs,
            length * MinRestShare);

        double longestHold = Math.Max(0, (length - rest) / clicks);

        double shortestHold = clicks == 1 && cps >= StretchFromCps
            ? Math.Min(ShortestMs, longestHold)
            : 0;

        double hold = Math.Clamp(timing.DownMs, shortestHold, longestHold);

        return new ClickBurst(clicks, hold, length - clicks * hold);
    }
}
