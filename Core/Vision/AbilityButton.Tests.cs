using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace JinxyMac.Core.Tests;

public class AbilityButtonTests
{
    // Loaded through Avalonia rather than WPF, which does not exist here. The
    // fixtures are the same recordings the thresholds were tuned against.
    private static (byte[] Pixels, int Width, int Height) Colour(string name) =>
        TestPicture.Colour(name);

    private static KeyLetters Letters() => TestPicture.Letters();

    private static ButtonLook Read(AbilityButtonReader reader, string name)
    {
        (byte[] p, int w, int h) = Colour(name);
        return reader.Read(p, w, h);
    }

    /// <summary>Cut from a recording of the game, so these are what it really looks like.</summary>
    [Theory]
    [InlineData("void-iron-ready.png", VoidFuel.Iron)]
    [InlineData("void-iron-ready-number.png", VoidFuel.Iron)]
    [InlineData("void-emerald-ready.png", VoidFuel.Emerald)]
    public void ALitButtonIsReadyAndSaysWhatItSpends(string name, VoidFuel fuel)
    {
        ButtonLook look = Read(new AbilityButtonReader(Letters(), ButtonKit.VoidKnight), name);

        Assert.Equal(ButtonState.Ready, look.Button);
        Assert.Equal(fuel, look.Fuel);
        Assert.True(look.Key is null or 'R', $"read {look.Key}");
    }

    [Theory]
    [InlineData("void-cooling.png")]
    [InlineData("void-needs-kills.png")]
    [InlineData("void-emerald-needs-kills.png")]
    public void AnUnlitButtonIsNeverReady(string name)
    {
        Assert.Equal(ButtonState.Missing, Read(new AbilityButtonReader(Letters(), ButtonKit.VoidKnight), name).Button);   // never seen lit

        var reader = new AbilityButtonReader(Letters(), ButtonKit.VoidKnight);
        Read(reader, "void-iron-ready.png");
        Assert.Equal(ButtonState.Waiting, Read(reader, name).Button);
    }

    [Fact]
    public void TheKeyOnTheButtonIsRead() =>
        Assert.Equal('R', Read(new AbilityButtonReader(Letters(), ButtonKit.VoidKnight), "void-emerald-ready.png").Key);

    [Theory]
    [InlineData("freiya-ready.png")]
    [InlineData("freiya-ready-glow.png")]
    public void FreiyasButtonIsReadyWhenItIsGold(string name)
    {
        ButtonLook look = Read(new AbilityButtonReader(Letters(), ButtonKit.Freiya), name);

        Assert.Equal(ButtonState.Ready, look.Button);
        Assert.Equal('R', look.Key);
    }

    [Theory]
    [InlineData("freiya-cooling.png")]
    [InlineData("freiya-no-frost.png")]
    public void FreiyaIsNotPressedWhileCoolingDownOrWithNobodyFrosted(string name)
    {
        var reader = new AbilityButtonReader(Letters(), ButtonKit.Freiya);
        Read(reader, "freiya-ready.png");
        Assert.NotEqual(ButtonState.Ready, Read(reader, name).Button);
    }

    /// <summary>Both can be switched on at once, and only the one being played may press.</summary>
    [Fact]
    public void NeitherKitTakesTheOthersButton()
    {
        foreach (string name in new[] { "freiya-ready.png", "freiya-ready-glow.png" })
            Assert.Equal(ButtonState.Missing, Read(new AbilityButtonReader(Letters(), ButtonKit.VoidKnight), name).Button);
        foreach (string name in new[] { "void-iron-ready.png", "void-iron-ready-number.png", "void-emerald-ready.png" })
            Assert.Equal(ButtonState.Missing, Read(new AbilityButtonReader(Letters(), ButtonKit.Freiya), name).Button);
    }

    /// <summary>A wrong key would be pressed over and over, so not knowing is the better answer.</summary>
    [Fact]
    public void EveryLetterIsReadAsItselfOrNotAtAll()
    {
        KeyLetters letters = Letters();
        (byte[] p, int w, int h) = Colour("key-letters.png");
        var sheet = new GrayImage(w, h, Enumerable.Range(0, w * h).Select(i => p[i * 4]).ToArray());
        int read = 0;

        for (int i = 0; i < KeyLetters.All.Length; i++)
        {
            char? got = letters.Read(sheet.Crop(i * KeyLetters.CellWidth, 0, KeyLetters.CellWidth, KeyLetters.CellHeight));
            Assert.True(got == null || got == KeyLetters.All[i], $"{KeyLetters.All[i]} read as {got}");
            if (got != null) read++;
        }
        Assert.True(read >= 26, $"only {read} read");
    }

    /// <summary>
    /// Players move the ability to other keys. Every letter and number is put on the
    /// real buttons in place of the R, and has to be read as itself or not at all.
    /// </summary>
    [Theory]
    [InlineData("void-emerald-ready.png", ButtonKit.VoidKnight)]
    [InlineData("void-iron-ready.png", ButtonKit.VoidKnight)]
    [InlineData("freiya-ready.png", ButtonKit.Freiya)]
    public void OtherKeysAreReadOffTheRealButtons(string name, ButtonKit kit)
    {
        (byte[] sheet, int sheetWidth, int sheetHeight) = Colour("key-letters.png");
        var unread = new List<string>();
        KeyLetters letters = Letters();

        // The R on the real ones is 12 dots high, so each typeface is drawn at the size that makes its R that.
        double Size(int row)
        {
            int r = KeyLetters.All.IndexOf('R') * KeyLetters.CellWidth, top = row * KeyLetters.CellHeight;
            int high = Enumerable.Range(top, KeyLetters.CellHeight).Count(y => Enumerable.Range(r, KeyLetters.CellWidth).Any(x => sheet[(y * sheetWidth + x) * 4] > 90));
            return 12.0 / high;
        }
        double[] sizes = Enumerable.Range(0, sheetHeight / KeyLetters.CellHeight).Select(Size).ToArray();

        double Ink(int i, int row, double dx, double dy)
        {
            double cx = i * KeyLetters.CellWidth + 11.5 + dx, cy = row * KeyLetters.CellHeight + 9.5 + dy;
            int x0 = (int)Math.Floor(cx), y0 = (int)Math.Floor(cy);
            double fx = cx - x0, fy = cy - y0;
            double At(int x, int y) => x < i * KeyLetters.CellWidth || x >= (i + 1) * KeyLetters.CellWidth || y < 0 || y >= sheetHeight ? 0 : sheet[(y * sheetWidth + x) * 4];
            return At(x0, y0) * (1 - fx) * (1 - fy) + At(x0 + 1, y0) * fx * (1 - fy) + At(x0, y0 + 1) * (1 - fx) * fy + At(x0 + 1, y0 + 1) * fx * fy;
        }

        for (int row = 0; row < sheetHeight / KeyLetters.CellHeight; row++)
            for (int i = 0; i < KeyLetters.All.Length; i++)
            {
                double size = sizes[row];
                (byte[] p, int w, int h) = Colour(name);
                var reader = new AbilityButtonReader(letters, kit);
                reader.Read(p, w, h);
                (int x, int y) = reader.Found!.Value;
                (x, y) = (x - 19, y + 20);   // the badge

                // Wiped, then written on as small as the game writes it.
                for (int dy = -9; dy <= 9; dy++)
                    for (int dx = -9; dx <= 9; dx++)
                    {
                        if (dx * dx + dy * dy > 81) continue;
                        int at = ((y + dy) * w + x + dx) * 4;
                        p[at] = p[at + 1] = p[at + 2] = (byte)Math.Max(22, Ink(i, row, dx / size, dy / size));
                    }

                ButtonLook look = new AbilityButtonReader(letters, kit).Read(p, w, h);
                char want = KeyLetters.All[i];
                if (look.Button != ButtonState.Ready) unread.Add(want + "(vanished)");
                else if (look.Key is { } key && key != want) unread.Add($"{want}(as {key})");
                else if (look.Key == null) unread.Add(want.ToString());
            }

        // The rest look too much alike this small, or are too wide for the badge in one
        // of the typefaces. Those are left to the key on the card.
        Assert.DoesNotContain(unread, u => u.Contains("as "));
        Assert.DoesNotContain(unread, u => "AEFHKNPRTVXYZ349".Contains(u[0]));
    }

    [Fact]
    public void AKeyItCanNoLongerReadGivesWayToTheOneOnTheCard()
    {
        // Read as G once, then moved to a key that cannot be read, where G does nothing.
        bool wentOut = false;
        List<int> keys = Feed(pressed =>
        {
            if (pressed == 1 && !wentOut) { wentOut = true; return new ButtonLook(ButtonState.Waiting); }
            return new ButtonLook(ButtonState.Ready, VoidFuel.Iron, pressed == 0 ? 'G' : null);
        }, 3400);
        Assert.Equal(new int[] { 'G', 'G', 'Q' }, keys);
    }

    private static List<int> Feed(Func<int, ButtonLook?> look, int ms, bool iron = true, bool emerald = true, bool typing = false)
    {
        var keys = new List<int>();
        int pressed = 0;
        using (var feeder = new ButtonPresser(() => look(Volatile.Read(ref pressed)), (key, down) =>
        {
            if (!down) return;
            lock (keys) keys.Add(key);
            Interlocked.Increment(ref pressed);
        }, () => typing, 'Q', iron, emerald))
            Thread.Sleep(ms);
        return keys;
    }

    [Fact]
    public void ItPressesTheKeyOnTheButtonAndStopsWhenItGoesOut()
    {
        var asked = 0;
        List<int> keys = Feed(pressed =>
            pressed >= 3 ? new ButtonLook(ButtonState.Waiting)
            : pressed > 0 && asked++ % 2 == 0 ? new ButtonLook(ButtonState.Waiting)
            : new ButtonLook(ButtonState.Ready, VoidFuel.Iron, 'G'), 900);

        Assert.Equal(new int[] { 'G', 'G', 'G' }, keys);
    }

    [Fact]
    public void WithNothingLeftToFeedHimItDoesNotKeepMashing() =>
        Assert.Equal(new int[] { 'Q' }, Feed(_ => new ButtonLook(ButtonState.Ready), 1500));

    [Fact]
    public void ItLeavesAloneWhatItWasToldNotToSpend()
    {
        Assert.Empty(Feed(_ => new ButtonLook(ButtonState.Ready, VoidFuel.Emerald), 400, emerald: false));
        Assert.Empty(Feed(_ => new ButtonLook(ButtonState.Ready, VoidFuel.Iron), 400, iron: false));
    }

    [Fact]
    public void ItDoesNotTypeInChat() =>
        Assert.Empty(Feed(_ => new ButtonLook(ButtonState.Ready), 400, typing: true));

    /// <summary>A slash is down for a moment, and was missed while it waited to try a press again.</summary>
    [Fact]
    public void AQuickSlashIsNoticedWheneverItComes()
    {
        bool slash = false, leave = false;
        using var chat = new ChatWatch(() => Volatile.Read(ref slash), () => Volatile.Read(ref leave));
        Thread.Sleep(50);
        Assert.False(chat.IsOpen);

        Volatile.Write(ref slash, true);
        Thread.Sleep(60);
        Volatile.Write(ref slash, false);
        Thread.Sleep(100);
        Assert.True(chat.IsOpen);

        Volatile.Write(ref leave, true);
        Thread.Sleep(60);
        Volatile.Write(ref leave, false);
        Thread.Sleep(50);
        Assert.False(chat.IsOpen);
    }

    [Fact]
    public void ChatIsOpenFromTheSlashUntilItIsLeft()
    {
        var chat = new ChatGuard();
        Assert.False(chat.Step(false, false, 0));
        Assert.True(chat.Step(true, false, 100));
        Assert.True(chat.Step(false, false, 5000));
        Assert.False(chat.Step(false, true, 5100));
        Assert.True(chat.Step(true, false, 6000));
        Assert.False(chat.Step(false, false, 6001 + ChatGuard.LongestMs));
    }
}
