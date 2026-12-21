namespace JinxyMac.Core;

/// <summary>
/// Translates a typed letter or digit into the running platform's own key
/// code — a CGKeyCode on macOS, a Windows virtual-key code on Windows.
/// </summary>
/// <remarks>
/// Plain C#, deliberately: <c>Core/</c> has no Avalonia dependency and this
/// must not give it one. The two platforms number the same keys completely
/// differently — see <see cref="Mac"/> for the proof — so anything that used
/// to write <c>(int)someChar</c> and call it a key code was only ever correct
/// on Windows, and only by coincidence.
/// </remarks>
public static class KeyCodes
{
    /// <summary>
    /// The keys the kit macros watch for that are not letters or digits.
    /// </summary>
    /// <remarks>
    /// Chat is opened with a slash and left with Return, Escape or a click, and
    /// nothing presses while it is open. These are macOS key codes, which is
    /// where the kit macros run; the Windows numbers are given too so the same
    /// code can be exercised on this side.
    /// </remarks>
    public static int Slash => OperatingSystem.IsMacOS() ? 44 : 0xBF;

    public static int Return => OperatingSystem.IsMacOS() ? 36 : 0x0D;

    public static int Escape => OperatingSystem.IsMacOS() ? 53 : 0x1B;

    /// <summary>
    /// Where mouse buttons start, above every key code.
    /// </summary>
    /// <remarks>
    /// Buttons live above the key codes rather than among them, so one int can
    /// carry either. Defined here rather than in the hotkey watcher that uses it
    /// most, because the kit macros need the same number and Core cannot depend
    /// on the engine — the watcher names through to this one, so there is a
    /// single definition instead of two that are meant to match.
    /// </remarks>
    public const int MouseBase = 1000;

    /// <summary>The left mouse button, which also closes chat.</summary>
    public const int LeftMouse = MouseBase;

    /// <summary>The running platform's key code for a typed letter or digit, or null.</summary>
    public static int? For(char letterOrDigit)
    {
        if (OperatingSystem.IsMacOS()) return Mac(letterOrDigit);

        char upper = char.ToUpperInvariant(letterOrDigit);

        // Windows' virtual-key codes for letters and digits equal their
        // uppercase ASCII value — VK_A is 0x41, same as 'A'; VK_1 is 0x31,
        // same as '1'. That is a coincidence of the Win32 design, not a rule
        // this class is applying: nothing about a key code has to equal the
        // character printed on the key, and macOS's own codes (see Mac
        // below) prove it doesn't in general. This coincidence is exactly
        // what let a bare `(int)c` pass for a "virtual key code" for as long
        // as it did.
        return char.IsLetterOrDigit(upper) ? upper : null;
    }

    /// <summary>
    /// The macOS table on its own, so it can be proven correct in a test that
    /// runs anywhere — not only on a Mac, which nobody on this project has on
    /// their desk.
    /// </summary>
    /// <remarks>
    /// Copied from, and must be kept in step with, the letter and digit
    /// entries of <c>Engine/MacHotkeyWatcher.cs</c>'s <c>Name(int)</c> switch
    /// — inverted from code-to-name back to name-to-code. Not computed: the
    /// hardware order is neither alphabetical nor numeric (5 and 6 really are
    /// swapped — code 23 is "5", code 22 is "6"), so a formula would be wrong
    /// exactly where getting it right mattered.
    /// </remarks>
    internal static int? Mac(char letterOrDigit) => char.ToUpperInvariant(letterOrDigit) switch
    {
        // Letters.
        'A' => 0, 'B' => 11, 'C' => 8, 'D' => 2, 'E' => 14, 'F' => 3,
        'G' => 5, 'H' => 4, 'I' => 34, 'J' => 38, 'K' => 40, 'L' => 37,
        'M' => 46, 'N' => 45, 'O' => 31, 'P' => 35, 'Q' => 12, 'R' => 15,
        'S' => 1, 'T' => 17, 'U' => 32, 'V' => 9, 'W' => 13, 'X' => 7,
        'Y' => 16, 'Z' => 6,

        // Digits. Not in order in the hardware, and 5 and 6 really are swapped.
        '0' => 29, '1' => 18, '2' => 19, '3' => 20, '4' => 21, '5' => 23,
        '6' => 22, '7' => 26, '8' => 28, '9' => 25,

        _ => null
    };
}
