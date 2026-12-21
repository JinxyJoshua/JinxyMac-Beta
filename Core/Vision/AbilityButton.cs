using System;
using System.Threading;

namespace JinxyMac.Core;

public enum ButtonState
{
    /// <summary>Not on screen: another kit, or a menu over it.</summary>
    Missing,
    /// <summary>There, but cooling down or waiting for kills.</summary>
    Waiting,
    Ready
}

/// <summary>What the next press would spend, for Void Knight.</summary>
public enum VoidFuel { Iron, Emerald }

public readonly record struct ButtonLook(ButtonState Button, VoidFuel Fuel = VoidFuel.Iron, char? Key = null);

/// <summary>The kits whose ability is a button rather than a prompt.</summary>
public enum ButtonKit
{
    /// <summary>Pink when he can be fed, with iron or an emerald over a violet pool.</summary>
    VoidKnight,
    /// <summary>Gold when somebody near has frost on them, with blue crystals.</summary>
    Freiya
}

/// <summary>Reads a kit's ability button, which lights up when the ability can be used.</summary>
/// <remarks>
/// It is a round button with a small black badge at its lower left saying which key
/// it is on. Unlit it goes dark, with a countdown while it cools down. The colour it
/// lights up in and the picture on it are what tell one kit's from another's.
/// </remarks>
public sealed class AbilityButtonReader
{
    private const int Radius = 26, BadgeRadius = 9, BadgeX = -19, BadgeY = 20;

    private readonly KeyLetters _letters;
    private readonly ButtonKit _kit;
    private (int X, int Y)? _last;

    /// <summary>The middle of the button, once it has been seen lit.</summary>
    internal (int X, int Y)? Found => _last;

    public AbilityButtonReader(KeyLetters letters, ButtonKit kit)
    {
        _letters = letters;
        _kit = kit;
    }

    private bool Lit(int r, int g, int b) => _kit == ButtonKit.VoidKnight
        ? r > g + 40 && b > g + 40
        : r > 170 && g > 125 && r > g + 15 && g > b + 30;

    /// <param name="p">Blue, green, red and a spare byte for each pixel.</param>
    public ButtonLook Read(byte[] p, int width, int height)
    {
        var picture = new Picture(p, width, height);

        // It does not move about, so where it was is nearly always where it is. Only
        // somewhere it has been lit counts: plenty of dark things pass for it unlit.
        if (_last is { } known && ReadAt(picture, known.X, known.Y, out _) is { } same) return same;

        for (int y = Radius; y < height - BadgeY - BadgeRadius; y += 2)
            for (int x = Radius - BadgeX; x < width - Radius; x += 2)
            {
                // Three spots on the rim first, which rules out nearly everywhere for next to nothing.
                if (!LitAt(x, y - 20) || !LitAt(x + 20, y) || !LitAt(x + 14, y - 14)) continue;
                if (!picture.IsBadge(x + BadgeX, y + BadgeY)) continue;

                // The middle of it, not just somewhere on it: this spot is used from now on.
                ButtonLook? best = null;
                double bestLit = 0;
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++)
                        if (ReadAt(picture, x + dx, y + dy, out double lit) is { Button: ButtonState.Ready } found && lit > bestLit)
                        {
                            (best, bestLit) = (found, lit);
                            _last = (x + dx, y + dy);
                        }
                if (best is { } sure) return sure;
            }
        return new ButtonLook(ButtonState.Missing);

        bool LitAt(int x, int y)
        {
            (int r, int g, int b) = picture.At(x, y);
            return Lit(r, g, b);
        }
    }

    /// <param name="lit">How much of it is lit, and how well the badge sits where it should.</param>
    private ButtonLook? ReadAt(Picture p, int cx, int cy, out double lit)
    {
        lit = 0;
        if (cx < Radius - BadgeX || cy < Radius || cx >= p.Width - Radius || cy >= p.Height - BadgeY - BadgeRadius) return null;
        if (!p.IsBadge(cx + BadgeX, cy + BadgeY)) return null;

        int lights = 0, rim = 0, pool = 0, green = 0, crystal = 0;
        for (int dy = -Radius; dy <= Radius; dy++)
            for (int dx = -Radius; dx <= Radius; dx++)
            {
                int far = dx * dx + dy * dy;
                if (far > Radius * Radius) continue;
                (int r, int g, int b) = p.At(cx + dx, cy + dy);

                // Its edge is plain, with the picture kept to the middle and the badge to one corner.
                if (far >= 17 * 17 && !(dx < -4 && dy > 4))
                {
                    rim++;
                    if (Lit(r, g, b)) lights++;
                }
                if (Math.Abs(dx) <= 14 && dy is >= 4 and <= 16 && b > 95 && b > r + 35 && b > g + 50) pool++;
                if (Math.Abs(dx) <= 14 && dy is >= -16 and <= 8 && g > r + 40 && g > b + 8) green++;
                if (Math.Abs(dx) <= 14 && Math.Abs(dy) <= 14 && b > 170 && b > r + 60) crystal++;
            }

        lit = (double)lights / rim + p.BlackShare(cx + BadgeX, cy + BadgeY);
        bool ready = lights > rim * 0.7;
        if (ready && (_kit == ButtonKit.VoidKnight ? pool < 25 : crystal < 60)) return null;

        return new ButtonLook(ready ? ButtonState.Ready : ButtonState.Waiting,
            green > 25 ? VoidFuel.Emerald : VoidFuel.Iron,
            ready ? _letters.Read(p.Badge(cx + BadgeX, cy + BadgeY)) : null);
    }

    private readonly record struct Picture(byte[] Pixels, int Width, int Height)
    {
        public (int R, int G, int B) At(int x, int y)
        {
            int at = (y * Width + x) * 4;
            return (Pixels[at + 2], Pixels[at + 1], Pixels[at]);
        }

        public double BlackShare(int cx, int cy)
        {
            int black = 0, all = 0;
            for (int dy = -BadgeRadius; dy <= BadgeRadius; dy++)
                for (int dx = -BadgeRadius; dx <= BadgeRadius; dx++)
                    if (dx * dx + dy * dy <= BadgeRadius * BadgeRadius)
                    {
                        all++;
                        if (Black(cx + dx, cy + dy)) black++;
                    }
            return (double)black / all;
        }

        /// <summary>A black disc with something white written on it.</summary>
        public bool IsBadge(int cx, int cy)
        {
            // Four points first, which rules out nearly everywhere for next to nothing.
            // A letter can reach out to one of them, and a wide one such as M to both sides.
            bool up = Black(cx, cy - 7), down = Black(cx, cy + 7);
            if (!(up && down) && !((up || down) && Black(cx - 7, cy) && Black(cx + 7, cy))) return false;

            int black = 0, white = 0, all = 0;
            for (int dy = -BadgeRadius; dy <= BadgeRadius; dy++)
                for (int dx = -BadgeRadius; dx <= BadgeRadius; dx++)
                {
                    if (dx * dx + dy * dy > BadgeRadius * BadgeRadius) continue;
                    all++;
                    if (Black(cx + dx, cy + dy)) black++;
                    else if (White(cx + dx, cy + dy) > 170) white++;
                }
            return black > all * 0.45 && white is >= 4 and <= 130;
        }

        public GrayImage Badge(int cx, int cy)
        {
            const int side = BadgeRadius * 2 + 1;
            var gray = new byte[side * side];
            for (int dy = -BadgeRadius; dy <= BadgeRadius; dy++)
                for (int dx = -BadgeRadius; dx <= BadgeRadius; dx++)
                    if (dx * dx + dy * dy <= BadgeRadius * BadgeRadius)
                        gray[(dy + BadgeRadius) * side + dx + BadgeRadius] = (byte)Math.Max(0, White(cx + dx, cy + dy) - 40);
            return new GrayImage(side, side, gray);
        }

        private int White(int x, int y)
        {
            (int r, int g, int b) = At(x, y);
            return Math.Min(r, Math.Min(g, b));
        }

        private bool Black(int x, int y)
        {
            (int r, int g, int b) = At(x, y);
            int most = Math.Max(r, Math.Max(g, b));
            return most < 70 && most - Math.Min(r, Math.Min(g, b)) < 14;
        }
    }
}

/// <summary>Reads a kit's button whatever size the game draws it on this screen.</summary>
public sealed class AnySizeButton
{
    public const double SizeStep = 1.1;

    private const int OthersUntilSure = 4, OthersEvery = 8;

    private readonly Func<AbilityButtonReader> _new;
    private AbilityButtonReader _reader;
    private (double, int, int) _readerFor;
    private byte[]? _fitted;
    private int _looks;

    public SizeFinder Size { get; }

    /// <param name="size">Shared by all of them, as they are all drawn alike.</param>
    public AnySizeButton(KeyLetters letters, ButtonKit kit, SizeFinder size)
    {
        Size = size;
        _new = () => new AbilityButtonReader(letters, kit);
        _reader = _new();
    }

    /// <summary>What size to allow for in where to look. Anything, until it is known.</summary>
    public double LookAsFarAs => Size.Sure ? Size.Size * 1.1 : 2.5;

    public ButtonLook Read(byte[] game, int width, int height)
    {
        double now = Size.Size;
        // Where the button was is measured in the old size, and from the corner of the old picture.
        if (_readerFor != (now, width, height)) (_reader, _readerFor) = (_new(), (now, width, height));

        ButtonLook look = ReadAt(_reader, game, width, height, now);
        if (look.Button == ButtonState.Ready && !Size.Sure) Settle(game, width, height, now);
        if (look.Button != ButtonState.Missing || (Size.Sure && ++_looks % OthersEvery != 0)) return look;

        foreach (double size in Size.Others(Size.Sure ? 1 : OthersUntilSure))
            if (ReadAt(_new(), game, width, height, size).Button == ButtonState.Ready && Settle(game, width, height, size)) break;
        return look;   // the next look is at the new size
    }

    /// <summary>In every recording it was still recognised this far above the right size, and no further.</summary>
    private const double LastAbove = 1.16;

    /// <summary>
    /// It is recognised over a range of sizes, and the top of that is where it is sharp,
    /// so the size is worked out from there. One that is only just recognised, at a
    /// size or two, is something else.
    /// </summary>
    private bool Settle(byte[] game, int width, int height, double size)
    {
        (double Last, int Good) Until(double step)
        {
            (double last, int good) = (size, 0);
            double s = size;
            for (int missed = 0; missed < 2 && s is > 0.4 and < 4;)
            {
                if (ReadAt(_new(), game, width, height, s *= step).Button == ButtonState.Ready) (last, good, missed) = (s, good + 1, 0);
                else missed++;
            }
            return (last, good);
        }

        (double most, int above) = Until(1.03);
        (_, int below) = Until(1 / 1.03);
        if (below + above < 3) return false;

        Size.Found(most / LastAbove);
        return true;
    }

    private ButtonLook ReadAt(AbilityButtonReader reader, byte[] game, int width, int height, double size)
    {
        if (Math.Abs(size - 1) < 0.005) return reader.Read(game, width, height);

        (byte[] pixels, int w, int h) = Resizer.Resize(game, width, height, 4, 1 / size, _fitted);
        _fitted = pixels;
        return reader.Read(pixels, w, h);
    }
}

/// <summary>Presses a kit's key whenever its button is lit, for as long as it does anything.</summary>
public sealed class ButtonPresser : IDisposable
{
    public const int TapMs = 45;

    /// <summary>A press that worked turns the button dark within this. Generous, for a slow connection.</summary>
    public const int WorkedWithinMs = 500;

    /// <summary>The button stays lit when there is nothing left to spend, so it waits before asking again.</summary>
    public const int TryAgainMs = 2000;

    private const int RestMs = 25, LongRestMs = 250;

    private readonly Func<ButtonLook?> _look;
    private readonly Action<int, bool> _key;
    private readonly Func<bool> _typing;
    private readonly Thread _thread;
    private readonly CancellationTokenSource _off = new();
    private volatile bool _iron = true, _emerald = true, _sees, _pressing;
    private volatile int _fallback, _readKey;

    public bool FeedIron { get => _iron; set => _iron = value; }
    public bool FeedEmerald { get => _emerald; set => _emerald = value; }

    /// <summary>The key to press when the badge cannot be read.</summary>
    public int FallbackKey { get => _fallback; set => _fallback = value; }

    /// <summary>The key on the badge, or null until it has been read.</summary>
    public char? ReadKey => _readKey == 0 ? null : (char)_readKey;
    public bool SeesGame => _sees;
    public bool IsPressing => _pressing;

    /// <param name="look">The button as it is now, or null when the game is not in front.</param>
    /// <param name="typing">Whether the player is writing in chat, where a press would only be a letter.</param>
    public ButtonPresser(Func<ButtonLook?> look, Action<int, bool> key, Func<bool> typing, int fallbackKey,
        bool iron = true, bool emerald = true)
    {
        // Before it starts, or the first look could spend what it was told not to.
        (_iron, _emerald) = (iron, emerald);
        _look = look;
        _key = key;
        _typing = typing;
        _fallback = fallbackKey;
        _thread = new Thread(Run) { IsBackground = true, Name = "ButtonPresser" };
        _thread.Start();
    }

    public void Dispose()
    {
        _off.Cancel();
        if (Thread.CurrentThread != _thread) _thread.Join(1000);
    }

    private bool Rest(int ms) => _off.Token.WaitHandle.WaitOne(ms);

    private void Run()
    {
        while (!_off.IsCancellationRequested)
        {
            ButtonLook? now = null;
            bool typing = true;
            try
            {
                typing = _typing();
                now = _look();
            }
            catch { /* A failed look is a missed look. The next one is moments away. */ }

            _sees = now != null;
            if (now?.Key is { } read) _readKey = read;

            if (!typing && now is { Button: ButtonState.Ready } ready && (ready.Fuel == VoidFuel.Iron ? _iron : _emerald))
            {
                _pressing = true;
                Tap(_readKey != 0 ? _readKey : _fallback);
                if (!Worked())
                {
                    // Moved to a key it cannot read, perhaps. The one on the card is the better guess then.
                    if (ready.Key == null) _readKey = 0;
                    _pressing = false;
                    if (Rest(TryAgainMs)) return;
                }
                continue;
            }

            _pressing = false;
            if (Rest(now is null or { Button: ButtonState.Missing } ? LongRestMs : RestMs)) return;
        }
    }

    private void Tap(int key)
    {
        _key(key, true);
        try { Rest(TapMs); }
        finally { _key(key, false); }
    }

    private bool Worked()
    {
        long until = Environment.TickCount64 + WorkedWithinMs;
        while (Environment.TickCount64 < until)
        {
            try { if (_look() is { Button: not ButtonState.Ready }) return true; }
            catch { /* As above. */ }
            if (Rest(RestMs)) return true;
        }
        return false;
    }
}

/// <summary>Keeps watch for chat being opened, for as long as any kit is on.</summary>
/// <remarks>
/// On a thread of its own. Whatever presses for a kit can be resting or busy for
/// seconds, and a tap of the slash is over in a fraction of one.
/// </remarks>
public sealed class ChatWatch : IDisposable
{
    private const int LookEveryMs = 10;

    private readonly CancellationTokenSource _off = new();
    private readonly Thread _thread;
    private volatile bool _open;

    public bool IsOpen => _open;

    /// <param name="slash">Whether the key that opens chat is down, with the game in front.</param>
    /// <param name="leave">Whether anything that closes it is.</param>
    public ChatWatch(Func<bool> slash, Func<bool> leave)
    {
        _thread = new Thread(() =>
        {
            var chat = new ChatGuard();
            do { _open = chat.Step(slash(), leave(), Environment.TickCount64); }
            while (!_off.Token.WaitHandle.WaitOne(LookEveryMs));
        })
        { IsBackground = true, Name = "ChatWatch", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Dispose()
    {
        _off.Cancel();
        if (Thread.CurrentThread != _thread) _thread.Join(500);
    }
}

/// <summary>Works out whether the player is writing in chat, from the keys that open and close it.</summary>
public sealed class ChatGuard
{
    /// <summary>Chat can be left in ways that are not seen, so it is not waited on for ever.</summary>
    public const long LongestMs = 20000;

    private long _openedAt = -1;

    public bool Step(bool slashDown, bool leaveDown, long nowMs)
    {
        if (slashDown) _openedAt = nowMs;
        else if (leaveDown || (_openedAt >= 0 && nowMs - _openedAt > LongestMs)) _openedAt = -1;
        return _openedAt >= 0;
    }
}
