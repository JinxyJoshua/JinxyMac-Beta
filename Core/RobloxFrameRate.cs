using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace JinxyMac.Core;

/// <summary>
/// Roblox's own frame-rate ceiling, which it keeps in its settings file.
/// </summary>
/// <remarks>
/// This is the setting that actually works, and it replaces the FastFlag that
/// does not. <c>DFIntTaskSchedulerTargetFps</c> has been off Roblox's allowlist
/// since September 2025 and is ignored in silence — see
/// <see cref="RobloxFastFlags.DeadFlags"/>. <c>FramerateCap</c> is a different
/// thing entirely: it is what Roblox's own "Maximum Frame Rate" menu writes, so
/// setting it is choosing that menu item from outside the game rather than
/// overriding anything.
///
/// <para>Two things make it much better than the flag was. It lives in
/// <c>~/Library/Roblox</c>, outside <c>Roblox.app</c>, so it needs none of the
/// App Management permission that everything on the rest of that page needs (see
/// <see cref="FlagAccess"/>). And it is read by the client rather than filtered
/// by it, so it does something.</para>
///
/// <para>Nothing here injects anything or touches the game's memory. It reads
/// and writes one number in one XML file.</para>
/// </remarks>
public sealed class RobloxFrameRate
{
    private readonly string _folder;
    private readonly Func<bool> _robloxRunning;

    /// <param name="folder">Where the settings file is. Defaults to Roblox's own.</param>
    /// <param name="robloxRunning">
    /// Whether the game is open. Passed in so this can be tested at all: the real
    /// check reads the process list, which made the tests depend on whether
    /// somebody happened to have Roblox open on the machine running them — and
    /// on the machine this was written on, somebody did.
    /// </param>
    public RobloxFrameRate(string? folder = null, Func<bool>? robloxRunning = null)
    {
        _folder = folder ?? DefaultFolder;
        _robloxRunning = robloxRunning ?? RobloxRunning;
    }

    /// <summary>Where the Mac client keeps its settings.</summary>
    public static string DefaultFolder =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Roblox");

    private const string BackupSuffix = ".jinxybak";

    /// <summary>Above any display's refresh, for an effectively uncapped target.</summary>
    /// <remarks>
    /// Matches the Windows build. Roblox's physics steps at most 240 times a
    /// second, so a game can misbehave above that — which is why 240 is offered
    /// as its own choice rather than this being the only way up.
    /// </remarks>
    public const int Unlimited = 9999;

    /// <summary>The choices the page offers, in order.</summary>
    public static int[] Choices { get; } = { 60, 120, 144, 240, Unlimited };

    /// <summary>
    /// The settings file, or null when Roblox has never written one.
    /// </summary>
    /// <remarks>
    /// Found by pattern rather than by the exact name. The file is
    /// <c>GlobalBasicSettings_13.xml</c> today, and the 13 is a version that has
    /// moved before — hard-coding it would mean this silently stopped working
    /// the day it moves again, which is the failure this app has already shipped
    /// once.
    /// </remarks>
    public string? FindSettingsFile()
    {
        if (!Directory.Exists(_folder)) return null;

        try
        {
            return new DirectoryInfo(_folder)
                .GetFiles("GlobalBasicSettings_*.xml")
                .Where(f => !f.Name.EndsWith(BackupSuffix, StringComparison.Ordinal))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => f.FullName)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public bool RobloxFound => FindSettingsFile() != null;

    /// <summary>Why the last write failed, if one did.</summary>
    public FlagAccessReport? LastFailure { get; private set; }

    /// <summary>
    /// The cap Roblox is set to, or null if it cannot be read.
    /// </summary>
    public int? Current()
    {
        string? path = FindSettingsFile();
        if (path == null) return null;

        try
        {
            return ReadCap(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Sets the cap.
    /// </summary>
    /// <remarks>
    /// Written only while Roblox is closed. The client holds these settings in
    /// memory and writes them out when it exits, so a change made while it is
    /// running is overwritten the moment the player quits — which looks exactly
    /// like the setting not working.
    /// </remarks>
    /// <returns>False when it could not be written; see <see cref="LastFailure"/>.</returns>
    public bool Set(int fps)
    {
        string? path = FindSettingsFile();

        if (path == null)
        {
            LastFailure = new FlagAccessReport(FlagAccess.NoRoblox);
            return false;
        }

        if (_robloxRunning())
        {
            LastFailure = new FlagAccessReport(FlagAccess.Locked, _folder);
            return false;
        }

        try
        {
            string xml = File.ReadAllText(path);

            string? updated = ReplaceCap(xml, fps);

            if (updated == null)
            {
                // No such line to replace. Roblox writes it once the frame-rate
                // menu has been touched, so saying that is more use than failing
                // silently or inventing a line in a file whose shape is Roblox's.
                LastFailure = new FlagAccessReport(
                    FlagAccess.Unknown, _folder,
                    "Roblox has not written a frame-rate setting yet.");

                return false;
            }

            string backup = path + BackupSuffix;
            if (!File.Exists(backup)) File.Copy(path, backup);

            File.WriteAllText(path, updated);

            LastFailure = null;
            return true;
        }
        catch (Exception error)
        {
            LastFailure = FlagAccessReport.From(error, _folder);
            return false;
        }
    }

    /// <summary>Puts the file back as it was before this app first touched it.</summary>
    public bool Restore()
    {
        string? path = FindSettingsFile();

        if (path == null)
        {
            LastFailure = new FlagAccessReport(FlagAccess.NoRoblox);
            return false;
        }

        if (_robloxRunning())
        {
            LastFailure = new FlagAccessReport(FlagAccess.Locked, _folder);
            return false;
        }

        try
        {
            string backup = path + BackupSuffix;
            if (!File.Exists(backup)) return false;

            File.Copy(backup, path, overwrite: true);
            File.Delete(backup);

            LastFailure = null;
            return true;
        }
        catch (Exception error)
        {
            LastFailure = FlagAccessReport.From(error, _folder);
            return false;
        }
    }

    /// <summary>Whether this app has changed the file and not put it back.</summary>
    public bool Applied()
    {
        string? path = FindSettingsFile();

        return path != null && File.Exists(path + BackupSuffix);
    }

    /// <summary>
    /// Whether Roblox is running right now.
    /// </summary>
    /// <remarks>
    /// Checked by process name, which is what the client is called on macOS. A
    /// failure to look reads as "not running" rather than blocking the setting:
    /// the worst case is a write the client then overwrites, which the page
    /// already warns about.
    /// </remarks>
    public static bool RobloxRunning()
    {
        try
        {
            return Process.GetProcessesByName("RobloxPlayer").Length > 0
                   || Process.GetProcessesByName("RobloxPlayerBeta").Length > 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    // ---- the file itself, as pure text ----

    /// <summary>
    /// The frame-rate line Roblox writes.
    /// </summary>
    /// <remarks>
    /// Matched loosely on purpose — any spacing, and a negative value, because
    /// the file is Roblox's to format and has used more than one spelling.
    /// </remarks>
    private static readonly Regex CapLine = new(
        @"(<int\s+name\s*=\s*""FramerateCap""\s*>)\s*(-?\d+)\s*(</int>)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>The cap in a settings file's text, or null if there is not one.</summary>
    public static int? ReadCap(string? xml)
    {
        if (string.IsNullOrEmpty(xml)) return null;

        Match m = CapLine.Match(xml);

        return m.Success && int.TryParse(m.Groups[2].Value, out int fps) ? fps : null;
    }

    /// <summary>
    /// The same text with a new cap in it, or null when there is no cap line.
    /// </summary>
    /// <remarks>
    /// Only the number is replaced, and only on that one line. The rest of the
    /// file is every other graphics setting the player has chosen, and rewriting
    /// it from a parsed model would risk losing something that was never this
    /// app's to touch.
    /// </remarks>
    public static string? ReplaceCap(string? xml, int fps)
    {
        if (string.IsNullOrEmpty(xml)) return null;
        if (!CapLine.IsMatch(xml)) return null;

        int clamped = Math.Clamp(fps, 1, Unlimited);

        return CapLine.Replace(xml, m => m.Groups[1].Value + clamped + m.Groups[3].Value, 1);
    }

    /// <summary>How a cap reads on the page.</summary>
    public static string Label(int fps) => fps >= Unlimited ? "Unlimited" : fps.ToString();
}
