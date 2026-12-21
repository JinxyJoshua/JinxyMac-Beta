using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Intrinsics;
using System.Threading;
using System.Threading.Tasks;

namespace JinxyMac.Core;

/// <summary>One kit on the Auto Kit page.</summary>
public sealed record AutoKitInfo(
    string Name, string Role, string RoleGlyph, string Ability, char Key, string About, string Colour, int HoldMs = 0);

public static class AutoKits
{
    private const string Move = "\uE72A", Fight = "\uE945", Money = "\uE719", Help = "\uE734";

    /// <remarks>
    /// Each says only what watching for one prompt can do. Walking to a spot takes
    /// more than that, so it is left to the player and the card says so.
    /// </remarks>
    public static IReadOnlyList<AutoKitInfo> All { get; } = new AutoKitInfo[]
    {
        new("Pirate Davey", "MOVEMENT", Move, "BREAK ON LAUNCH", 'X',
            "You hold X to launch. The moment you go, it does the click that breaks the cannon.", "#D98A4B"),
        new("Hannah", "FIGHTER", Fight, "FINISHER", 'F',
            "Presses your key when Blood For Blood shows up.", "#D9606C"),
        new("Evelynn", "FIGHTER", Fight, "SOUL BLINK", 'F',
            "Blinks to a soul the moment its prompt shows. It leaves the item shop alone.", "#5B8DEF"),
        new("Grim Reaper", "FIGHTER", Fight, "REAP", 'F',
            "Takes a soul the moment its prompt shows. You cannot fight for 2.5 seconds while he does.", "#9AA0AE"),
        new("Beekeeper Beatrix", "ECONOMY", Money, "HIVE HUNT", 'F',
            "Catches a bee when its prompt shows. Have your net out.", "#E0B341", HoldMs: 250),
        new("Metal Detector", "ECONOMY", Money, "GOLD RUSH", 'F',
            "Holds your key to dig when Collect shows. Walking to the spot is up to you.", "#B9BEC9", HoldMs: 1300),
        new("Star Collector Stella", "SUPPORT", Help, "STAR SWEEP", 'F',
            "Grabs any star when its prompt shows.", "#A79BEA"),
        new("Void Knight", "FIGHTER", Fight, "VOID TITHE", 'R',
            "Feeds him whenever his button lights up, and reads the key off the button. This spends your iron and emeralds.", "#9466F0"),
        new("Freiya", "FIGHTER", Fight, "FROST EXPLOSION", 'R',
            "Sets off your frost the moment her button turns gold, which is when somebody near has frost on them. Reads the key off the button.", "#6FD3F5")
    };

    /// <summary>
    /// The one word that has to be right in a prompt it came with. Evelynn's other
    /// line may name whoever was hit, so it is not looked at.
    /// </summary>
    public static WordBox? WordToRead(string prompt) => prompt switch
    {
        "evelynn" => new WordBox(64, 12, 52, 18),                 // Teleport
        "grim-reaper" => new WordBox(64, 12, 64, 18),             // Consume
        "metal-detector" => new WordBox(64, 22, 58, 18),          // Collect, on its own
        "star-collector-stella" => new WordBox(64, 33, 58, 18),   // Collect, under the kind of star
        "beekeeper-beatrix" => new WordBox(64, 12, 62, 39),       // Bee, Pick Up
        _ => null
    };

    /// <summary>
    /// Open, which every shop says, and Item Shop. Either will do: the player's own
    /// health bar is often across one of them.
    /// </summary>
    public static IReadOnlyList<WordBox> ShopWords { get; } = new WordBox[] { new(64, 12, 34, 18), new(64, 33, 77, 18) };

    /// <summary>The key typed, or null if it is not a letter or a number.</summary>
    public static char? ReadKey(string? typed)
    {
        string key = (typed ?? "").Trim().ToUpperInvariant();
        return key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') ? key[0] : null;
    }
}

/// <summary>A picture as brightness only, which is all matching needs.</summary>
public sealed record GrayImage(int Width, int Height, byte[] Pixels)
{
    public GrayImage Crop(int left, int top, int width, int height)
    {
        var part = new byte[width * height];
        for (int y = 0; y < height; y++)
            Array.Copy(Pixels, (top + y) * Width + left, part, y * width, width);
        return new GrayImage(width, height, part);
    }

    /// <param name="into">A picture no longer wanted, to be drawn over.</param>
    public GrayImage Resize(double by, GrayImage? into = null)
    {
        (byte[] pixels, int w, int h) = Resizer.Resize(Pixels, Width, Height, 1, by, into?.Pixels);
        return new GrayImage(w, h, pixels);
    }

    /// <summary>Each block of pixels averaged into one.</summary>
    public GrayImage Shrink(int by)
    {
        int w = Width / by, h = Height / by;
        var small = new byte[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sum = 0;
                for (int dy = 0; dy < by; dy++)
                {
                    int row = (y * by + dy) * Width + x * by;
                    for (int dx = 0; dx < by; dx++) sum += Pixels[row + dx];
                }
                small[y * w + x] = (byte)(sum / (by * by));
            }
        return new GrayImage(w, h, small);
    }

    /// <summary>
    /// Only thin, bright marks: how far each pixel stands out from those around it.
    /// Walls, skies and big shapes go, and lettering stays, whatever is behind it.
    /// </summary>
    public GrayImage Lettering(int reach)
    {
        int w = Width, h = Height, stride = w + 1;
        int[] sums = ArrayPool<int>.Shared.Rent(stride * (h + 1));
        Array.Clear(sums, 0, stride);
        for (int y = 0; y < h; y++)
        {
            int row = 0;
            sums[(y + 1) * stride] = 0;
            for (int x = 0; x < w; x++)
            {
                row += Pixels[y * w + x];
                sums[(y + 1) * stride + x + 1] = sums[y * stride + x + 1] + row;
            }
        }

        var marks = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            int top = Math.Max(0, y - reach) * stride, bottom = Math.Min(h, y + reach + 1) * stride;
            int rows = (bottom - top) / stride;
            for (int x = 0; x < w; x++)
            {
                int left = Math.Max(0, x - reach), right = Math.Min(w, x + reach + 1);
                int around = (sums[bottom + right] - sums[top + right] - sums[bottom + left] + sums[top + left])
                             / (rows * (right - left));
                marks[y * w + x] = (byte)Math.Clamp((Pixels[y * w + x] - around) * 2, 0, 180);
            }
        }
        ArrayPool<int>.Shared.Return(sums);
        return new GrayImage(w, h, marks);
    }
}

public readonly record struct PromptMatch(double Score, int X, int Y);

/// <summary>Where a word is in a picture of a prompt, with the key to the left of it.</summary>
public readonly record struct WordBox(int X, int Y, int Width, int Height);

/// <summary>
/// A prompt to look for, and finding it again on the screen.
/// </summary>
/// <remarks>
/// Prompts are see-through, so most of what is in a picture of one is whatever
/// was behind it at the time: a player, a wall, somebody's health bar. Three
/// things keep that out of it. Only thin, bright marks are compared, which is
/// what lettering is. The picture is judged in pieces, and the worst of them are
/// forgiven as background. And a shrunken picture narrows it down to a few places
/// first, so only those are checked closely.
/// </remarks>
public sealed class PromptPicture
{
    /// <summary>1 is identical. Set high: a wrong press is worse than a missed one.</summary>
    public const double GoodMatch = 0.8;

    /// <summary>
    /// The same on a screen that draws them at another size. Being resized costs the
    /// real ones up to 0.05, and on recordings this let no wrong one through.
    /// </summary>
    public const double GoodMatchResized = 0.77;

    /// <summary>
    /// Enough for a prompt whose key the player presses. A mistake presses nothing, and
    /// Davey's comes to only 0.76 to 0.83 for part of the time it is up, which at 175%
    /// was mostly just short. Without him on screen nothing came to more than 0.70.
    /// </summary>
    public const double GoodToWatch = 0.72;

    public const int NarrowestPx = 24, ShortestPx = 14, WidestPx = 600, TallestPx = 300;

    private const int Shrunk = 4, PlacesToCheck = 8, Slack = 5;
    private const int LetterReach = 8, SmallLetterReach = 2;
    private const double WorthChecking = 0.3, PlainestSpread = 14, Certain = 0.93;

    /// <summary>The share of the lettering that has to be right. The rest may be background.</summary>
    private const double MustMatch = 0.65;
    private const int PieceWidth = 24, PieceHeight = 14;

    private readonly Pattern _small;
    private readonly List<(int X, int Y, Pattern Pattern)> _pieces = new();
    private readonly (WordBox Box, Pattern Pattern)? _word;

    public int Width { get; }
    public int Height { get; }

    /// <param name="word">
    /// A word that has to be there. The key is most of what is bright in a prompt,
    /// so two with the same key come within a hair of each other without this. Only
    /// the key and this word are then looked for, whatever else is written.
    /// </param>
    public PromptPicture(GrayImage picture, WordBox? word = null)
    {
        if (word is { } w) picture = KeyAndWord(picture, w);
        Width = picture.Width;
        Height = picture.Height;
        _small = new Pattern(picture.Shrink(Shrunk).Lettering(SmallLetterReach));

        GrayImage letters = picture.Lettering(LetterReach);
        if (word is { } read) _word = (read, new Pattern(letters.Crop(read.X, read.Y, read.Width, read.Height)));
        int across = Math.Max(1, Width / PieceWidth), down = Math.Max(1, Height / PieceHeight);

        for (int row = 0; row < down; row++)
            for (int column = 0; column < across; column++)
            {
                int left = column * Width / across, top = row * Height / down;

                // Judged by itself, so a perfect word cannot make up for a key that is out of place.
                if (_word != null && (left + (column + 1) * Width / across) / 2 >= word!.Value.X) continue;

                var piece = new Pattern(letters.Crop(left, top,
                    (column + 1) * Width / across - left, (row + 1) * Height / down - top));

                // Nothing written there, so nothing it could tell.
                if (piece.Spread >= PlainestSpread) _pieces.Add((left, top, piece));
            }
    }

    private static GrayImage KeyAndWord(GrayImage picture, WordBox word)
    {
        var kept = (byte[])picture.Pixels.Clone();
        for (int y = 0; y < picture.Height; y++)
            for (int x = word.X; x < picture.Width; x++)
                if (x >= word.X + word.Width || y < word.Y || y >= word.Y + word.Height) kept[y * picture.Width + x] = 0;
        return picture with { Pixels = kept };
    }

    /// <summary>
    /// Whether a box looks like the key on its own. Plenty of prompts share a key,
    /// the item shop included, and it is the words that tell them apart.
    /// </summary>
    public static bool LooksLikeJustTheKey(int width, int height) => width < height * 1.6;

    /// <summary>What is wrong with a picture as something to look for, or null if it will do.</summary>
    public static string? Problem(GrayImage p)
    {
        if (p.Width < NarrowestPx || p.Height < ShortestPx) return "That box is too small. Draw it round the whole prompt.";
        if (p.Width > WidestPx || p.Height > TallestPx) return "That box is too big. Draw it tightly round just the prompt.";
        return new PromptPicture(p)._pieces.Count == 0 ? "There is nothing to recognise in that box. Include the key and its words." : null;
    }

    /// <summary>One look at the game, made ready once however many pictures are looked for in it.</summary>
    public sealed class Look : IDisposable
    {
        internal GrayImage Scene { get; }
        internal GrayImage Small { get; }
        internal Sums SmallSums { get; }

        public Look(GrayImage scene)
        {
            Scene = scene;
            Small = scene.Shrink(Shrunk).Lettering(SmallLetterReach);
            SmallSums = new Sums(Small);
        }

        public void Dispose() => SmallSums.Dispose();
    }

    public PromptMatch FindIn(GrayImage scene)
    {
        using var look = new Look(scene);
        return FindIn(look);
    }

    public PromptMatch FindIn(Look look)
    {
        if (_pieces.Count == 0) return default;

        PromptMatch best = default;
        foreach (PromptMatch place in LikelyPlaces(look).OrderByDescending(p => p.Score).Take(PlacesToCheck))
        {
            PromptMatch close = LookCloser(look.Scene, place.X * Shrunk, place.Y * Shrunk);
            if (close.Score > best.Score) best = close;

            // Beyond doubt, so the other places are not worth the wait.
            if (best.Score >= Certain) break;
        }
        return best;
    }

    /// <summary>Shared between a few processor cores: the same work, over with sooner.</summary>
    private static readonly int Helpers = Math.Clamp(Environment.ProcessorCount / 4, 1, 2);

    private List<PromptMatch> LikelyPlaces(Look look)
    {
        int rows = look.Small.Height - _small.Height + 1;
        if (rows <= 0) return new List<PromptMatch>();

        var found = new List<PromptMatch>[Helpers];
        Parallel.For(0, Helpers, i => found[i] = LikelyPlaces(look, rows * i / Helpers, rows * (i + 1) / Helpers));
        return found.SelectMany(f => f).ToList();
    }

    private List<PromptMatch> LikelyPlaces(Look look, int from, int to)
    {
        var places = new List<PromptMatch>();

        for (int y = from; y < to; y++)
            for (int x = 0; x <= look.Small.Width - _small.Width; x++)
            {
                double score = _small.Compare(look.Small, look.SmallSums, x, y);
                if (score < WorthChecking) continue;

                // One entry for each spot, or the neighbours of the best crowd out the rest.
                int near = places.FindIndex(p => Math.Abs(p.X - x) < 4 && Math.Abs(p.Y - y) < 4);
                if (near < 0) places.Add(new PromptMatch(score, x, y));
                else if (score > places[near].Score) places[near] = new PromptMatch(score, x, y);
            }
        return places;
    }

    private PromptMatch LookCloser(GrayImage scene, int x, int y)
    {
        // A margin past the edges, so lettering is picked out there as it is elsewhere.
        int left = Math.Max(0, x - Slack - LetterReach), top = Math.Max(0, y - Slack - LetterReach);
        int right = Math.Min(scene.Width, x + Width + Slack + LetterReach);
        int bottom = Math.Min(scene.Height, y + Height + Slack + LetterReach);

        GrayImage around = scene.Crop(left, top, right - left, bottom - top).Lettering(LetterReach);
        using var sums = new Sums(around);
        var scores = new (double Score, double Weight)[_pieces.Count];

        PromptMatch best = default;
        for (int dy = Math.Max(0, y - Slack - top); dy <= Math.Min(around.Height - Height, y + Slack - top); dy++)
            for (int dx = Math.Max(0, x - Slack - left); dx <= Math.Min(around.Width - Width, x + Slack - left); dx++)
            {
                for (int i = 0; i < _pieces.Count; i++)
                {
                    (int px, int py, Pattern piece) = _pieces[i];
                    scores[i] = (piece.Compare(around, sums, dx + px, dy + py), piece.Energy);
                }

                double score = BestPart(scores);
                if (score > best.Score) best = new PromptMatch(score, left + dx, top + dy);
            }

        return _word is { } word
            ? best with { Score = Math.Min(best.Score, ReadWord(word.Box, word.Pattern, around, sums, best.X - left, best.Y - top)) }
            : best;
    }

    /// <summary>How well the word matches with the prompt at x, y. Writing can sit a pixel off from the key.</summary>
    private static double ReadWord(WordBox box, Pattern word, GrayImage around, Sums sums, int x, int y)
    {
        double best = 0;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int left = x + box.X + dx, top = y + box.Y + dy;
                if (left < 0 || top < 0 || left + box.Width > around.Width || top + box.Height > around.Height) continue;
                best = Math.Max(best, word.Compare(around, sums, left, top));
            }
        return best;
    }

    /// <summary>The average over the best of the lettering, leaving out the share that may be background.</summary>
    private static double BestPart((double Score, double Weight)[] pieces)
    {
        Array.Sort(pieces, (a, b) => b.Score.CompareTo(a.Score));

        double wanted = pieces.Sum(p => p.Weight) * MustMatch, taken = 0, total = 0;
        foreach ((double score, double weight) in pieces)
        {
            double take = Math.Min(weight, wanted - taken);
            total += score * take;
            taken += take;
            if (taken >= wanted - 1e-9) break;
        }
        return taken <= 0 ? 0 : total / taken;
    }

    /// <summary>Running totals, so any box's average and spread take four lookups.</summary>
    internal sealed class Sums : IDisposable
    {
        private readonly int _stride;
        private readonly long[] _sum, _squares;

        public Sums(GrayImage image)
        {
            _stride = image.Width + 1;
            int size = _stride * (image.Height + 1);

            // Borrowed rather than made. At this size, making new ones for every look
            // kept the memory cleaner busier than the looking itself.
            _sum = ArrayPool<long>.Shared.Rent(size);
            _squares = ArrayPool<long>.Shared.Rent(size);
            Array.Clear(_sum, 0, _stride);
            Array.Clear(_squares, 0, _stride);

            for (int y = 0; y < image.Height; y++)
            {
                long row = 0, rowSquares = 0;
                _sum[(y + 1) * _stride] = _squares[(y + 1) * _stride] = 0;
                for (int x = 0; x < image.Width; x++)
                {
                    int v = image.Pixels[y * image.Width + x];
                    row += v;
                    rowSquares += v * v;
                    int at = (y + 1) * _stride + x + 1;
                    _sum[at] = _sum[at - _stride] + row;
                    _squares[at] = _squares[at - _stride] + rowSquares;
                }
            }
        }

        public void Dispose()
        {
            ArrayPool<long>.Shared.Return(_sum);
            ArrayPool<long>.Shared.Return(_squares);
        }

        public (double Mean, double Energy) Box(int x, int y, int w, int h)
        {
            int a = y * _stride + x, b = a + w, c = a + h * _stride, d = c + w;
            double sum = _sum[d] - _sum[b] - _sum[c] + _sum[a];
            double squares = _squares[d] - _squares[b] - _squares[c] + _squares[a];
            double mean = sum / (w * h);
            return (mean, squares - sum * mean);
        }
    }

    private sealed class Pattern
    {
        private readonly float[] _offsets;
        private readonly double _energy;

        public int Width { get; }
        public int Height { get; }
        public double Energy => _energy;
        public double Spread => Math.Sqrt(_energy / Math.Max(1, _offsets.Length));

        public Pattern(GrayImage image)
        {
            Width = image.Width;
            Height = image.Height;
            double mean = image.Pixels.Length == 0 ? 0 : image.Pixels.Average(p => (double)p);
            _offsets = image.Pixels.Select(p => (float)(p - mean)).ToArray();
            _energy = _offsets.Sum(o => (double)o * o);
        }

        public double Compare(GrayImage scene, Sums sums, int x, int y)
        {
            (_, double energy) = sums.Box(x, y, Width, Height);

            // Far plainer or far busier than the prompt: most of the screen, and
            // ruled out before any pixel is compared.
            if (_energy <= 0 || energy < _energy * 0.12 || energy > _energy * 8) return 0;

            double dot = 0;
            for (int row = 0; row < Height; row++)
            {
                ReadOnlySpan<byte> there = scene.Pixels.AsSpan((y + row) * scene.Width + x, Width);
                ReadOnlySpan<float> here = _offsets.AsSpan(row * Width, Width);
                float line = 0;
                int i = 0;

                // Eight at a time where the processor can. Same sum, a fraction of the time.
                if (Vector256.IsHardwareAccelerated)
                {
                    Vector256<float> eight = Vector256<float>.Zero;
                    for (; i <= there.Length - 8; i += 8)
                    {
                        Vector128<ushort> wide = Vector128.WidenLower(Vector128.CreateScalar(
                            BinaryPrimitives.ReadUInt64LittleEndian(there[i..])).AsByte());
                        Vector256<int> whole = Vector256.Create(Vector128.WidenLower(wide), Vector128.WidenUpper(wide)).AsInt32();
                        eight += Vector256.ConvertToSingle(whole) * Vector256.Create(here.Slice(i, 8));
                    }
                    line = Vector256.Sum(eight);
                }
                for (; i < there.Length; i++) line += there[i] * here[i];
                dot += line;
            }
            return dot / Math.Sqrt(energy * _energy);
        }
    }
}

public enum KeyMove { None, Tap, Down, Up }

/// <summary>
/// One quick tap for each time a prompt shows up, the moment it does.
/// </summary>
/// <remarks>
/// It used to hold the key for as long as the prompt stayed and then start over,
/// which in a fight came out as the key being mashed. Some prompts do want
/// holding, so one still there well after the tap is held once.
/// </remarks>
public sealed class PromptPress
{
    public const int TapMs = 45;
    public const long HoldAfterMs = 650, LongestHoldMs = 3000, TryAgainMs = 1500;

    private enum Stage { Ready, Tapped, Holding, Done }

    /// <summary>How soon to try again when a prompt is still there after being held for.</summary>
    public const long HoldAgainMs = 500;

    private readonly int _looksUntilGone, _holdMs;
    private Stage _stage;
    private long _since;
    private int _missed;

    /// <param name="looksUntilGone">
    /// More than one forgives a look that missed it. One is for when being quick matters more.
    /// </param>
    /// <param name="holdMs">
    /// How long the game wants the key held, for prompts that fill up a ring, or 0
    /// to tap. The words go away while it fills, so it is held for this long whatever
    /// is on screen.
    /// </param>
    public PromptPress(int looksUntilGone = 3, int holdMs = 0)
    {
        _looksUntilGone = looksUntilGone;
        _holdMs = holdMs;
    }

    public bool IsDown => _stage == Stage.Holding;

    /// <summary>Whether a press is being seen through, rather than waiting for a prompt.</summary>
    public bool IsBusy => _stage != Stage.Ready;

    public KeyMove Look(bool visible, long nowMs)
    {
        if (_stage == Stage.Ready)
        {
            if (!visible) return KeyMove.None;

            Go(_holdMs > 0 ? Stage.Holding : Stage.Tapped, nowMs);
            _missed = 0;
            return _holdMs > 0 ? KeyMove.Down : KeyMove.Tap;
        }

        if (_holdMs > 0 && _stage == Stage.Holding)
        {
            if (nowMs - _since < _holdMs) return KeyMove.None;

            Go(Stage.Done, nowMs);
            _missed = 0;
            return KeyMove.Up;
        }

        _missed = visible ? 0 : _missed + 1;
        if (_missed >= _looksUntilGone)
        {
            bool held = IsDown;
            Go(Stage.Ready, nowMs);
            return held ? KeyMove.Up : KeyMove.None;
        }

        long waited = nowMs - _since;
        switch (_stage)
        {
            case Stage.Tapped when visible && waited >= HoldAfterMs:
                Go(Stage.Holding, nowMs);
                return KeyMove.Down;

            case Stage.Holding when waited >= LongestHoldMs:
                Go(Stage.Done, nowMs);
                return KeyMove.Up;

            case Stage.Done when waited >= (_holdMs > 0 ? HoldAgainMs : TryAgainMs):
                Go(Stage.Ready, nowMs);
                break;
        }
        return KeyMove.None;
    }

    private void Go(Stage stage, long nowMs)
    {
        _stage = stage;
        _since = nowMs;
    }
}

/// <summary>Decides which of the prompts found in one look is really the one showing.</summary>
public static class PromptChoice
{
    /// <summary>How close a prompt to leave alone can come and still win. A wrong press costs more than a missed one.</summary>
    private const double Doubt = 0.05;

    public readonly record struct Found(PromptMatch Match, int Width, int Height, double Needed = PromptPicture.GoodMatch)
    {
        public bool IsGood => Match.Score >= Needed;

        public bool Overlaps(Found other) =>
            Match.X < other.Match.X + other.Width && other.Match.X < Match.X + Width
            && Match.Y < other.Match.Y + other.Height && other.Match.Y < Match.Y + Height;
    }

    /// <summary>
    /// True for each wanted prompt that is showing. Where several match the same
    /// spot only the best of them counts, and none does if it is one to leave alone.
    /// </summary>
    public static bool[] Showing(IReadOnlyList<Found> wanted, IReadOnlyList<Found> leaveAlone) =>
        wanted.Select((mine, i) => mine.IsGood
            && !leaveAlone.Any(o => o.IsGood && o.Overlaps(mine) && o.Match.Score + Doubt >= mine.Match.Score)
            && !wanted.Where((o, j) => j != i && o.IsGood && o.Overlaps(mine) && Beats(o, mine, j < i)).Any())
            .ToArray();

    /// <summary>
    /// The picture with clearly more in it wins. One of only the letter matches
    /// every prompt with that letter perfectly, and would take them all otherwise.
    /// </summary>
    private static bool Beats(Found other, Found mine, bool first)
    {
        double size = other.Width * other.Height / (double)(mine.Width * mine.Height);
        if (size > 1.5) return true;
        if (size < 1 / 1.5) return false;

        return other.Match.Score > mine.Match.Score || (other.Match.Score == mine.Match.Score && first);
    }
}

/// <summary>
/// Looks at the screen several times a second and presses the key of any kit
/// whose prompt is showing.
/// </summary>
public sealed class AutoKitWatcher : IDisposable
{
    private const int ShortestRestMs = 12, LongestRestMs = 250;

    /// <summary>One look in this many takes in the whole screen. The rest keep to the middle, where fights are.</summary>
    private const int WideEvery = 8;

    /// <summary>
    /// Drawn bigger, prompts reach further out, and at 175% Davey's was cut off by the
    /// bottom of the middle. All of it is no slower then, as it is made smaller first.
    /// </summary>
    private const double MiddleWillDoUpTo = 1.1;

    private sealed record Watched(
        PromptPicture Picture, int Key, PromptPress Press, bool OnlyWatch)
    {
        public long SeenAt { get; set; }
    }

    private readonly Func<bool, GrayImage?> _look;
    private readonly Func<bool>? _typing;
    private int _looks;
    private readonly Action<int, bool> _key;
    private readonly Dictionary<string, Watched> _kits = new();
    private volatile PromptPicture[] _leaveAlone = Array.Empty<PromptPicture>();

    /// <summary>Each picture takes time to look for, so past this many they take turns.</summary>
    private const int MostAtOnce = 3, FewestTurns = 2;
    private volatile string? _first;
    private int _turn;
    private readonly Thread _thread;
    private volatile bool _stop;

    /// <param name="look">
    /// The game's picture, the whole of it (true) or just the middle, or null when
    /// the game is not in front.
    /// </param>
    /// <param name="key">Sends a key down (true) or up.</param>
    public AutoKitWatcher(Func<GrayImage?> look, Action<int, bool> key) : this(_ => look(), key) { }

    /// <param name="typing">Whether the player is writing in chat, where a press would only be a letter.</param>
    /// <param name="size">How big prompts are on this screen, as far as is known.</param>
    /// <param name="held">Whether the player has a key down, in the game.</param>
    public AutoKitWatcher(Func<bool, GrayImage?> look, Action<int, bool> key, Func<bool>? typing = null, SizeFinder? size = null,
        Func<int, bool>? held = null)
    {
        _held = held;
        Size = size ?? new SizeFinder(1, () => 1, SizeStep);
        _typing = typing;
        _look = look;
        _key = key;
        // Ordinary priority on purpose. Anything lower can wait seconds for a turn
        // while a game is keeping the processor busy, which is when this matters.
        _thread = new Thread(Run) { IsBackground = true, Name = "AutoKit" };
        _thread.Start();
    }

    /// <summary>False while Roblox is not the window in front.</summary>
    public bool SeesGame { get; private set; }

    public const double SizeStep = 1.04;

    /// <summary>
    /// How well one has to match to settle the size. The real thing came to 0.75 and up
    /// once put right, and nothing at a wrong size to more than 0.59.
    /// </summary>
    private const double WorthALook = 0.7, SettlesIt = 0.75;

    /// <summary>Once sure, another size is only tried now and then, in case the screen was changed.</summary>
    private const int OthersEvery = 24, OthersUntilSure = 2;

    /// <summary>One has been recognised at this size since it was switched on, so there is nothing left to find out.</summary>
    private double _seenAtSize;
    private bool SeenAtThisSize => _seenAtSize == Size.Size;

    public SizeFinder Size { get; }
    private GrayImage? _fitted, _tried;

    // ---- learning from the player ----

    private const double CouldBeIt = 0.6;
    private const int StudyEveryMs = 4000, StudiesWhenSure = 3;
    private const long JustSeenMs = 1000;

    private readonly Func<int, bool>? _held;
    private readonly HashSet<int> _wereDown = new();
    private GrayImage? _lastGame;
    private long _studiedAt = -StudyEveryMs;
    private volatile bool _studying;
    private int _fruitless;

    /// <summary>
    /// A kit's prompt came close but not close enough to press: the game as seen, the kit,
    /// how well it matched and at what size. At most every few seconds for each kit, to
    /// find out why one is missed on somebody's screen.
    /// </summary>
    public event Action<GrayImage, string, double, double>? NearMiss;

    private const double NearlyFrom = 0.5;
    private const long NearMissEveryMs = 4000;
    private readonly Dictionary<string, long> _nearMissAt = new();

    private void TellNearMisses(GrayImage game, Watched[] kits, PromptChoice.Found[] wanted, bool[] showing, double size)
    {
        if (NearMiss == null) return;
        long now = Environment.TickCount64;
        for (int i = 0; i < kits.Length; i++)
        {
            if (showing[i] || kits[i].OnlyWatch || wanted[i].Match.Score < NearlyFrom) continue;
            string name;
            lock (_kits) name = _kits.FirstOrDefault(k => ReferenceEquals(k.Value, kits[i])).Key ?? "";
            if (now - _nearMissAt.GetValueOrDefault(name, -NearMissEveryMs) < NearMissEveryMs) continue;
            _nearMissAt[name] = now;
            NearMiss(game with { Pixels = game.Pixels.AsSpan(0, game.Width * game.Height).ToArray() }, name, wanted[i].Match.Score, size);
        }
    }

    /// <summary>What came of going through one picture: the picture, the best size in it, and how well that matched.</summary>
    public event Action<GrayImage, double, double>? Studied;

    /// <summary>
    /// The player pressing a kit's own key is as good as being told its prompt was on
    /// screen. If it had not been noticed, the last picture from before is gone through
    /// at every size there is, instead of waiting to happen on the right one.
    /// </summary>
    private void LearnFromThePlayer(Watched[] kits)
    {
        if (_held == null || SeenAtThisSize || _studying) return;
        foreach (Watched kit in kits)
        {
            bool down = !kit.Press.IsBusy && _held(kit.Key);
            if (!down) { _wereDown.Remove(kit.Key); continue; }
            if (!_wereDown.Add(kit.Key) || _lastGame == null) continue;

            long now = Environment.TickCount64;
            if (now - kit.SeenAt < JustSeenMs || now - _studiedAt < StudyEveryMs) continue;
            if (Size.Sure && _fruitless >= StudiesWhenSure) continue;   // the key is for something else as well

            // Elsewhere, as it takes seconds and the next prompt could come at any moment.
            // The picture is copied because the next look is drawn over it.
            GrayImage game = _lastGame with { Pixels = _lastGame.Pixels.AsSpan(0, _lastGame.Width * _lastGame.Height).ToArray() };
            _studying = true;
            new Thread(() =>
            {
                try { Study(game, kit.Picture); }
                catch { /* Only a chance to learn something, gone. */ }
                _studiedAt = Environment.TickCount64;
                _studying = false;
            })
            { IsBackground = true, Name = "AutoKitStudy", Priority = ThreadPriority.BelowNormal }.Start();
            return;
        }
    }

    private void Study(GrayImage game, PromptPicture picture)
    {
        (double Size, double Score) best = (0, 0);
        GrayImage? tried = null;
        foreach (double size in Size.Every())
        {
            if (_stop || SeenAtThisSize) return;
            tried = game.Resize(1 / size, tried);
            PromptMatch found = picture.FindIn(tried);
            (double Size, double Score) here = found.Score >= CouldBeIt ? Settle(game, picture, found, size) : (size, found.Score);
            if (here.Score > best.Score) best = here;
            if (best.Score >= PromptPicture.GoodMatch) break;
        }

        bool learned = best.Score >= SettlesIt;
        if (learned) Size.Found(best.Size);
        _fruitless = learned ? 0 : _fruitless + 1;
        Studied?.Invoke(game, best.Size, best.Score);
    }

    /// <summary>Nothing showed at the size it should be, so a few others are tried. This only settles the size, and presses nothing.</summary>
    private void TryOtherSizes(GrayImage game, Watched[] kits)
    {
        foreach (double size in Size.Others(Size.Sure ? 1 : OthersUntilSure))
        {
            _tried = game.Resize(1 / size, _tried);
            using var look = new PromptPicture.Look(_tried);

            foreach (Watched kit in kits)
            {
                PromptMatch found = kit.Picture.FindIn(look);
                if (found.Score < WorthALook) continue;

                (double best, double score) = Settle(game, kit.Picture, found, size);
                if (score < SettlesIt) continue;
                Size.Found(best);
                return;
            }
        }
    }

    /// <summary>
    /// A near miss, looked at again a little bigger and smaller. The game rounds its
    /// writing to whole sizes, so one prompt is not enlarged by quite as much as the
    /// next: with Windows at 175% Hannah's came out at 170%, and matched 0.69 at the one
    /// and 0.91 at the other.
    /// </summary>
    private PromptChoice.Found LookAgain(GrayImage game, double size, PromptPicture picture, PromptChoice.Found found)
    {
        if (found.IsGood || found.Match.Score < CouldBeIt) return found;

        // What was right for it last time is nearly always right again, and is one look instead of many.
        (double best, double score) = _fine.TryGetValue(picture, out double fine) ? At(Around(game, picture, found.Match, size), picture, size * fine) : default;
        if (score < found.Needed) (best, score) = Settle(game, picture, found.Match, size, enough: found.Needed + 0.04);
        if (score >= found.Needed) _fine[picture] = best / size;

        return Math.Abs(best / size - 1) > MostOut || score <= found.Match.Score ? found : found with { Match = found.Match with { Score = score } };
    }

    private const double MostOut = 0.06;
    private readonly Dictionary<PromptPicture, double> _fine = new();

    /// <summary>The part of the game where something was found, with room around it.</summary>
    private static GrayImage Around(GrayImage game, PromptPicture picture, PromptMatch found, double size)
    {
        const int margin = 60;
        int left = Math.Max(0, (int)((found.X - margin) * size)), top = Math.Max(0, (int)((found.Y - margin) * size));
        int right = Math.Min(game.Width, (int)((found.X + picture.Width + margin) * size));
        int bottom = Math.Min(game.Height, (int)((found.Y + picture.Height + margin) * size));
        return game.Crop(left, top, right - left, bottom - top);
    }

    private static (double Size, double Score) At(GrayImage around, PromptPicture picture, double size) =>
        (size, picture.FindIn(around.Resize(1 / size)).Score);

    /// <summary>The size that suits it best, looking only at where it is, and going on for as long as it gets better.</summary>
    internal static (double Size, double Score) Settle(GrayImage game, PromptPicture picture, PromptMatch found, double size, double enough = 1)
    {
        GrayImage around = Around(game, picture, found, size);
        (double Size, double Score) best = At(around, picture, size);
        // Smaller first, as that is the way the game rounds its writing.
        foreach (double step in new[] { 1 / 1.01, 1.01 })
        {
            // Past a dip or two, as the scores are not perfectly smooth.
            double s = size;
            for (int worse = 0; worse < 3;)
            {
                if (best.Score >= enough) return best;
                (double Size, double Score) next = At(around, picture, s *= step);
                worse = next.Score > best.Score ? 0 : worse + 1;
                if (worse == 0) best = next;
            }
        }
        return best;
    }

    /// <summary>The kit to look for every time, when there are too many to check at once.</summary>
    public void LookFirstFor(string? kit) => _first = kit;

    /// <summary>Prompts never to press for, whatever else they look like.</summary>
    public void LeaveAlone(IEnumerable<PromptPicture> prompts) => _leaveAlone = prompts.ToArray();

    public bool IsPressing(string kit)
    {
        lock (_kits) return _kits.TryGetValue(kit, out Watched? w) && w.Press.IsBusy;
    }

    /// <param name="onlyWatch">Notice the prompt and press nothing, for a kit whose key the player holds.</param>
    /// <param name="holdMs">How long the key has to be held for this one, or 0 for a tap.</param>
    public void Watch(string kit, PromptPicture picture, int key, bool onlyWatch = false, int holdMs = 0)
    {
        Forget(kit);
        lock (_kits) _kits[kit] = new Watched(picture, key, new PromptPress(holdMs: holdMs), onlyWatch);
    }

    /// <summary>When a kit's prompt was last on screen, in TickCount64 time, or 0 for never.</summary>
    public long SeenAt(string kit)
    {
        lock (_kits) return _kits.TryGetValue(kit, out Watched? w) ? w.SeenAt : 0;
    }

    public void Forget(string kit)
    {
        lock (_kits)
        {
            if (!_kits.Remove(kit, out Watched? old)) return;
            if (old.Press.IsDown) _key(old.Key, false);
        }
    }

    public void Dispose()
    {
        _stop = true;
        if (Thread.CurrentThread != _thread) _thread.Join(1000);
        foreach (string kit in _kits.Keys.ToList()) Forget(kit);
    }

    private void Run()
    {
        while (!_stop)
        {
            long began = Environment.TickCount64;
            try { LookOnce(); }
            catch { /* A failed look is a missed look. The next one is moments away. */ }

            // A short breath between looks, whatever the last one took.
            // Being quick is the point, and a long rest after one slow look used to
            // sleep straight through the next prompt.
            int worked = (int)Math.Min(Environment.TickCount64 - began, LongestRestMs);
            // Still finding the size is more work, so it rests for as long as it worked.
            Thread.Sleep(!SeesGame ? LongestRestMs : Size.Sure ? Math.Clamp(worked / 3, ShortestRestMs, 60) : Math.Max(worked, ShortestRestMs));
        }
    }

    private void Tap(int key)
    {
        _key(key, true);
        try { Thread.Sleep(PromptPress.TapMs); }
        finally { _key(key, false); }
    }

    /// <summary>
    /// Every kit when there are few. Otherwise the likeliest one and any key being
    /// held each time, with the others taking turns. Pressing for a kit makes it
    /// the likeliest, so only the first prompt of a match can be slow.
    /// </summary>
    private Watched[] NextToCheck()
    {
        if (_kits.Count <= MostAtOnce) return _kits.Values.ToArray();

        var chosen = _kits.Where(k => k.Value.Press.IsBusy || k.Value.OnlyWatch || k.Key == _first).Select(k => k.Value).ToList();
        Watched[] rest = _kits.Values.Except(chosen).ToArray();

        // Always a couple of the others, or the ones checked every time leave the
        // rest so few turns that a prompt can come and go between them.
        int turns = Math.Max(MostAtOnce - chosen.Count, FewestTurns);
        for (int i = 0; i < turns && i < rest.Length; i++) chosen.Add(rest[_turn++ % rest.Length]);

        return chosen.Distinct().ToArray();
    }

    /// <summary>Looks for pictures only where they would overlap what was found, which is far quicker than everywhere.</summary>
    internal static IEnumerable<PromptChoice.Found> FindAround(
        GrayImage scene, PromptChoice.Found found, IReadOnlyCollection<PromptPicture> pictures)
    {
        if (pictures.Count == 0) yield break;

        int across = pictures.Max(p => p.Width), down = pictures.Max(p => p.Height);
        int left = Math.Max(0, found.Match.X - across), top = Math.Max(0, found.Match.Y - down);
        int right = Math.Min(scene.Width, found.Match.X + found.Width + across);
        int bottom = Math.Min(scene.Height, found.Match.Y + found.Height + down);

        using var look = new PromptPicture.Look(scene.Crop(left, top, right - left, bottom - top));
        foreach (PromptPicture p in pictures)
        {
            PromptMatch m = p.FindIn(look);
            yield return new(m with { X = m.X + left, Y = m.Y + top }, p.Width, p.Height);
        }
    }

    private void LookOnce()
    {
        Watched[] kits;
        lock (_kits) kits = NextToCheck();

        LearnFromThePlayer(kits);

        // All of it while a press is being seen through: missing the prompt then
        // would look like it had gone.
        bool wide = _looks++ % WideEvery == 0 || kits.Any(k => k.Press.IsBusy) || !Size.Sure || Size.Size > MiddleWillDoUpTo;
        GrayImage? game = kits.Length == 0 ? null : _look(wide);
        SeesGame = game != null;
        _lastGame = game;
        if (wide && game != null) Size.GameIs(game.Height);

        // Everything from here on sees the game at the size the pictures are.
        double size = Size.Size;
        GrayImage? scene = game == null || Math.Abs(size - 1) < 0.005 ? game : _fitted = game.Resize(1 / size, _fitted);

        var showing = new bool[kits.Length];
        if (scene != null)
        {
            using var look = new PromptPicture.Look(scene);
            PromptChoice.Found[] wanted = kits.Select(k => new PromptChoice.Found(k.Picture.FindIn(look), k.Picture.Width, k.Picture.Height,
                k.OnlyWatch ? PromptPicture.GoodToWatch
                : ReferenceEquals(scene, game) ? PromptPicture.GoodMatch : PromptPicture.GoodMatchResized)).ToArray();

            PromptPicture[] leave = _leaveAlone;
            bool resized = !ReferenceEquals(scene, game);
            if (resized) wanted = wanted.Select((w, i) => LookAgain(game!, size, kits[i].Picture, w)).ToArray();

            // Only worth looking for where there is something it could be mistaken for.
            PromptChoice.Found[] others = wanted.Where(w => w.IsGood)
                .SelectMany(w => FindAround(scene, w, leave).Select((o, i) => resized ? LookAgain(game!, size, leave[i], o) : o)).ToArray();
            showing = PromptChoice.Showing(wanted, others);
            TellNearMisses(game!, kits, wanted, showing, size);

            if (wanted.Any(w => w.IsGood))
            {
                if (!Size.Sure) Size.Found(size);
                _seenAtSize = size;
            }
            else if (!SeenAtThisSize && (!Size.Sure || _looks % OthersEvery == 1) && !kits.Any(k => k.Press.IsBusy)) TryOtherSizes(game!, kits);
        }

        // A press now would put a letter in the message. One already going is let finish.
        bool typing = _typing?.Invoke() == true;

        for (int i = 0; i < kits.Length; i++)
        {
            Watched kit = kits[i];
            bool visible = showing[i];

            lock (_kits)
            {
                // Switched off while this look was going on.
                if (_stop || !_kits.ContainsValue(kit)) continue;

                if (visible) kit.SeenAt = Environment.TickCount64;
                if (kit.OnlyWatch) continue;

                KeyMove move = kit.Press.Look(visible && !typing, Environment.TickCount64);

                if (move == KeyMove.Tap) Tap(kit.Key);
                else if (move != KeyMove.None) _key(kit.Key, move == KeyMove.Down);
                if (move is KeyMove.Tap or KeyMove.Down) _first = _kits.First(k => ReferenceEquals(k.Value, kit)).Key;
            }
        }
    }
}

