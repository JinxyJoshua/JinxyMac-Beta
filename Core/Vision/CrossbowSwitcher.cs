using System;
using System.Diagnostics;
using System.Threading;

namespace JinxyMac.Core;

/// <summary>
/// Takes out the crossbow, fires it once, and goes back to the sword, on a schedule
/// that does not drift.
/// </summary>
/// <remarks>
/// It used to only swap, and leave the shot to whichever of the clicker's clicks
/// happened to land in the time the crossbow was out. Now it makes that click itself,
/// once the crossbow has had time to be in hand, with the clicker held off until the
/// sword is back. One swap is one shot, at any click speed.
///
/// The game's cooldown is 1.3 seconds from one shot to the next. Sooner is a shot
/// wasted, so what matters is the time between shots and not between key presses,
/// and it is counted from a fixed start instead of adding up each wait.
/// </remarks>
public sealed class CrossbowSwitcher : IDisposable
{
    public const int CooldownMs = 1300;

    /// <summary>Two frames at 60 a second, to be sure the swap was seen before the click.</summary>
    public const int BestBowMs = 35;

    /// <summary>With the time the crossbow is out, a shot every 1.33 s: past the cooldown by enough for a late packet.</summary>
    public const int BestSwordMs = 1275;

    /// <summary>The click, and the last the crossbow is needed for. Longer than a frame, so the game cannot miss it.</summary>
    public const int ShotMs = 20;

    private const int KeyMs = 18, IdleMs = 25;

    private readonly int _bow, _sword, _bowMs, _swordMs;
    private readonly Func<bool> _shoots, _waits;
    private readonly object _gate;
    private readonly Action<int, bool> _key;
    private readonly Action<bool> _button;
    private readonly CancellationTokenSource _off = new();
    private readonly Thread _thread;
    private long _swaps;

    /// <summary>How many times the crossbow has come out.</summary>
    public long Swaps => Interlocked.Read(ref _swaps);

    /// <param name="shoots">Whether to click while it is out, or leave that to the player.</param>
    /// <param name="waits">While true nothing is pressed: Jinxy is in front, or a message is being typed.</param>
    /// <param name="gate">What the clicker holds for each click, so neither lands in the middle of the other.</param>
    public CrossbowSwitcher(int bow, int sword, int bowMs, int swordMs, Func<bool> shoots, Func<bool> waits, object gate,
        Action<int, bool> key, Action<bool> button)
    {
        (_bow, _sword, _bowMs, _swordMs) = (bow, sword, bowMs, swordMs);
        (_shoots, _waits, _gate, _key, _button) = (shoots, waits, gate, key, button);
        _thread = new Thread(Run) { IsBackground = true, Name = "Crossbow", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Returns once the sword is back in hand and nothing is held down.</summary>
    public void Dispose()
    {
        _off.Cancel();
        if (Thread.CurrentThread != _thread) _thread.Join(500);
    }

    private static long Ticks(double ms) => (long)(ms * Stopwatch.Frequency / 1000);

    private void Run()
    {
        long due = Stopwatch.GetTimestamp();
        try
        {
            while (!_off.IsCancellationRequested)
            {
                if (_waits())
                {
                    _off.Token.WaitHandle.WaitOne(IdleMs);
                    due = Stopwatch.GetTimestamp();
                    continue;
                }

                bool shoots = _shoots();
                double whole = _bowMs + (shoots ? ShotMs : 0) + _swordMs;
                long began = Swap(shoots);

                // A stall is let go of. Catching it up would be shots inside the cooldown.
                due = Math.Max(due + Ticks(whole), began + Ticks(whole - 5));
                PreciseWait.Until(due, exact: true, _off.Token);
            }
        }
        catch { /* Sending failed. The clicker and the app go on. */ }
    }

    /// <returns>When it began.</returns>
    private long Swap(bool shoots)
    {
        // Held from before the crossbow is out until after it is away, or the clicker
        // would shoot it a moment early and leave this shot to the cooldown.
        if (shoots) Monitor.Enter(_gate);
        bool clicking = false, bowKey = false;
        long began = Stopwatch.GetTimestamp();
        try
        {
            _key(_bow, true);
            bowKey = true;
            Interlocked.Increment(ref _swaps);

            PreciseWait.Until(began + Ticks(Math.Min(KeyMs, _bowMs)), true, _off.Token);
            _key(_bow, false);
            bowKey = false;
            if (!PreciseWait.Until(began + Ticks(_bowMs), true, _off.Token) || !shoots) return began;

            _button(true);
            clicking = true;
            // From the press itself, so one that was a moment late is still held for long enough.
            PreciseWait.Until(Stopwatch.GetTimestamp() + Ticks(ShotMs), true, _off.Token);
            return began;
        }
        finally
        {
            // Whatever ended it: nothing left down, and never left holding the crossbow.
            if (clicking) _button(false);
            if (bowKey) _key(_bow, false);
            _key(_sword, true);
            if (shoots) Monitor.Exit(_gate);
            Thread.Sleep(KeyMs);
            _key(_sword, false);
        }
    }
}
