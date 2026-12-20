using System.Diagnostics;
using JinxyMac.Engine;

namespace JinxyMac.Core;

/// <summary>Everything the click loop reads, as one snapshot.</summary>
/// <remarks>
/// A record passed by reference rather than fields the loop reaches for. UI
/// controls have thread affinity, and the loop must never touch them.
/// </remarks>
public sealed record ClickSettings(
    double Cps, double Duty, bool HitFix, bool Spin, ClickButton Button = ClickButton.Left,
    bool Pairs = false)
{
    public ClickTiming Timing => ClickTimings.Resolve(Cps, Duty, HitFix);

    /// <summary>
    /// The turn the loop actually sends: how many clicks together, and for how
    /// long each.
    /// </summary>
    /// <remarks>
    /// Asked here rather than worked out in the loop, so the readout on the page
    /// and the thread sending the clicks agree — the same reason
    /// <see cref="Timing"/> lives here. They disagreeing is the bug that let
    /// every setting above 20 CPS deliver the same thing with nothing saying so.
    /// </remarks>
    public ClickBurst Burst => ClickBurst.From(Timing, Pairs);
}

/// <summary>
/// The click loop.
/// </summary>
/// <remarks>
/// Carries across the two corrections that mattered most in the Windows app,
/// because both were found by measurement and neither is obvious:
///
/// A stall must not discard the clicks it cost. Resetting the schedule to now
/// after falling behind measured 27.1 clicks a second against a 32/sec setting;
/// allowing a bounded catch-up brought it to 31.0 with the same stalls.
///
/// The press and its release are one unit. Anything injected between them turns
/// the click into a drag, and a drag is not a click as far as a game is
/// concerned — with shake running, roughly half of every click was being lost
/// that way before the two were locked together.
/// </remarks>
public sealed class Clicker : IDisposable
{
    private readonly IClickEngine _engine;
    private readonly object _inputGate = new();

    private CancellationTokenSource? _cts;
    private Thread? _thread;
    private long _clicks;
    private volatile ClickSettings _settings = new(10, 0.5, HitFix: true, Spin: false);

    public Clicker(IClickEngine engine) => _engine = engine;

    public bool IsRunning => _cts is { IsCancellationRequested: false };

    /// <summary>Clicks actually delivered, which is not the same as the slider.</summary>
    public long ClickCount => Interlocked.Read(ref _clicks);

    /// <summary>Held while the button is down, so shake cannot split a click.</summary>
    public object InputGate => _inputGate;

    public void Apply(ClickSettings settings) => _settings = settings;

    public void Start()
    {
        if (IsRunning) return;

        // Join whatever thread the previous Stop() left running, before this
        // one exists. Its token was already cancelled by that Stop(), so it is
        // already on its way out: the longest it can still be doing real work
        // is one CoarseSleepSliceMs slice, or the 50 ms sleep taken when Cps is
        // below MinimumCps — both far under the bound below, so in practice
        // this does not wait at all. Doing the join here rather than in Stop()
        // keeps Stop() non-blocking for its caller (the UI/hotkey thread),
        // where a wait could otherwise run to the length of a held-down click
        // — up to ~1s at a low CPS and high duty cycle.
        //
        // This is also what actually closes the race described on the rescue
        // release in Loop's finally: with this join, a new thread cannot exist
        // until the old one — rescue release included — has already finished.
        _thread?.Join(JoinTimeoutMs);

        _cts = new CancellationTokenSource();
        CancellationToken token = _cts.Token;

        _thread = new Thread(() => Loop(token))
        {
            IsBackground = true,
            Name = "ClickEngine"
        };

        // Windows only. On the Mac the thread's QoS class does this job, set at
        // the top of Loop, and a priority set here can make macOS refuse it.
        if (MacScheduling.SetsWindowsThreadPriority) _thread.Priority = ThreadPriority.AboveNormal;

        _thread.Start();
    }

    public void Stop()
    {
        // Deliberately does not join: see Start(), which does.
        _cts?.Cancel();
        _cts = null;
    }

    private void Loop(CancellationToken token)
    {
        // On the performance cores, so a covered window does not cost clicks.
        // A no-op off macOS.
        MacScheduling.MakeCurrentThreadInteractive();

        // The button actually pressed, which is not necessarily the one
        // selected now. A release naming a different button leaves the pressed
        // one down across the whole desktop with nothing to release it.
        ClickButton? held = null;
        long freq = Stopwatch.Frequency;
        long deadline = Stopwatch.GetTimestamp();

        try
        {
            while (!token.IsCancellationRequested)
            {
                ClickSettings s = _settings;

                if (s.Cps < MinimumCps)
                {
                    Thread.Sleep(50);
                    deadline = Stopwatch.GetTimestamp();
                    continue;
                }

                // How many clicks go out together this turn, and for how long
                // each is held. Above about 125 a second there is no longer room
                // for a press and a gap that a game can both see, so they go out
                // in pairs and then threes — and the rest shrinks to match, so
                // the average stays exactly the rate that was asked for.
                ClickBurst burst = s.Burst;

                if (burst.Clicks < 1)
                {
                    Thread.Sleep(50);
                    deadline = Stopwatch.GetTimestamp();
                    continue;
                }

                // Bounded catch-up rather than a reset. The bound is what stops
                // a long stall becoming one long burst.
                long now = Stopwatch.GetTimestamp();
                long maxLag = (long)(burst.LengthMs * CatchUpPeriods * freq / 1000.0);
                if (deadline < now - maxLag) deadline = now - maxLag;

                bool cancelled = false;

                for (int i = 0; i < burst.Clicks && !cancelled; i++)
                {
                    lock (_inputGate)
                    {
                        ClickButton pressing = s.Button;

                        _engine.MouseDown(pressing);
                        held = pressing;
                        deadline += (long)(burst.HoldMs * freq / 1000.0);

                        cancelled = !WaitUntil(deadline, s.Spin, token);

                        if (!cancelled)
                        {
                            _engine.MouseUp(pressing);
                            held = null;
                            Interlocked.Increment(ref _clicks);
                        }
                    }
                }

                if (cancelled) break;

                // Outside the lock: the rest is when shake is free to move, and
                // at ordinary speeds it is most of the turn.
                deadline += (long)(burst.RestMs * freq / 1000.0);
                if (!WaitUntil(deadline, s.Spin, token)) break;
            }
        }
        catch
        {
            // A failure here must not leave the button held across the desktop.
        }
        finally
        {
            // The one that was pressed, whatever is selected now.
            //
            // This is not only a throw path. On an ordinary Stop(), the
            // token is observed cancelled between MouseDown and the gated
            // MouseUp above (WaitUntil returns false), so that MouseUp is
            // skipped, `held` stays set, and this is what actually releases
            // the button. Gated for the same reason the press-release pair
            // above is: Stop() does not join its thread (see Stop()), so
            // without this lock a fast restart's new thread could slip its
            // own gated MouseDown/MouseUp in between this thread dropping
            // the lock above and this release running — turning the click
            // into a drag, which is exactly what _inputGate exists to
            // prevent. Taking the same lock here serializes the two, and
            // Start()'s join (see Start()) means there is normally no new
            // thread racing this one at all.
            if (held is ClickButton stuck)
            {
                try
                {
                    lock (_inputGate) { _engine.MouseUp(stuck); }
                }
                catch
                {
                    // The release can still fail here — the same reason an
                    // earlier send may have thrown (Accessibility permission
                    // revoked mid-run) is often still true — and must not be
                    // allowed to take the process down with it.
                }
            }
        }
    }

    /// <summary>
    /// Waits until an absolute timestamp, so time spent sending input cannot
    /// compound into drift.
    /// </summary>
    /// <remarks>
    /// Both paths now go through <see cref="PreciseWait"/>, which sleeps on the
    /// system's own absolute-deadline timer and spins only the last fraction of
    /// a millisecond. What was here before leaned on <c>Thread.Sleep</c>, which
    /// comes back up to a couple of milliseconds late — most of the gap between
    /// one click and the next at any real speed, and the reason a rate set high
    /// arrived lower than it said.
    ///
    /// <para><paramref name="spin"/> (Ultra Accuracy) now only decides how much
    /// of the tail is spun rather than whether the wait is accurate at all. The
    /// slice that keeps a stop prompt during a long hold lives in PreciseWait
    /// now, so it applies to both.</para>
    /// </remarks>
    private static bool WaitUntil(long target, bool spin, CancellationToken token) =>
        PreciseWait.Until(target, exact: spin, token);

    public void Dispose() => Stop();

    /// <summary>Below this the slider means "armed but not clicking".</summary>
    public const double MinimumCps = 0.5;

    /// <summary>
    /// The building hotkey's fixed rate. Not adjustable by design: it is a
    /// specific slow, long press that places blocks reliably, and a slider next
    /// to it would only be a way to break it.
    /// </summary>
    public const double BuildCps = 35.0;

    /// <summary>Duty cycle for the building rate, as a fraction.</summary>
    public const double BuildDuty = 0.01;

    private const double CatchUpPeriods = 4.0;
    private const int CoarseSleepSliceMs = 20;

    /// <summary>
    /// Bound on Start()'s join of the outgoing thread. Generous: see Start()
    /// for why the real wait is normally nowhere near this.
    /// </summary>
    private const int JoinTimeoutMs = 500;
}
