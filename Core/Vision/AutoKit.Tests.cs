using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Xunit;

namespace JinxyMac.Core.Tests;

public class AutoKitTests
{
    /// <summary>A busy, uneven scene, which is what a game looks like to a matcher.</summary>
    private static GrayImage Scene(int seed, int w = 640, int h = 400)
    {
        var rng = new Random(seed);
        var p = new byte[w * h];
        double a = rng.NextDouble() * 6, b = rng.NextDouble() * 6;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                p[y * w + x] = (byte)Math.Clamp(
                    120 + 50 * Math.Sin(x / 31.0 + a) + 40 * Math.Cos(y / 23.0 + b) + rng.Next(-12, 13), 0, 255);
        return new GrayImage(w, h, p);
    }

    /// <summary>A dark box with light strokes, like a key prompt. See-through, so the scene shows in it.</summary>
    private static GrayImage WithPrompt(GrayImage scene, int left, int top, int look = 1, double solid = 0.8)
    {
        var p = (byte[])scene.Pixels.Clone();
        var rng = new Random(look);
        var strokes = Enumerable.Range(0, 14).Select(_ => (X: rng.Next(6, 108), Y: rng.Next(5, 24), W: rng.Next(3, 10), H: rng.Next(3, 12))).ToList();
        for (int y = 0; y < 36; y++)
            for (int x = 0; x < 120; x++)
            {
                int at = (top + y) * scene.Width + left + x;
                bool ink = strokes.Any(s => x >= s.X && x < s.X + s.W && y >= s.Y && y < s.Y + s.H);
                p[at] = (byte)(p[at] * (1 - solid) + (ink ? 240 : 25) * solid);
            }
        return new GrayImage(scene.Width, scene.Height, p);
    }

    private static PromptPicture Taught(int look = 1) =>
        new(WithPrompt(Scene(1), 200, 150, look).Crop(200, 150, 120, 36));

    [Theory]
    [InlineData(33, 41)]
    [InlineData(301, 222)]
    [InlineData(518, 361)]
    public void FindsThePromptAnywhereOverADifferentBackground(int x, int y)
    {
        PromptMatch m = Taught().FindIn(WithPrompt(Scene(99), x, y));

        Assert.True(m.Score >= PromptPicture.GoodMatch, $"scored {m.Score:0.00}");
        Assert.InRange(m.X, x - 1, x + 1);
        Assert.InRange(m.Y, y - 1, y + 1);
    }

    /// <summary>A wrong press in a fight is worse than a late one.</summary>
    [Fact]
    public void AnEmptySceneOrAnotherPromptIsNotAMatch()
    {
        PromptPicture taught = Taught();

        for (int seed = 10; seed < 20; seed++)
        {
            Assert.True(taught.FindIn(Scene(seed)).Score < PromptPicture.GoodMatch);
            Assert.True(taught.FindIn(WithPrompt(Scene(seed), 250, 180, look: seed)).Score < PromptPicture.GoodMatch);
        }
    }

    /// <summary>A prompt with the same key as another, a word beside it, and a name under that.</summary>
    private static GrayImage WithWords(GrayImage scene, int left, int top, int word, int name)
    {
        var p = (byte[])scene.Pixels.Clone();
        void Fill(int x, int y, int w, int h, byte shade)
        {
            for (int dy = 0; dy < h; dy++)
                for (int dx = 0; dx < w; dx++) p[(top + y + dy) * scene.Width + left + x + dx] = shade;
        }
        void Write(int seed, int x, int y, byte shade)
        {
            var rng = new Random(seed);
            for (int letter = 0; letter < 8; letter++)
            {
                Fill(x + letter * 6, y + rng.Next(0, 4), 2, rng.Next(5, 10), shade);
                Fill(x + letter * 6, y + rng.Next(0, 10), 4, 2, shade);
            }
        }

        Fill(0, 0, 180, 60, 25);
        Fill(16, 14, 28, 30, 250);
        Fill(19, 17, 22, 24, 90);
        Fill(28, 24, 3, 10, 250);
        Write(word, 66, 14, 150);
        Write(name, 66, 36, 240);
        return new GrayImage(scene.Width, scene.Height, p);
    }

    /// <summary>
    /// The shop has the same key in the same place as Evelynn's blink, and her
    /// second line may say anybody's name. Only her word settles it.
    /// </summary>
    [Fact]
    public void OnlyItsWordDecidesWhoseverNameIsUnderIt()
    {
        var blink = new PromptPicture(
            WithWords(Scene(1), 200, 150, word: 1, name: 2).Crop(200, 150, 180, 60), new WordBox(64, 12, 52, 18));

        for (int seed = 10; seed < 18; seed++)
        {
            double mine = blink.FindIn(WithWords(Scene(seed), 251, 187, word: 1, name: seed)).Score;
            double shop = blink.FindIn(WithWords(Scene(seed), 251, 187, word: seed, name: 2)).Score;
            Assert.True(mine >= PromptPicture.GoodMatch, $"name {seed} scored {mine:0.00}");
            Assert.True(shop < PromptPicture.GoodMatch, $"word {seed} scored {shop:0.00}");
        }
    }

    [Fact]
    public void ThePromptToLeaveAloneIsFoundWhereItIsWhenOnlyLookingNearby()
    {
        var shop = new PromptPicture(WithWords(Scene(1), 200, 150, word: 3, name: 4).Crop(200, 150, 180, 60));
        foreach ((int x, int y) in new[] { (0, 0), (251, 187), (460, 340) })
        {
            GrayImage scene = WithWords(Scene(12), x, y, word: 3, name: 4);
            var key = new PromptChoice.Found(new PromptMatch(0.99, x + 10, y + 8), 40, 40);

            PromptChoice.Found found = Assert.Single(AutoKitWatcher.FindAround(scene, key, new[] { shop }));
            Assert.Equal((x, y), (found.Match.X, found.Match.Y));
            Assert.Equal(new[] { false }, PromptChoice.Showing(new[] { key }, new[] { found }));
        }
    }

    [Fact]
    public void APictureWithNothingInItCannotBeTaught()
    {
        Assert.NotNull(PromptPicture.Problem(new GrayImage(100, 40, new byte[4000])));
        Assert.NotNull(PromptPicture.Problem(Scene(1).Crop(0, 0, 10, 8)));
        Assert.Null(PromptPicture.Problem(WithPrompt(Scene(1), 200, 150).Crop(200, 150, 120, 36)));
    }

    /// <summary>Holding it the whole time came out as mashing the key in a fight.</summary>
    [Fact]
    public void TapsOnceForEachTimeThePromptShowsUp()
    {
        var press = new PromptPress();

        Assert.Equal(KeyMove.Tap, press.Look(true, 0));
        Assert.Equal(KeyMove.None, press.Look(true, 100));
        Assert.Equal(KeyMove.None, press.Look(false, 200));   // a missed look or two is not gone
        Assert.Equal(KeyMove.None, press.Look(false, 250));
        Assert.Equal(KeyMove.None, press.Look(true, 300));
        Assert.True(press.IsBusy);

        for (int i = 0; i < 3; i++) Assert.Equal(KeyMove.None, press.Look(false, 400 + i * 50));
        Assert.False(press.IsBusy);
        Assert.Equal(KeyMove.Tap, press.Look(true, 600));
    }

    [Fact]
    public void APromptThatWantsHoldingIsHeldOnceAndNeverForever()
    {
        var press = new PromptPress();
        press.Look(true, 0);

        long held = PromptPress.HoldAfterMs, done = held + PromptPress.LongestHoldMs;
        Assert.Equal(KeyMove.Down, press.Look(true, held));
        Assert.True(press.IsDown);
        Assert.Equal(KeyMove.None, press.Look(true, held + 500));
        Assert.Equal(KeyMove.Up, press.Look(true, done));
        Assert.Equal(KeyMove.None, press.Look(true, done + 100));
        Assert.Equal(KeyMove.None, press.Look(true, done + PromptPress.TryAgainMs));
        Assert.Equal(KeyMove.Tap, press.Look(true, done + PromptPress.TryAgainMs + 1));
    }

    /// <summary>The words go as soon as the ring starts to fill, and letting go then would dig nothing.</summary>
    [Fact]
    public void ARingIsHeldUntilItIsFullEvenThoughTheWordsGo()
    {
        var press = new PromptPress(holdMs: 1300);

        Assert.Equal(KeyMove.Down, press.Look(true, 0));
        for (int at = 100; at < 1300; at += 100) Assert.Equal(KeyMove.None, press.Look(false, at));
        Assert.True(press.IsDown);
        Assert.Equal(KeyMove.Up, press.Look(false, 1300));
        Assert.False(press.IsDown);

        // Still there, so it was not enough: once more. Gone, so ready for the next.
        Assert.Equal(KeyMove.None, press.Look(true, 1400));
        press.Look(true, 1300 + PromptPress.HoldAgainMs);
        Assert.Equal(KeyMove.Down, press.Look(true, 1900));
        Assert.Equal(KeyMove.Up, press.Look(false, 3300));
        for (int i = 0; i < 3; i++) Assert.Equal(KeyMove.None, press.Look(false, 3400 + i * 50));
        Assert.Equal(KeyMove.Down, press.Look(true, 3600));
    }

    /// <summary>Metal and stars both say Collect. Only how far down it is written tells them apart.</summary>
    [Fact]
    public void TheSameWordOnAnotherLineIsAnotherPrompt()
    {
        var first = new PromptPicture(
            WithWords(Scene(1), 200, 150, word: 5, name: 6).Crop(200, 150, 180, 60), new WordBox(64, 12, 52, 18));

        for (int seed = 20; seed < 26; seed++)
            Assert.True(first.FindIn(WithWords(Scene(seed), 251, 187, word: seed, name: 5)).Score < PromptPicture.GoodMatch);
    }

    [Fact]
    public void AHeldKeyIsLetGoWhenThePromptGoes()
    {
        var press = new PromptPress(looksUntilGone: 1);
        press.Look(true, 0);
        press.Look(true, PromptPress.HoldAfterMs);

        Assert.Equal(KeyMove.Up, press.Look(false, PromptPress.HoldAfterMs + 50));
        Assert.False(press.IsDown);
    }

    [Fact]
    public void TheWatcherPressesWhatItWasTaughtAndLetsGoWhenStopped()
    {
        var keys = new List<(int Key, bool Down)>();
        GrayImage now = Scene(5);
        using var pressed = new ManualResetEventSlim();

        var watcher = new AutoKitWatcher(() => Volatile.Read(ref now), (key, down) =>
        {
            lock (keys) keys.Add((key, down));
            if (down) pressed.Set();
        });
        watcher.Watch("Hannah", Taught(), 'F');

        Thread.Sleep(250);
        lock (keys) Assert.Empty(keys);

        Volatile.Write(ref now, WithPrompt(Scene(6), 260, 170));
        Assert.True(pressed.Wait(30_000), "the prompt was never pressed");

        watcher.Dispose();
        lock (keys) Assert.Equal(new[] { ((int)'F', true), ((int)'F', false) }, keys);
    }

    [Fact]
    public void NothingIsPressedWhileThePlayerIsTypingInChat()
    {
        var keys = new List<int>();
        bool typing = true;
        GrayImage now = WithPrompt(Scene(6), 260, 170);
        using var watcher = new AutoKitWatcher(_ => now, (key, down) => { if (down) lock (keys) keys.Add(key); },
            () => Volatile.Read(ref typing));
        watcher.Watch("tapped", Taught(), 'F');
        watcher.Watch("held", Taught(), 'G', holdMs: 200);

        Thread.Sleep(800);
        lock (keys) Assert.Empty(keys);

        // Still on screen once the message is sent, so it is pressed then.
        Volatile.Write(ref typing, false);
        for (int i = 0; i < 60; i++) { lock (keys) if (keys.Count > 0) break; Thread.Sleep(50); }
        lock (keys) Assert.NotEmpty(keys);
    }

    [Fact]
    public void EveryKitHasAKeyAndAPictureName()
    {
        Assert.Equal(9, AutoKits.All.Count);
        Assert.All(AutoKits.All, k => Assert.Equal(k.Key, AutoKits.ReadKey(k.Key.ToString())));
        Assert.Equal(9, AutoKits.All.Select(k => k.Name).Distinct().Count());
    }

    [Theory]
    [InlineData("f", 'F')]
    [InlineData(" 4 ", '4')]
    [InlineData("", null)]
    [InlineData("?", null)]
    public void OnlyLettersAndNumbersCanBeTheKey(string typed, char? want) => Assert.Equal(want, AutoKits.ReadKey(typed));

    /// <summary>One slow look used to be followed by a rest twice as long, missing the next prompt.</summary>
    [Fact]
    public void OneSlowLookDoesNotMakeItMissTheNextPrompt()
    {
        GrayImage prompt = WithPrompt(Scene(6), 260, 170), empty = Scene(7);
        long hiccupEnded = 0, pressedAt = 0;
        int looks = 0;
        using var pressed = new ManualResetEventSlim();

        using var watcher = new AutoKitWatcher(
            () =>
            {
                if (Interlocked.Increment(ref looks) != 3) return looks < 3 ? empty : prompt;
                Thread.Sleep(1500);
                Volatile.Write(ref hiccupEnded, Environment.TickCount64);
                return empty;
            },
            (_, down) => { if (down && !pressed.IsSet) { pressedAt = Environment.TickCount64; pressed.Set(); } });
        watcher.Watch("Hannah", Taught(), 'F');

        Assert.True(pressed.Wait(60_000), "the prompt was never pressed");
        Assert.InRange(pressedAt - hiccupEnded, 0, 1500);
    }

    // ---- telling prompts with the same letter apart ----

    private static PromptChoice.Found At(double score, int x, int width = 160) =>
        new(new PromptMatch(score, x, 100), width, 44);

    [Fact]
    public void TheItemShopIsNeverPressedHoweverMuchItLooksLikeTheKit()
    {
        // Somebody boxed only the letter, so the shop's letter matches perfectly.
        Assert.Equal(new[] { false }, PromptChoice.Showing(new[] { At(0.99, 300, width: 40) }, new[] { At(0.98, 290) }));
    }

    [Fact]
    public void AShopSomewhereElseOnTheScreenDoesNotGetInTheWay()
    {
        Assert.Equal(new[] { true }, PromptChoice.Showing(new[] { At(0.95, 300) }, new[] { At(0.99, 900) }));
        Assert.Equal(new[] { true }, PromptChoice.Showing(new[] { At(0.95, 300) }, new[] { At(0.66, 300) }));
    }

    [Fact]
    public void WithEveryKitOnOnlyTheOneShowingIsPressed()
    {
        Assert.Equal(new[] { false, true, false }, PromptChoice.Showing(
            new[] { At(0.82, 300), At(0.97, 305), At(0.4, 300) }, Array.Empty<PromptChoice.Found>()));
        Assert.Equal(new[] { true, false }, PromptChoice.Showing(
            new[] { At(0.9, 300), At(0.9, 300) }, Array.Empty<PromptChoice.Found>()));
    }

    [Theory]
    [InlineData(44, 44, true)]
    [InlineData(60, 44, true)]
    [InlineData(160, 44, false)]
    public void ABoxRoundOnlyTheLetterIsNoticed(int width, int height, bool justTheKey) =>
        Assert.Equal(justTheKey, PromptPicture.LooksLikeJustTheKey(width, height));

    [Fact]
    public void TheWatcherPressesTheRightKitAndIgnoresTheShop()
    {
        var keys = new List<int>();
        GrayImage now = Scene(5);
        using var watcher = new AutoKitWatcher(() => Volatile.Read(ref now), (key, down) => { if (down) lock (keys) keys.Add(key); });
        watcher.LeaveAlone(new[] { Taught(look: 9) });
        watcher.Watch("Hannah", Taught(look: 1), 'H');
        watcher.Watch("Evelynn", Taught(look: 2), 'E');
        watcher.Watch("Letter only", Taught(look: 9), 'S');   // taught so loosely it matches the shop

        Volatile.Write(ref now, WithPrompt(Scene(6), 200, 120, look: 9));
        Thread.Sleep(1200);
        lock (keys) Assert.Empty(keys);

        Volatile.Write(ref now, WithPrompt(Scene(7), 330, 200, look: 2));
        for (int i = 0; i < 60; i++) { lock (keys) if (keys.Count > 0) break; Thread.Sleep(50); }
        lock (keys) Assert.Equal(new[] { (int)'E' }, keys);
    }

    /// <summary>All eight on at once: the right one is still found, whichever it is.</summary>
    [Fact]
    public void WithEveryKitOnEachStillGetsItsTurn()
    {
        var keys = new List<int>();
        GrayImage now = Scene(5);
        using var watcher = new AutoKitWatcher(() => Volatile.Read(ref now), (key, down) => { if (down) lock (keys) keys.Add(key); });
        for (int i = 1; i <= 8; i++) watcher.Watch("kit " + i, Taught(look: i), '0' + i);
        watcher.LookFirstFor("kit 3");

        foreach (int kit in new[] { 8, 1, 3 })
        {
            lock (keys) keys.Clear();
            Volatile.Write(ref now, WithPrompt(Scene(40 + kit), 260, 170, look: kit));
            for (int i = 0; i < 100; i++) { lock (keys) if (keys.Count > 0) break; Thread.Sleep(50); }
            lock (keys) Assert.Equal(new[] { '0' + kit }, keys);

            Volatile.Write(ref now, Scene(5));
            for (int i = 0; i < 60 && watcher.IsPressing("kit " + kit); i++) Thread.Sleep(50);
            Assert.False(watcher.IsPressing("kit " + kit));
        }
    }

    /// <summary>A kit taught from only its letter matches everybody's prompts, and must not take them.</summary>
    [Fact]
    public void ThePictureWithTheWordsBeatsOneOfOnlyTheLetter()
    {
        Assert.Equal(new[] { false, true }, PromptChoice.Showing(
            new[] { At(1.0, 304, width: 34), At(0.95, 300) }, Array.Empty<PromptChoice.Found>()));
        Assert.Equal(new[] { true, false }, PromptChoice.Showing(
            new[] { At(0.95, 300), At(1.0, 304, width: 34) }, Array.Empty<PromptChoice.Found>()));
    }

    /// <summary>
    /// What really happened: the box took in a player, a name and a health bar
    /// behind the see-through prompt, and the same prompt scored 0.49 elsewhere.
    /// </summary>
    [Fact]
    public void ALooselyDrawnBoxStillFindsThePromptOverAnythingElse()
    {
        GrayImage busy = WithPrompt(WithPrompt(Scene(1), 190, 108, look: 77), 200, 150, solid: 0.7);
        var taught = new PromptPicture(busy.Crop(185, 128, 150, 76));

        for (int seed = 60; seed < 70; seed++)
        {
            double score = taught.FindIn(WithPrompt(Scene(seed), 330, 210, solid: 0.7)).Score;
            Assert.True(score >= PromptPicture.GoodMatch, $"background {seed} scored {score:0.00}");
            Assert.True(taught.FindIn(Scene(seed)).Score < PromptPicture.GoodMatch);
        }
    }


    /// <summary>Davey's prompt is this faint for part of the time, and a miss there meant the cannon was not broken.</summary>
    [Fact]
    public void OneThePlayerPressesForCanBeFainterThanOneThatIsPressedFor()
    {
        PromptChoice.Found At(double score, double needed) => new(new PromptMatch(score, 10, 10), 120, 36, needed);
        var none = Array.Empty<PromptChoice.Found>();

        Assert.True(PromptChoice.Showing(new[] { At(0.76, PromptPicture.GoodToWatch) }, none)[0]);
        Assert.False(PromptChoice.Showing(new[] { At(0.70, PromptPicture.GoodToWatch) }, none)[0]);
        Assert.False(PromptChoice.Showing(new[] { At(0.76, PromptPicture.GoodMatch) }, none)[0]);
    }
}
