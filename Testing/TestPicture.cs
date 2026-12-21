using System;
using System.IO;
using JinxyMac.Core;
using SkiaSharp;

namespace JinxyMac.Core.Tests;

/// <summary>
/// Loads a recording off disk for the vision tests.
/// </summary>
/// <remarks>
/// The Windows tests load these through WPF's <c>BitmapSource</c>, which does not
/// exist here. This does the same job through Skia directly rather than through
/// Avalonia, for two reasons: it needs no rendering platform started, so these
/// stay ordinary tests instead of becoming <c>[AvaloniaFact]</c> ones; and the
/// resizing stays somebody else's code rather than the app's own
/// <see cref="Resizer"/>. A fixture that only matched the resampler the app
/// itself uses would prove nothing about surviving a real screen.
///
/// <para>These fixtures are the real recordings the thresholds were tuned
/// against, copied across with the code. Porting the matching without them would
/// mean porting the numbers and nothing that says they are still right.</para>
/// </remarks>
internal static class TestPicture
{
    private static string Path(string name) =>
        System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    /// <summary>One fixture as 32-bit colour, optionally redrawn at another size.</summary>
    /// <param name="size">
    /// How much bigger to draw it, standing in for a screen that draws the game
    /// at that scale — which is the whole point of the size search.
    /// </param>
    public static (byte[] Pixels, int Width, int Height) Colour(string name, double size = 1)
    {
        using SKBitmap decoded = SKBitmap.Decode(Path(name))
            ?? throw new InvalidOperationException($"could not read the fixture {name}");

        // Bgra8888 and opaque, which is the byte order the matching reads and
        // what WPF's Bgr32 gave it: blue, green, red, then alpha. Decoding
        // straight to it avoids a premultiplied result quietly darkening every
        // colour the button reader is about to compare.
        var want = new SKImageInfo(
            Math.Max(1, (int)Math.Round(decoded.Width * size)),
            Math.Max(1, (int)Math.Round(decoded.Height * size)),
            SKColorType.Bgra8888,
            SKAlphaType.Opaque);

        using var resized = new SKBitmap(want);

        decoded.ScalePixels(resized, SKFilterQuality.High);

        return (resized.Bytes, resized.Width, resized.Height);
    }

    /// <summary>One fixture as the brightness picture the matching works on.</summary>
    public static GrayImage Gray(string name, double size = 1)
    {
        (byte[] pixels, int width, int height) = Colour(name, size);

        return GamePicture.ToGray(pixels, width, height);
    }

    /// <summary>
    /// One fixture as its blue channel.
    /// </summary>
    /// <remarks>
    /// The key-letters sheet is read this way rather than through
    /// <see cref="Gray"/>, matching the Windows tests exactly. On a white-on-black
    /// sheet the two agree, but the ported numbers were measured against this
    /// one, so it is not worth quietly changing.
    /// </remarks>
    public static GrayImage Blue(string name)
    {
        (byte[] pixels, int width, int height) = Colour(name);

        var blue = new byte[width * height];
        for (int i = 0; i < blue.Length; i++) blue[i] = pixels[i * 4];

        return new GrayImage(width, height, blue);
    }

    /// <summary>The sheet of key letters the button kits read their key from.</summary>
    public static KeyLetters Letters() => new(Blue("key-letters.png"));
}
