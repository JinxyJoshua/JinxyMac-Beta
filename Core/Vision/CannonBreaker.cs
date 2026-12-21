using System;
using System.Diagnostics;
using System.Threading;

namespace JinxyMac.Core;

/// <summary>
/// Works out when a held key has launched the player, from the key alone.
/// </summary>
/// <remarks>
/// Launching takes a hold of 0.4 seconds, measured from recordings of it, and it
/// goes off at the end of that hold whether or not the key comes up then. Timing
/// the key is far closer than watching the screen for it, which is always a look
/// or two behind, and by then the cannon is out of reach.
/// </remarks>
public sealed class LaunchTimer
{
    public const int HoldMs = 400;

    private long _downAt = -1;
    private bool _launched, _done;

    /// <summary>When the key now being held went down, or -1.</summary>
    public long DownAt => _downAt;

    /// <returns>True once for each launch, when it is time to click.</returns>
    public bool Step(bool keyDown, long nowMs, int afterMs)
    {
        if (_downAt < 0)
        {
            if (keyDown) (_downAt, _launched, _done) = (nowMs, false, false);
            return false;
        }

        long held = nowMs - _downAt;
        if (held >= HoldMs) _launched = true;

        // Let go too soon, so the ring never filled and nothing happened.
        if (!keyDown && (!_launched || _done))
        {
            _downAt = -1;
            return false;
        }

        if (_done || !_launched || held < HoldMs + afterMs) return false;

        _done = true;
        return true;
    }
}

/// <summary>
/// Breaks Pirate Davey's cannon as he leaves it: the player holds the launch key,
/// and this does the click that has to come right after.
/// </summary>
/// <remarks>
/// Ordinary left clicks, sent wherever the player is aiming. Only when the launch
/// prompt was on screen as the key went down, so the same key used for anything
/// else, or typed in chat, does nothing.
/// </remarks>
public sealed class CannonBreaker : IDisposable
{
    /// <summary>
    /// Late enough to be sure of having left. A click before the launch breaks the
    /// cannon with the player still standing at it, which is worse than a miss.
    /// </summary>
    /// <remarks>
    /// It was 50, which left hardly any time before the cannon was out of reach. The key
    /// is seen and the launch goes off up to a frame late each, so much under 30 is a gamble.
    /// </remarks>
    public const int NormalAfterMs = 30, LongestAfterMs = 300;
    public const int NormalClicks = 1, MostClicks = 5;

    private const int PressMs = 30, GapMs = 45;

    /// <summary>The prompt's words fade as the hold begins, so it counts as there for a little while.</summary>
    private const int SeenWithinMs = 700;

    private readonly Func<bool> _keyDown;
    private readonly Func<long> _promptSeenAt;
    private readonly Action<bool> _button;
    private readonly Thread _thread;
    private readonly CancellationTokenSource _off = new();

    private int _afterMs = NormalAfterMs, _clicks = NormalClicks;

    /// <summary>How long after the launch to click.</summary>
    public int AfterMs { get => Volatile.Read(ref _afterMs); set => Volatile.Write(ref _afterMs, Math.Clamp(value, 0, LongestAfterMs)); }
    public int Clicks { get => Volatile.Read(ref _clicks); set => Volatile.Write(ref _clicks, Math.Clamp(value, 1, MostClicks)); }

    /// <param name="keyDown">Whether the launch key is being held.</param>
    /// <param name="promptSeenAt">When the launch prompt was last on screen, in TickCount64 time.</param>
    /// <param name="button">Puts the left button down (true) or up.</param>
    public CannonBreaker(Func<bool> keyDown, Func<long> promptSeenAt, Action<bool> button)
    {
        _keyDown = keyDown;
        _promptSeenAt = promptSeenAt;
        _button = button;
        _thread = new Thread(Run) { IsBackground = true, Name = "CannonBreaker", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Dispose()
    {
        _off.Cancel();
        if (Thread.CurrentThread != _thread) _thread.Join(500);
    }

    private void Run()
    {
        var launch = new LaunchTimer();

        while (!_off.IsCancellationRequested)
        {
            long downAt = launch.DownAt;
            if (launch.Step(_keyDown(), Environment.TickCount64, AfterMs) && _promptSeenAt() >= downAt - SeenWithinMs)
                Click(Clicks);

            // Closely while a launch is being timed, and barely at all otherwise.
            if (launch.DownAt < 0) _off.Token.WaitHandle.WaitOne(5);
            else PreciseWait.Until(Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500, false, _off.Token);
        }
    }

    private void Click(int times)
    {
        for (int i = 0; i < times && !_off.IsCancellationRequested; i++)
        {
            if (i > 0 && _off.Token.WaitHandle.WaitOne(GapMs)) return;

            _button(true);
            try { _off.Token.WaitHandle.WaitOne(PressMs); }
            finally { _button(false); }
        }
    }
}
