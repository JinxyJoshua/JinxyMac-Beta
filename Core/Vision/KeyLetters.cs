using System;
using System.Linq;

namespace JinxyMac.Core;

/// <summary>Reads the one letter or number on a key badge, like the R beside an ability.</summary>
/// <remarks>
/// Compares it with every letter and number drawn as small as the game draws them.
/// Where two come out about as close as each other, such as O and 0, it says it does
/// not know rather than guess: the wrong key would be pressed over and over.
/// </remarks>
public sealed class KeyLetters
{
    public const string All = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    public const int CellWidth = 24, CellHeight = 20;

    public const double GoodMatch = 0.74, ClearBy = 0.06, ClearByForTwins = 0.18;

    /// <summary>Pairs that are nearly the same this small, so it takes more to tell them apart.</summary>
    private static readonly string[] Twins = { "O0", "D0", "DO", "OQ", "0Q", "S5", "B8", "Z2", "G6", "GC", "I1" };

    private const int Across = 12, Down = 16;
    private const int Ink = 90;

    private readonly record struct Shape(double[] Values, double Ratio);

    private readonly (char Letter, Shape Shape)[] _known;

    /// <param name="sheet">Each of <see cref="All"/> in a row of cells, with a row for each typeface.</param>
    public KeyLetters(GrayImage sheet)
    {
        _known = (from row in Enumerable.Range(0, sheet.Height / CellHeight)
                  from i in Enumerable.Range(0, All.Length)
                  let shape = Trim(sheet.Crop(i * CellWidth, row * CellHeight, CellWidth, CellHeight))
                  where shape != null
                  select (All[i], shape.Value)).ToArray();
    }

    public char? Read(GrayImage badge) => Read(badge, out _, out _);

    public char? Read(GrayImage badge, out double score, out double clearBy)
    {
        score = clearBy = 0;
        if (Trim(badge) is not { } seen) return null;

        var best = _known.GroupBy(k => k.Letter)
            .Select(g => (Letter: g.Key, Score: g.Max(k => Compare(seen, k.Shape))))
            .OrderByDescending(k => k.Score).Take(2).ToArray();
        if (best.Length < 2) return null;

        score = best[0].Score;
        clearBy = best[0].Score - best[1].Score;
        bool twins = Twins.Any(t => t.Contains(best[0].Letter) && t.Contains(best[1].Letter));
        return score >= GoodMatch && clearBy >= (twins ? ClearByForTwins : ClearBy) ? best[0].Letter : null;
    }

    /// <summary>Just the letter, stretched to one size so letters of any size can be compared.</summary>
    private static Shape? Trim(GrayImage p)
    {
        int left = p.Width, right = -1, top = p.Height, bottom = -1;
        for (int y = 0; y < p.Height; y++)
            for (int x = 0; x < p.Width; x++)
                if (p.Pixels[y * p.Width + x] > Ink)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
        if (bottom - top < 5) return null;

        double wide = right - left + 1, tall = bottom - top + 1;
        double At(int x, int y) => x < 0 || y < 0 || x >= p.Width || y >= p.Height ? 0 : p.Pixels[y * p.Width + x];

        var values = new double[Across * Down];
        for (int y = 0; y < Down; y++)
            for (int x = 0; x < Across; x++)
            {
                double fx = left + (x + 0.5) * wide / Across - 0.5, fy = top + (y + 0.5) * tall / Down - 0.5;
                int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
                double dx = fx - x0, dy = fy - y0;
                values[y * Across + x] = At(x0, y0) * (1 - dx) * (1 - dy) + At(x0 + 1, y0) * dx * (1 - dy)
                                         + At(x0, y0 + 1) * (1 - dx) * dy + At(x0 + 1, y0 + 1) * dx * dy;
            }

        double mean = values.Average(), size = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)));
        if (size <= 0) return new Shape(values, wide / tall);   // a solid bar, as a plain I is
        for (int i = 0; i < values.Length; i++) values[i] = (values[i] - mean) / size;
        return new Shape(values, wide / tall);
    }

    private static double Compare(Shape a, Shape b)
    {
        double same = 0;
        for (int i = 0; i < a.Values.Length; i++) same += a.Values[i] * b.Values[i];
        return same - Math.Abs(a.Ratio - b.Ratio) * 0.5;
    }
}
