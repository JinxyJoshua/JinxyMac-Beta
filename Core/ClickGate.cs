namespace JinxyMac.Core;

/// <summary>Whether a run that has been started should be clicking this moment.</summary>
/// <remarks>
/// The whole rule in one place, because it used to be spread across every caller
/// and they did not agree. In Hold mode the shake, building and switch keys each
/// start a run of their own, and each was also waiting on the main click key
/// being held — which nobody was holding, so those runs did nothing at all.
///
/// <para>Ported from the Windows build unchanged apart from the namespace.</para>
/// </remarks>
public static class ClickGate
{
    /// <param name="holdMode">The clicker is set to click only while its key is held.</param>
    /// <param name="clickKeyDown">Whether that key is held.</param>
    /// <param name="startedByAnotherKey">
    /// Shake, building or the switcher. Each has a key of its own that ends the
    /// run, and nobody holds the click key as well.
    /// </param>
    /// <param name="forCrossbow">
    /// Started alongside the crossbow, which its card can do with the mouse on it.
    /// </param>
    /// <param name="jinxyInFront">
    /// Jinxy is the window in front, where the crossbow has nothing to shoot.
    /// </param>
    public static bool IsOpen(
        bool holdMode, bool clickKeyDown, bool startedByAnotherKey,
        bool forCrossbow, bool jinxyInFront) =>
        (!holdMode || clickKeyDown || startedByAnotherKey) && !(forCrossbow && jinxyInFront);
}
