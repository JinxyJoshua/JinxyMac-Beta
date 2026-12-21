using System;
using System.Collections.Generic;
using Xunit;

namespace JinxyMac.Core.Tests;

/// <summary>
/// Choosing which window is the game, and which part of it to look at.
/// </summary>
/// <remarks>
/// Picking the wrong window and cropping to the wrong place both look exactly
/// like every other failure in this feature — nothing is ever recognised — so
/// they are worth pinning here rather than diagnosing from an empty screenshot.
/// </remarks>
public class GameWindowTests
{
    private static WindowRecord Window(
        string owner, int width, int height, int layer = 0, int number = 1) =>
        new(owner, number, layer, 0, 0, width, height);

    // ---- which window ----

    [Fact]
    public void TheGameWindowIsFound()
    {
        var windows = new List<WindowRecord>
        {
            Window("Finder", 800, 600),
            Window("Roblox", 1920, 1080, number: 42),
            Window("Safari", 1200, 900)
        };

        Assert.Equal(42, Assert.IsType<WindowRecord>(GameWindow.Pick(windows)).Number);
    }

    /// <summary>
    /// Roblox has more than one window on screen at once — a small helper and a
    /// menu bar item — and the biggest ordinary one is the game.
    /// </summary>
    [Fact]
    public void TheBiggestRobloxWindowWins()
    {
        var windows = new List<WindowRecord>
        {
            Window("Roblox", 300, 200, number: 1),
            Window("Roblox", 1920, 1080, number: 2),
            Window("Roblox", 400, 300, number: 3)
        };

        Assert.Equal(2, GameWindow.Pick(windows)!.Value.Number);
    }

    /// <summary>A menu or overlay sits above layer 0 and is never the game.</summary>
    [Fact]
    public void AWindowAboveTheOrdinaryLayerIsNotTheGame()
    {
        var windows = new List<WindowRecord>
        {
            Window("Roblox", 2560, 1440, layer: 25, number: 1),
            Window("Roblox", 1280, 720, layer: 0, number: 2)
        };

        Assert.Equal(2, GameWindow.Pick(windows)!.Value.Number);
    }

    [Theory]
    [InlineData(100, 600)]
    [InlineData(600, 50)]
    [InlineData(0, 0)]
    public void ASliverIsNotTheGame(int width, int height)
    {
        Assert.Null(GameWindow.Pick(new[] { Window("Roblox", width, height) }));
    }

    [Fact]
    public void WithNoRobloxThereIsNoGame()
    {
        Assert.Null(GameWindow.Pick(new[] { Window("Finder", 1920, 1080) }));
        Assert.Null(GameWindow.Pick(Array.Empty<WindowRecord>()));
    }

    /// <summary>
    /// The window server reports the application rather than the executable, so
    /// it is "Roblox" here and not Windows' "RobloxPlayerBeta". The client has
    /// shipped under more than one name, so this is matched loosely.
    /// </summary>
    [Theory]
    [InlineData("Roblox", true)]
    [InlineData("RobloxPlayer", true)]
    [InlineData("Roblox Player", true)]
    [InlineData("roblox", true)]
    [InlineData("Finder", false)]
    [InlineData("Discord", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TheGamesNameIsRecognisedHoweverItIsSpelled(string? owner, bool isGame)
    {
        Assert.Equal(isGame, GameWindow.IsRoblox(owner));
    }

    // ---- is it in front ----

    /// <summary>macOS lists windows front to back, so the first one is what you see.</summary>
    [Fact]
    public void TheGameIsInFrontWhenItIsListedFirst()
    {
        Assert.True(GameWindow.IsFront(new[]
        {
            Window("Roblox", 1920, 1080),
            Window("Safari", 1200, 900)
        }));
    }

    [Fact]
    public void SomethingElseInFrontMeansTheGameIsNot()
    {
        Assert.False(GameWindow.IsFront(new[]
        {
            Window("Safari", 1200, 900),
            Window("Roblox", 1920, 1080)
        }));
    }

    /// <summary>
    /// Jinxy's own menu bar item sits above layer 0, and so do menus. Counting
    /// those would stop every kit the moment anybody glanced at one.
    /// </summary>
    [Fact]
    public void AMenuOrOverlayInFrontIsLookedPast()
    {
        Assert.True(GameWindow.IsFront(new[]
        {
            Window("Jinxy", 400, 300, layer: 25),
            Window("Window Server", 1920, 40, layer: 24),
            Window("Roblox", 1920, 1080, layer: 0)
        }));
    }

    /// <summary>A tooltip-sized window is not what anybody is looking at either.</summary>
    [Fact]
    public void ASliverInFrontIsLookedPast()
    {
        Assert.True(GameWindow.IsFront(new[]
        {
            Window("Finder", 60, 20),
            Window("Roblox", 1920, 1080)
        }));
    }

    [Fact]
    public void WithNothingOnScreenNothingIsInFront()
    {
        Assert.False(GameWindow.IsFront(Array.Empty<WindowRecord>()));
    }

    // ---- which part of it ----

    /// <summary>
    /// The same fractions as the Windows build, so a prompt found on one is
    /// found on the other.
    /// </summary>
    [Fact]
    public void TheMiddleIsCentredAndSmallerThanTheWhole()
    {
        (int left, int top, int width, int height) = GameWindow.Middle(1920, 1080);

        Assert.Equal(384, left);
        Assert.Equal(154, top);
        Assert.Equal(1152, width);
        Assert.Equal(771, height);

        // Centred: as much left over on the right as on the left, near enough.
        Assert.InRange(1920 - (left + width), left - 2, left + 2);
    }

    [Fact]
    public void TheMiddleStaysInsideTheGameAtAnySize()
    {
        foreach ((int w, int h) in new[] { (800, 600), (1280, 720), (1920, 1080), (3840, 2160) })
        {
            (int left, int top, int width, int height) = GameWindow.Middle(w, h);

            Assert.InRange(left, 0, w);
            Assert.InRange(top, 0, h);
            Assert.InRange(left + width, 0, w);
            Assert.InRange(top + height, 0, h);
            Assert.True(width > 0 && height > 0);
        }
    }

    // ---- how big the screen draws things ----

    /// <summary>
    /// 2 on every Retina Mac, which is the reason the size search exists: the
    /// prompts were captured where this was 1.
    /// </summary>
    [Theory]
    [InlineData(3840, 1920, 2.0)]
    [InlineData(1920, 1920, 1.0)]
    [InlineData(2880, 1440, 2.0)]
    public void TheBackingScaleIsThePictureOverTheWindow(int captured, int points, double scale)
    {
        Assert.Equal(scale, GameWindow.BackingScale(captured, points), 3);
    }

    /// <summary>
    /// Nonsense in gives 1 rather than a divide by zero or a wild number that
    /// would send the size search somewhere it can never match from.
    /// </summary>
    [Theory]
    [InlineData(1920, 0)]
    [InlineData(1920, -5)]
    public void AnImpossibleWindowReadsAsNoScaling(int captured, int points)
    {
        Assert.Equal(1, GameWindow.BackingScale(captured, points));
    }

    [Fact]
    public void AnAbsurdRatioIsBroughtIntoRange()
    {
        Assert.InRange(GameWindow.BackingScale(100000, 1), 0.5, 4);
        Assert.InRange(GameWindow.BackingScale(1, 100000), 0.5, 4);
    }
}
