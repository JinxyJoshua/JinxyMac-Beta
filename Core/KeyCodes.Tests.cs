using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace JinxyMac.Core.Tests;

/// <summary>
/// The letter/digit -&gt; platform key code table, and the macOS table
/// specifically, proven here rather than only on hardware nobody on this
/// project has on their desk.
/// </summary>
public class KeyCodesTests
{
    /// <summary>
    /// Mirrors Engine/MacHotkeyWatcher.cs's Name(int) switch, inverted. '5'
    /// and '6' are asserted separately because the hardware really does swap
    /// them — a copy-paste or an "obvious" formula would get exactly these two
    /// wrong while everything else happened to look right.
    /// </summary>
    [Theory]
    [InlineData('1', 18)]
    [InlineData('2', 19)]
    [InlineData('R', 15)]
    [InlineData('5', 23)]
    [InlineData('6', 22)]
    public void MacTableMatchesMacHotkeyWatchersNameSwitch(char typed, int expected)
    {
        Assert.Equal(expected, KeyCodes.Mac(typed));
    }

    /// <summary>
    /// 'A' is kVK_ANSI_A, code 0 — no longer refused now that
    /// HotkeyBinding.Unbound's sentinel moved to -1 and stopped colliding
    /// with it.
    /// </summary>
    [Fact]
    public void MacTableGivesAItsRealCode()
    {
        Assert.Equal(0, KeyCodes.Mac('A'));
    }

    /// <summary>
    /// For('A') must dispatch to the macOS table's 0 when running on macOS —
    /// same pattern as ForReturnsTheRunningPlatformsOwnValue, computing the
    /// expected value from the platform actually running this suite rather
    /// than hard-coding an assumption a non-Mac CI machine would fail on.
    /// </summary>
    [Fact]
    public void ForGivesAItsMacCodeOfZeroOnMacOS()
    {
        int? expected = OperatingSystem.IsMacOS() ? 0 : (int)'A';

        Assert.Equal(expected, KeyCodes.For('A'));
    }

    [Fact]
    public void MacTableIsCaseInsensitive()
    {
        Assert.Equal(KeyCodes.Mac('R'), KeyCodes.Mac('r'));
    }

    [Fact]
    public void MacTableRefusesWhatItDoesNotCover()
    {
        Assert.Null(KeyCodes.Mac('!'));
    }

    /// <summary>
    /// Proves For() actually dispatches to the platform it is running on,
    /// rather than only ever exercising one branch in this suite.
    /// </summary>
    [Fact]
    public void ForReturnsTheRunningPlatformsOwnValue()
    {
        int? expected = OperatingSystem.IsMacOS() ? KeyCodes.Mac('R') : (int)'R';

        Assert.Equal(expected, KeyCodes.For('R'));
    }

    [Fact]
    public void ForIsCaseInsensitive()
    {
        Assert.Equal(KeyCodes.For('R'), KeyCodes.For('r'));
    }

    [Fact]
    public void ForRefusesWhatItDoesNotCover()
    {
        Assert.Null(KeyCodes.For('!'));
    }

    // ---- the keys chat is opened and left with ----

    /// <summary>
    /// Mouse buttons sit above every key code, so one int can carry either
    /// without the two ever meaning the same thing.
    /// </summary>
    [Fact]
    public void MouseButtonsAreNumberedAboveEveryKey()
    {
        for (char c = 'A'; c <= 'Z'; c++)
            Assert.True(KeyCodes.For(c) < KeyCodes.MouseBase);

        Assert.True(KeyCodes.Slash < KeyCodes.MouseBase);
        Assert.True(KeyCodes.Return < KeyCodes.MouseBase);
        Assert.True(KeyCodes.Escape < KeyCodes.MouseBase);
        Assert.Equal(KeyCodes.MouseBase, KeyCodes.LeftMouse);
    }

    /// <summary>
    /// Four different keys. The chat guard watches all of them, and two that
    /// were accidentally the same number would mean it never noticed chat
    /// closing — so every kit would stay paused for the rest of the session.
    /// </summary>
    [Fact]
    public void TheChatKeysAreAllDifferent()
    {
        int[] keys = { KeyCodes.Slash, KeyCodes.Return, KeyCodes.Escape, KeyCodes.LeftMouse };

        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    /// <summary>
    /// And none of them collides with a letter or digit, which the kits press.
    /// A kit whose key read as Escape would stop the chat guard every time it
    /// fired.
    /// </summary>
    [Fact]
    public void TheChatKeysAreNotAlsoLettersOrDigits()
    {
        var typed = new HashSet<int>();

        for (char c = 'A'; c <= 'Z'; c++)
            if (KeyCodes.For(c) is { } code) typed.Add(code);

        for (char c = '0'; c <= '9'; c++)
            if (KeyCodes.For(c) is { } code) typed.Add(code);

        Assert.DoesNotContain(KeyCodes.Slash, typed);
        Assert.DoesNotContain(KeyCodes.Return, typed);
        Assert.DoesNotContain(KeyCodes.Escape, typed);
        Assert.DoesNotContain(KeyCodes.LeftMouse, typed);
    }
}
