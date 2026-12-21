using System;
using JinxyMac.Core;

namespace JinxyMac.Engine;

/// <summary>
/// The game as the watcher sees it: a brightness picture, taken on demand.
/// </summary>
/// <remarks>
/// What <see cref="AutoKitWatcher"/> asks for every look. It joins the macOS
/// capture to the matching, and it is where the two buffers live — the picture
/// is drawn over on each look rather than allocated, because this runs several
/// times a second and would otherwise make megabytes for the collector to clear
/// up while a game is trying to use the machine.
/// </remarks>
public sealed class MacGameView
{
    private GrayImage? _whole;
    private GrayImage? _middle;

    /// <summary>How wide the game's window is in points, from the last picture.</summary>
    /// <remarks>
    /// Kept so the scale can be worked out from the picture that actually
    /// arrived rather than asked for separately, where the two could disagree.
    /// </remarks>
    public int PointsWide { get; private set; }

    /// <summary>How big this screen draws the game, from the last picture.</summary>
    public double Scale { get; private set; } = 1;

    /// <summary>Whether the last look found the game at all.</summary>
    public bool SeesGame { get; private set; }

    /// <param name="wide">
    /// The whole window, or only the middle of it. The middle is much quicker and
    /// is where prompts normally are; the watcher asks for the whole thing once
    /// prompts are being drawn big enough to fall outside it.
    /// </param>
    public GrayImage? Look(bool wide)
    {
        if (MacCapture.Take() is not { } shot)
        {
            SeesGame = false;
            return null;
        }

        SeesGame = true;
        PointsWide = shot.PointsWide;
        Scale = GameWindow.BackingScale(shot.Width, shot.PointsWide);

        (int left, int top, int width, int height) = wide
            ? (0, 0, shot.Width, shot.Height)
            : Middle(shot.Width, shot.Height);

        if (width <= 0 || height <= 0) return null;

        // The whole picture is converted, then cropped, rather than cropping the
        // colour first: the conversion is the vectorised part, and running it
        // over one contiguous run is quicker than over a window of rows even
        // when that window is smaller.

        GrayImage gray = Reuse(ref _whole, shot.Width, shot.Height);
        GamePicture.FillGray(shot.Pixels, gray.Pixels);

        if (wide) return gray;

        GrayImage part = Reuse(ref _middle, width, height);

        for (int y = 0; y < height; y++)
            Array.Copy(gray.Pixels, (top + y) * shot.Width + left, part.Pixels, y * width, width);

        return part;
    }

    /// <summary>
    /// The middle of a captured picture.
    /// </summary>
    /// <remarks>
    /// Worked out on the picture's own pixels rather than the window's points, so
    /// it lands in the same place whatever the screen scales by — which on a
    /// Retina Mac is the difference between the middle of the game and its top
    /// left quarter.
    /// </remarks>
    private static (int Left, int Top, int Width, int Height) Middle(int width, int height) =>
        GameWindow.Middle(width, height);

    private static GrayImage Reuse(ref GrayImage? held, int width, int height)
    {
        if (held is { } kept && kept.Width == width && kept.Height == height) return kept;

        held = new GrayImage(width, height, new byte[width * height]);
        return held;
    }
}
