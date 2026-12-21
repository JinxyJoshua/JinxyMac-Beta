using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace JinxyMac.Core;

/// <summary>Waits for a moment in time, to within a fraction of a millisecond.</summary>
/// <remarks>
/// <c>Thread.Sleep</c> comes back up to a couple of milliseconds late, and on a
/// machine with anything else running it is worse. At 86 clicks a second that
/// moved each click about half a millisecond, which is most of the gap between
/// one click and the next.
///
/// <para>The Windows build solves this with a high-resolution waitable timer.
/// macOS has no such object, so this is the same idea rebuilt on
/// <c>mach_wait_until</c>, which is the system's own absolute-deadline sleep and
/// the primitive Apple's own audio and animation code waits on. The last
/// fraction of a millisecond is spun, because no sleep lands that precisely.</para>
///
/// <para>Deliberately not <c>nanosleep</c>: that is relative, so the time spent
/// working out how long to sleep for is time the deadline has already moved past.
/// A deadline cannot drift.</para>
/// </remarks>
public static class PreciseWait
{
    /// <summary>How much of the wait is spun. Costs about a hundredth of one core.</summary>
    private const double SpinMs = 0.5;

    /// <summary>With Ultra Accuracy on.</summary>
    private const double LongSpinMs = 1.5;

    /// <summary>
    /// Never longer than this in one go.
    /// </summary>
    /// <remarks>
    /// The button can be down while this waits, so a stop must not have to wait
    /// out a long hold before the button comes up.
    /// </remarks>
    private const double SliceMs = 20;

    private static readonly double TicksPerMs = Stopwatch.Frequency / 1000.0;

    /// <param name="target">In <see cref="Stopwatch"/> time.</param>
    /// <param name="exact">Spins for longer at the end, for the last bit of accuracy.</param>
    /// <returns>False if it was cut short.</returns>
    public static bool Until(long target, bool exact, CancellationToken token)
    {
        double spin = exact ? LongSpinMs : SpinMs;

        var spinner = new SpinWait();

        while (true)
        {
            if (token.IsCancellationRequested) return false;

            double left = (target - Stopwatch.GetTimestamp()) / TicksPerMs;
            if (left <= 0) return true;

            if (left > spin + 0.2)
            {
                Rest(Math.Min(left - spin, SliceMs));
            }
            else
            {
                // SpinOnce rather than a bare SpinWait, and with the escalation
                // to Sleep(1) disabled: that sleep overshoots by more than the
                // whole stretch being spun for. Same reasoning as the clicker's
                // own tail — see Clicker.WaitUntil.
                spinner.SpinOnce(sleep1Threshold: -1);
            }
        }
    }

    private static void Rest(double ms)
    {
        if (RestOnMach(ms)) return;

        // Not macOS, or the system refused the wait. A short sleep at a time,
        // which is what this class exists to improve on but is still correct.
        if (ms >= 1) Thread.Sleep(1);
        else Thread.SpinWait(40);
    }

    /// <summary>
    /// Sleeps until a mach deadline, which is the accurate half of this.
    /// </summary>
    /// <returns>False if the wait could not be made, so the caller falls back.</returns>
    private static bool RestOnMach(double ms)
    {
        if (!OperatingSystem.IsMacOS()) return false;

        try
        {
            double ticksPerMs = MachTicksPerMs;
            if (ticksPerMs <= 0) return false;

            ulong deadline = mach_absolute_time() + (ulong)(ms * ticksPerMs);

            // KERN_SUCCESS. Anything else — including being woken early by a
            // signal — falls back rather than being trusted.
            return mach_wait_until(deadline) == 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Mach ticks in a millisecond on this machine.
    /// </summary>
    /// <remarks>
    /// <c>mach_absolute_time</c> counts in units the hardware chooses, not in
    /// nanoseconds, and the two differ by a ratio the kernel reports. On Apple
    /// silicon it is 125/3 — so treating a tick as a nanosecond, which happens
    /// to be right on Intel, would wait about forty times too long on an M1.
    /// Read once: it cannot change while the machine is running.
    /// </remarks>
    private static readonly double MachTicksPerMs = ReadMachTicksPerMs();

    private static double ReadMachTicksPerMs()
    {
        if (!OperatingSystem.IsMacOS()) return 0;

        try
        {
            if (mach_timebase_info(out MachTimebase timebase) != 0) return 0;
            if (timebase.Numer == 0 || timebase.Denom == 0) return 0;

            // ns = ticks * numer / denom, so ticks per ms = 1e6 * denom / numer.
            return 1_000_000.0 * timebase.Denom / timebase.Numer;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MachTimebase
    {
        public uint Numer;
        public uint Denom;
    }

    /// <summary>
    /// Whether the accurate path is actually available on this machine.
    /// </summary>
    /// <remarks>
    /// Exposed because every way this can fail — a missing library, a renamed
    /// entry point, a timebase that reads as zero — degrades silently to the
    /// sleep fallback, and the only symptom is clicks arriving late. That is
    /// indistinguishable from an overloaded machine, which is how it first went
    /// unnoticed. A test asserts this is true on macOS, so a broken import says
    /// so in one line instead of turning up as a timing failure.
    /// </remarks>
    public static bool HighResolutionAvailable =>
        OperatingSystem.IsMacOS() && MachTicksPerMs > 0;

    /// <summary>Mach ticks in a millisecond, or 0 where there are none. For tests.</summary>
    public static double TicksPerMillisecond => MachTicksPerMs;

    // "libc" rather than an absolute path: on macOS the system libraries live in
    // the dyld shared cache rather than on disk as files, and this is the name
    // .NET maps to libSystem for exactly these calls.
    private const string System = "libc";

    [DllImport(System)]
    private static extern ulong mach_absolute_time();

    [DllImport(System)]
    private static extern int mach_wait_until(ulong deadline);

    [DllImport(System)]
    private static extern int mach_timebase_info(out MachTimebase info);
}
