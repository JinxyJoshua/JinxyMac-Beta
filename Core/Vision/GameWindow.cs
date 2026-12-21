using System;
using System.Collections.Generic;
using System.Linq;

namespace JinxyMac.Core;

/// <summary>One window as macOS lists it.</summary>
/// <param name="Owner">The application's name, as the window server reports it.</param>
/// <param name="Number">The window id, which is what a capture is asked for.</param>
/// <param name="Layer">0 for an ordinary window. Menus and overlays sit above it.</param>
public readonly record struct WindowRecord(
    string Owner, int Number, int Layer, int X, int Y, int Width, int Height);

/// <summary>
/// Which window to photograph, and which part of it to look at.
/// </summary>
/// <remarks>
/// Pure, and apart from the capture itself, because this is the half that can be
/// checked without a Mac. Picking the wrong window and cropping to the wrong
/// place both produce the same symptom as every other failure here — nothing is
/// ever recognised — and that is a symptom this app has already shipped twice,
/// so it is worth having the decisions testable rather than inferred from a
/// screenshot that came out empty.
/// </remarks>
public static class GameWindow
{
    /// <summary>What the Roblox client calls itself on macOS.</summary>
    /// <remarks>
    /// The window server reports the application, not the executable, so this is
    /// "Roblox" rather than Windows' "RobloxPlayerBeta". Matched loosely because
    /// the client has shipped under more than one of these.
    /// </remarks>
    public static bool IsRoblox(string? owner) =>
        owner != null && owner.Contains("Roblox", StringComparison.OrdinalIgnoreCase);

    /// <summary>Smaller than this is a tooltip or a sliver, not the game.</summary>
    public const int SmallestWidth = 200, SmallestHeight = 150;

    /// <summary>
    /// The game's window, or null when it is not open.
    /// </summary>
    /// <remarks>
    /// The biggest ordinary Roblox window. Roblox has more than one on screen at
    /// once — a tiny off-screen helper, and the menu bar item — and layer 0 plus
    /// the largest area is what tells the game itself from those.
    /// </remarks>
    public static WindowRecord? Pick(IEnumerable<WindowRecord> windows) =>
        windows
            .Where(w => IsRoblox(w.Owner)
                        && w.Layer == 0
                        && w.Width >= SmallestWidth
                        && w.Height >= SmallestHeight)
            .OrderByDescending(w => (long)w.Width * w.Height)
            .Select(w => (WindowRecord?)w)
            .FirstOrDefault();

    /// <summary>
    /// Whether the game is the window in front.
    /// </summary>
    /// <remarks>
    /// macOS lists windows front to back, so the first ordinary one is whatever
    /// the player is actually looking at. Menus and overlays are skipped because
    /// they sit above layer 0 — Jinxy's own menu bar item is one of those, and
    /// counting it would mean the kits stopped the moment anybody glanced at it.
    ///
    /// <para>This is what stops a kit pressing keys into a browser or a chat
    /// window. Nothing presses anything unless the game is in front.</para>
    /// </remarks>
    public static bool IsFront(IEnumerable<WindowRecord> windows)
    {
        foreach (WindowRecord w in windows)
        {
            if (w.Layer != 0) continue;
            if (w.Width < SmallestWidth || w.Height < SmallestHeight) continue;

            return IsRoblox(w.Owner);
        }

        return false;
    }

    /// <summary>
    /// The middle of the game, which is where prompts are and is much quicker to
    /// look at than the whole of it.
    /// </summary>
    /// <remarks>
    /// The same fractions the Windows build uses: three fifths across, five
    /// sevenths down, offset to centre it. Kept identical so a prompt that is
    /// found on one is found on the other.
    /// </remarks>
    public static (int Left, int Top, int Width, int Height) Middle(int width, int height) =>
        (width / 5, height / 7, width * 3 / 5, height * 5 / 7);

    /// <summary>
    /// How many real pixels the screen draws for each point the window is wide.
    /// </summary>
    /// <remarks>
    /// 2 on every Retina Mac, 1 on an external monitor that is not one. This is
    /// what <see cref="SizeFinder"/> starts its search from, and the reason it
    /// has to search at all: the prompts were captured on a screen where this
    /// was 1.
    ///
    /// <para>Worked out by dividing rather than asked for, because the capture
    /// comes back in real pixels while the window is listed in points, and the
    /// ratio between the two is the answer by definition — no API call can
    /// disagree with the picture that actually arrived.</para>
    /// </remarks>
    public static double BackingScale(int capturedWidth, int windowWidthInPoints) =>
        windowWidthInPoints <= 0
            ? 1
            : Math.Clamp((double)capturedWidth / windowWidthInPoints, 0.5, 4);
}
