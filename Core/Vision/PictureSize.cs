using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Intrinsics;
using System.Threading;
using System.Threading.Tasks;

namespace JinxyMac.Core;

/// <summary>
/// Works out how big the game draws its prompts and buttons on this screen, next to
/// the pictures of them Jinxy came with.
/// </summary>
/// <remarks>
/// The pictures were all taken at 1920 by 1080 with Windows at 100%, and one only 3%
/// out stops matching. That is why nothing was ever recognised on a screen set to
/// 125% or 150%, which is how most laptops come.
///
/// <para>It matters more on a Mac than it ever did on Windows, where some people
/// happened to be at 100% and it worked for them. <b>Every Retina Mac draws at 2x</b>,
/// so without this nothing would be recognised on any of them — there is no lucky
/// default to fall back on.</para>
///
/// <para>The system says how big it ought to be, and that is tried first: on a Mac
/// that is the window's backing scale. Where the game does something else, the other
/// sizes are tried in turn until one is right, and from then on only that.</para>
/// </remarks>
public sealed class SizeFinder
{
    private const double Smallest = 0.6, Largest = 3;

    /// <summary>The scales a system is usually set to, and the usual screens next to a 1080 one.</summary>
    private static readonly double[] Common = { 1, 1.25, 1.5, 1.75, 2, 4 / 3.0, 0.75, 5 / 6.0, 0.71 };

    private readonly double[] _others;
    private readonly Func<double> _systemScale;
    private double _size, _scale, _byHeight = 1;
    private volatile bool _sure;
    private int _next;

    /// <param name="known">What <see cref="NextToSystem"/> was before, or 0.</param>
    /// <param name="systemScale">How big the system draws things on the screen the game is on. On a Mac, the window's backing scale.</param>
    /// <param name="step">How far apart sizes can be and still both be recognised, as 1.04.</param>
    public SizeFinder(double known, Func<double> systemScale, double step)
    {
        _systemScale = systemScale;
        _scale = systemScale();
        _sure = known is > 0.15 and < 7;
        _size = Within(_sure ? known * _scale : _scale);

        var steps = new List<double>();
        for (double s = Smallest; s <= Largest; s *= step) steps.Add(s);
        double near = Math.Log(_size);
        _others = steps.OrderBy(s => Math.Abs(Math.Log(s) - near)).ToArray();
    }

    private static double Within(double size) => Math.Clamp(size, Smallest, Largest);

    /// <summary>How many times bigger things are than in the pictures.</summary>
    public double Size => Volatile.Read(ref _size);

    /// <summary>The same next to what the system is set to, which is what to keep: it still holds when that is changed.</summary>
    public double NextToSystem => Size / Volatile.Read(ref _scale);

    /// <summary>Something has been recognised at this size.</summary>
    public bool Sure => _sure;

    /// <summary>
    /// The next few sizes to try. They come round again for ever, with every second one
    /// a likely one: a prompt is only there for a second or two.
    /// </summary>
    public IEnumerable<double> Others(int count)
    {
        for (int i = 0; i < count; i++)
        {
            int at = _next++ & int.MaxValue, likely = at / 2 % (Common.Length + 2);
            yield return at % 2 != 0 ? _others[at / 2 % _others.Length]
                : likely == 0 ? Volatile.Read(ref _byHeight)
                : likely == 1 ? Within(Volatile.Read(ref _scale))
                : Common[likely - 2];
        }
    }

    /// <summary>Every size there is, the likeliest first, for a picture worth going right through.</summary>
    public IEnumerable<double> Every() =>
        new[] { Size, Within(Volatile.Read(ref _scale)), Volatile.Read(ref _byHeight) }.Concat(Common).Concat(_others).Distinct();

    /// <summary>How many it takes to have had all of them.</summary>
    internal int OtherCount => _others.Length * 2;

    /// <summary>
    /// Asked for now and then while the game is in front. Its height is in case it draws
    /// everything to suit that, and the display may have been changed since.
    /// </summary>
    public void GameIs(int tall)
    {
        Volatile.Write(ref _byHeight, Within(tall / 1080.0));

        double scale = _systemScale();
        if (Math.Abs(scale - _scale) < 0.001) return;
        double next = NextToSystem;
        Volatile.Write(ref _scale, scale);
        Volatile.Write(ref _size, Within(next * scale));
        _sure = false;
    }

    public void Found(double size)
    {
        Volatile.Write(ref _size, size);
        _sure = true;
    }
}

/// <summary>Makes a picture larger or smaller.</summary>
public static class Resizer
{
    /// <param name="channels">Bytes for each pixel.</param>
    /// <param name="into">Drawn over if it is big enough, which saves making megabytes of it every look.</param>
    public static (byte[] Pixels, int Width, int Height) Resize(byte[] from, int width, int height, int channels, double by, byte[]? into = null)
    {
        int w = Math.Max(1, (int)Math.Round(width * by)), h = Math.Max(1, (int)Math.Round(height * by));
        Shares across = Shares.For(width, w, by), down = Shares.For(height, h, by);

        int from_ = width * channels, line = w * channels;
        byte[] result = into?.Length >= line * h ? into : new byte[line * h];

        // Down first. That goes whole rows at a time, and leaves fewer of them for across,
        // which has to go dot by dot. The other way about took six times as long.
        Parallel.For(0, h, Few, () => ArrayPool<float>.Shared.Rent(from_), (y, _, row) =>
        {
            Array.Clear(row, 0, from_);
            for (int i = 0; i < down.Each; i++)
            {
                float share = down.Share[y * down.Each + i];
                if (share != 0) AddRow(from.AsSpan((down.First[y] + i) * from_, from_), share, row);
            }

            int to = y * line, each = across.Each;
            float[] shares = across.Share;
            for (int x = 0; x < w; x++)
            {
                int first = across.First[x] * channels, s = x * each;
                for (int c = 0; c < channels; c++)
                {
                    float sum = 0.5f;
                    for (int i = 0, at = first + c; i < each; i++, at += channels) sum += row[at] * shares[s + i];
                    result[to++] = (byte)sum;
                }
            }
            return row;
        }, row => ArrayPool<float>.Shared.Return(row));
        return (result, w, h);
    }

    private static void AddRow(ReadOnlySpan<byte> from, float share, Span<float> to)
    {
        int x = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> part = Vector256.Create(share);
            for (; x <= from.Length - 8; x += 8)
            {
                Vector128<ushort> wide = Vector128.WidenLower(Vector128.CreateScalar(BinaryPrimitives.ReadUInt64LittleEndian(from[x..])).AsByte());
                Vector256<int> whole = Vector256.Create(Vector128.WidenLower(wide), Vector128.WidenUpper(wide)).AsInt32();
                (Vector256.Create<float>(to.Slice(x, 8)) + Vector256.ConvertToSingle(whole) * part).CopyTo(to[x..]);
            }
        }
        for (; x < from.Length; x++) to[x] += from[x] * share;
    }

    /// <summary>The same few cores the matching keeps to. The game needs the rest.</summary>
    private static readonly ParallelOptions Few = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 4, 1, 2) };

    /// <summary>Which pixels each new one is made of, and how much of each. The same number for all, some of them nothing.</summary>
    private sealed record Shares(int[] First, float[] Share, int Each)
    {
        public static Shares For(int from, int to, double by)
        {
            // Smaller: everything the new pixel covers. Larger: between the two nearest.
            double reach = by < 1 ? 0.5 / by : 0.5;
            int each = Math.Min(from, (int)Math.Ceiling(reach * 2) + 1);
            var first = new int[to];
            var share = new float[to * each];

            for (int i = 0; i < to; i++)
            {
                double middle = (i + 0.5) / by;
                int start = Math.Clamp((int)Math.Floor(middle - reach), 0, from - each);
                first[i] = start;

                double all = 0;
                for (int k = 0; k < each; k++)
                {
                    double part = Math.Max(0, Math.Min(start + k + 1, middle + reach) - Math.Max(start + k, middle - reach));
                    share[i * each + k] = (float)part;
                    all += part;
                }
                if (all <= 0) (share[i * each + each - 1], all) = (1, 1);
                for (int k = 0; k < each; k++) share[i * each + k] /= (float)all;
            }
            return new Shares(first, share, each);
        }
    }
}
