using Xunit;

namespace JinxyMac.Core.Tests;

/// <summary>Whether a started run should be clicking this moment.</summary>
public class ClickGateTests
{
    /// <summary>Nothing to gate: not in Hold mode, so a run that started runs.</summary>
    [Fact]
    public void OutsideHoldModeARunAlwaysClicks()
    {
        Assert.True(ClickGate.IsOpen(
            holdMode: false, clickKeyDown: false,
            startedByAnotherKey: false, forCrossbow: false, jinxyInFront: false));
    }

    [Fact]
    public void InHoldModeTheClickKeyHasToBeHeld()
    {
        Assert.False(ClickGate.IsOpen(true, clickKeyDown: false, false, false, false));
        Assert.True(ClickGate.IsOpen(true, clickKeyDown: true, false, false, false));
    }

    /// <summary>
    /// The bug this fixes. Shake, building and the switcher each have a key of
    /// their own, and in Hold mode they were also waiting on the click key —
    /// which nobody was holding, so they did nothing at all.
    /// </summary>
    [Fact]
    public void ARunStartedByAnotherKeyDoesNotWaitForTheClickKey()
    {
        Assert.True(ClickGate.IsOpen(
            holdMode: true, clickKeyDown: false,
            startedByAnotherKey: true, forCrossbow: false, jinxyInFront: false));
    }

    /// <summary>
    /// A run started with the crossbow has nothing to shoot while Jinxy itself
    /// is the window in front.
    /// </summary>
    [Fact]
    public void ACrossbowRunPausesWhileJinxyIsInFront()
    {
        Assert.False(ClickGate.IsOpen(false, false, true, forCrossbow: true, jinxyInFront: true));
        Assert.True(ClickGate.IsOpen(false, false, true, forCrossbow: true, jinxyInFront: false));
    }

    /// <summary>
    /// Only the crossbow cares which window is in front. An ordinary run keeps
    /// going — somebody reading the clicker page while it runs is normal.
    /// </summary>
    [Fact]
    public void AnOrdinaryRunDoesNotCareWhichWindowIsInFront()
    {
        Assert.True(ClickGate.IsOpen(false, false, false, forCrossbow: false, jinxyInFront: true));
    }

    /// <summary>
    /// Being in front does not rescue a Hold-mode run with nothing holding it:
    /// the two rules are separate and both have to pass.
    /// </summary>
    [Fact]
    public void BothRulesHaveToPass()
    {
        Assert.False(ClickGate.IsOpen(
            holdMode: true, clickKeyDown: false, startedByAnotherKey: false,
            forCrossbow: true, jinxyInFront: false));
    }
}
