using System.Collections.Generic;
using System.Text.Json;

namespace JinxyMac.Core;

/// <summary>
/// Everything the user tunes, so a session starts where the last one left off.
/// </summary>
/// <remarks>
/// Deliberately the same shape as the Windows build's file, minus the settings
/// that cannot exist here — registry tweaks, the graphics API selector. Someone
/// moving between the two should find their rates and presets recognisable.
/// </remarks>
public sealed class AppSettings
{
    public double Cps { get; set; } = 10;
    public double Cdc { get; set; } = 50;

    /// <summary>
    /// Hold every click long enough for the game to read it, at the cost of speed.
    /// </summary>
    /// <remarks>
    /// Off since the full-speed engine arrived. It puts a floor under both halves
    /// of every click, which held everybody near 33 a second however high the
    /// slider went — and the engine now keeps both halves long enough to be seen
    /// on its own, up to about 125. Whether it lands more hits in BedWars has
    /// never actually been measured, which is the other reason not to force it on.
    ///
    /// <para>Turned off once for people who already had it on, by
    /// <see cref="Migrate"/>. Turning it back on sticks.</para>
    /// </remarks>
    public bool HitFix { get; set; }

    public bool UltraAccuracy { get; set; }

    /// <summary>Send clicks in pairs from 50 a second, rather than from 125.</summary>
    /// <remarks>
    /// Off by default, and a choice rather than a default because it cuts both
    /// ways: some people find pairs land better, and some games read two clicks
    /// with nothing between them as one press that never ended.
    /// </remarks>
    public bool FastPairs { get; set; }

    /// <summary>Which button the clicker presses. Stored by name, not number.</summary>
    /// <remarks>
    /// A name so a settings file stays readable and a reordered enum cannot
    /// silently change what someone's saved configuration does.
    /// </remarks>
    public string ClickButton { get; set; } = "Left";

    /// <summary>Hold the key to click, rather than pressing once to latch.</summary>
    public bool HoldMode { get; set; }

    public bool Shake { get; set; }
    public double ShakeLeft { get; set; } = 7;
    public double ShakeRight { get; set; } = 9;
    public double ShakeUp { get; set; } = 6;
    public double ShakeDown { get; set; } = 5;
    public double ShakeSpeed { get; set; } = 50;

    /// <summary>Key code of the start/stop hotkey, or -1 for unbound. See <see cref="SchemaVersion"/>.</summary>
    public int HotkeyCode { get; set; } = -1;
    public string HotkeyName { get; set; } = "Not set";

    /// <summary>Starts and stops the clicker and shake together.</summary>
    public int ComboCode { get; set; } = -1;
    public string ComboName { get; set; } = "Not set";

    /// <summary>Clicks at the fixed building rate, ignoring both sliders.</summary>
    public int BuildCode { get; set; } = -1;
    public string BuildName { get; set; } = "Not set";

    /// <summary>Starts and stops a recording.</summary>
    public int RecordCode { get; set; } = -1;
    public string RecordName { get; set; } = "Not set";

    /// <summary>Saves what the replay buffer already holds.</summary>
    public int ReplayCode { get; set; } = -1;
    public string ReplayName { get; set; } = "Not set";

    /// <summary>Turns the auto switcher on and off from inside the game.</summary>
    public int SwitcherHotkeyCode { get; set; } = -1;
    public string SwitcherHotkeyName { get; set; } = "Not set";

    /// <summary>
    /// The version of this file's own shape — specifically, of what a stored
    /// 0 means in the six hotkey-code fields above.
    /// </summary>
    /// <remarks>
    /// Below <see cref="CurrentSchema"/>, a stored 0 in any of those fields
    /// means "unbound" — the only meaning 0 ever had, from back when
    /// <c>kVK_ANSI_A</c>'s collision with that sentinel made A unbindable
    /// outright. At or above <see cref="CurrentSchema"/>, 0 means the A key,
    /// because the sentinel moved to -1 (see <see cref="HotkeyBinding.Unbound"/>)
    /// specifically so 0 could stop being special.
    ///
    /// <see cref="Load"/> migrates a file below <see cref="CurrentSchema"/>
    /// exactly once — rewriting a stored 0 to -1 in each of the six fields,
    /// setting this to <see cref="CurrentSchema"/>, and saving immediately so
    /// the check never has to run again for that file. Migrating on read,
    /// rather than assuming an absent or low version always means "no A
    /// binding to worry about", is what stops someone's already-unbound
    /// hotkey being silently reinterpreted as a bound A the first time this
    /// build opens their old settings file.
    /// </remarks>
    public int SchemaVersion { get; set; }

    /// <remarks>
    /// 2 turned HitFix off once, for the full-speed engine. See
    /// <see cref="HitFix"/>.
    /// </remarks>
    public const int CurrentSchema = 2;

    /// <summary>The first slot the switcher presses — a hotbar key, typed as a single letter or digit.</summary>
    public string SwitcherSlotA { get; set; } = "3";

    /// <summary>The second slot. Typically the one held longer — see <see cref="SwitcherIntervalBMs"/>.</summary>
    public string SwitcherSlotB { get; set; } = "1";

    /// <summary>How long to hold the first slot, before it is raised to whatever the clicker's own rate demands.</summary>
    public int SwitcherIntervalMs { get; set; } = 150;

    /// <summary>How long to hold the second slot.</summary>
    public int SwitcherIntervalBMs { get; set; } = 900;

    /// <summary>How long the game takes to put a weapon in hand — see <see cref="KeyMacro.MinimumDwellMs"/>.</summary>
    public int SwitcherEquipMs { get; set; } = 60;

    /// <summary>
    /// The switcher's own switch, independent of the master hotkeys toggle —
    /// see <see cref="KeyMacro.Enabled"/>'s remarks for why a macro (and the
    /// switcher is one) gets this in addition to the master kill.
    /// </summary>
    public bool SwitcherDisabled { get; set; }

    public int RecordFps { get; set; } = 60;

    public bool ReplayEnabled { get; set; }
    public int ReplaySeconds { get; set; } = 30;

    /// <summary>avfoundation index of the screen to capture, or -1 for the first one found.</summary>
    public int RecordScreen { get; set; } = -1;

    public string AccentColor { get; set; } = "#FF4B52";

    /// <summary>Dark mode. The palette swaps; the accent does not.</summary>
    public bool Dark { get; set; } = true;

    /// <summary>Bare file name of the stored wallpaper, or empty for none.</summary>
    /// <remarks>
    /// A name rather than a path: the file is copied into the settings folder,
    /// so where it came from stops mattering the moment it is chosen.
    /// </remarks>
    public string WallpaperName { get; set; } = "";

    /// <summary>How far the wallpaper is darkened, as a percentage.</summary>
    public int WallpaperDimming { get; set; } = Wallpaper.DefaultDimming;

    public double Opacity { get; set; } = 1.0;

    /// <summary>Where clips go, or empty for the platform default.</summary>
    public string ClipFolder { get; set; } = "";

    /// <summary>Silences every hotkey without unbinding any of them.</summary>
    public bool HotkeysOn { get; set; } = true;

    /// <summary>Show the menu bar item. On Windows this is the notification area.</summary>
    public bool MenuBar { get; set; } = true;

    /// <summary>Look for a newer build when the app opens.</summary>
    public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>The crosshair chosen on the Crosshair page.</summary>
    /// <remarks>
    /// The name rather than a position in the gallery, so reordering the gallery
    /// or adding one of your own cannot silently change which crosshair a
    /// settings file means. Whether it is currently written into Roblox's cursor
    /// files is read from those files, not from here.
    /// </remarks>
    public string CrosshairName { get; set; } = "Green Cross";

    /// <summary>Each crosshair's own size, as a percentage, by name.</summary>
    /// <remarks>
    /// Per crosshair rather than one setting: a dot and a sniper cross want very
    /// different sizes, and switching between them should not mean setting the
    /// slider again every time.
    /// </remarks>
    public Dictionary<string, int> CrosshairSizes { get; set; } = new();

    /// <summary>Crosshairs the user built or imported, shown after the ready-made ones.</summary>
    public List<CustomCrosshair> CustomCrosshairs { get; set; } = new();

    /// <summary>Roll two kits to play together rather than one.</summary>
    public bool KitFusion { get; set; }

    // ---- the crossbow switcher ----

    /// <summary>The hotbar slot the crossbow is in, and the one the sword is in.</summary>
    public string CrossbowSlot { get; set; } = "2";

    public string CrossbowSwordSlot { get; set; } = "1";

    /// <summary>
    /// How long the crossbow is out before the shot, and how long the sword is
    /// back for afterwards.
    /// </summary>
    /// <remarks>
    /// The shipped values are the best ones: together with the shot they make
    /// one shot every 1.33 seconds, just past the game's 1.3 second cooldown.
    /// Faster than that wastes shots. The Windows build had to migrate people
    /// off older numbers; this one starts here, so there is nothing to move.
    /// </remarks>
    public int CrossbowOutMs { get; set; } = CrossbowSwitcher.BestBowMs;

    public int CrossbowSwordMs { get; set; } = CrossbowSwitcher.BestSwordMs;

    /// <summary>Its own hotkey, separate from the clicker's.</summary>
    public int CrossbowHotkeyCode { get; set; } = -1;

    public string CrossbowHotkeyName { get; set; } = "Not set";

    /// <summary>Hold the hotkey to fire, rather than pressing it to latch.</summary>
    public bool CrossbowHold { get; set; }

    /// <summary>Run the clicker alongside it, at whatever rate the sliders say.</summary>
    public bool CrossbowClicks { get; set; } = true;

    /// <summary>
    /// How big this screen draws kit prompts, next to what the system reports.
    /// </summary>
    /// <remarks>
    /// Kept even though which kits were switched on deliberately is not: this is
    /// a fact about the Mac rather than a choice, and relearning it costs a few
    /// seconds of missed prompts at the start of every session. 0 until
    /// something has been recognised once.
    /// </remarks>
    public double KitPromptSize { get; set; }

    /// <summary>The same for ability buttons, which are drawn at their own size.</summary>
    public double KitButtonSize { get; set; }

    /// <summary>How long after Davey's launch to click, in milliseconds.</summary>
    /// <remarks>
    /// Much under 30 risks breaking the cannon before the launch has happened.
    /// </remarks>
    public int CannonAfterMs { get; set; } = CannonBreaker.NormalAfterMs;

    /// <summary>How many clicks to send to break it.</summary>
    public int CannonClicks { get; set; } = CannonBreaker.NormalClicks;

    /// <summary>Whether Void Knight may spend iron, and emeralds.</summary>
    public bool VoidSpendsIron { get; set; } = true;

    public bool VoidSpendsEmeralds { get; set; } = true;

    /// <summary>Flag names written here by importing somebody's preset.</summary>
    /// <remarks>
    /// Recorded because they are in no fixed list in the app, so Restore would
    /// otherwise clear the settings Jinxy offers and leave an imported preset
    /// behind — which is not what putting it back means.
    /// </remarks>
    public List<string> ImportedFlags { get; set; } = new();

    /// <summary>The sidebar order, as page ids.</summary>
    /// <remarks>
    /// Ids rather than names, so renaming what a page is called cannot scramble
    /// the order. Empty means the order the app ships with; see
    /// <c>NavLayout.Reconcile</c> for how this is merged with the pages that
    /// exist now, which is what lets an order saved by an older build survive an
    /// update that adds or removes a page.
    /// </remarks>
    public List<string> NavOrder { get; set; } = new();

    /// <summary>Page ids taken out of the sidebar.</summary>
    public List<string> NavHidden { get; set; } = new();

    /// <summary>Page ids the user renamed, and what to.</summary>
    public Dictionary<string, string> NavLabels { get; set; } = new();

    /// <summary>The league the Scoreboard page opens on, by name.</summary>
    /// <remarks>
    /// Stored as the name rather than the number so that reordering
    /// <see cref="ScoreLeague"/> cannot silently move everybody to a different
    /// sport, which is what storing an enum by its ordinal does.
    /// </remarks>
    public string ScoreLeague { get; set; } = "CollegeFootball";

    /// <summary>Whether the Scoreboard shows only ranked college games.</summary>
    public bool ScoreTop25 { get; set; }

    /// <summary>The highest aim-practice score on this machine.</summary>
    /// <remarks>
    /// One number rather than a table of rounds: the point is having something
    /// to beat, and a history of every round would be a page nobody opens.
    /// </remarks>
    public int AimBest { get; set; }

    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }

    private static string File => SettingsPath.For("settings.json");

    /// <summary>A missing or unreadable file just means defaults.</summary>
    public static AppSettings Load()
    {
        try
        {
            if (!System.IO.File.Exists(File))
            {
                // A missing settings file is the one reliable signal for a
                // brand new install. Someone who has settings and no wallpaper
                // cleared it on purpose, and reinstalling it under them would
                // read as the app deciding for itself. A fresh install has
                // nothing to migrate, so it starts at the current schema
                // rather than at the default 0 — which would otherwise read
                // as needing migration the moment it was ever saved and
                // reloaded.
                return new AppSettings
                {
                    WallpaperName = Wallpaper.InstallDefault(),
                    SchemaVersion = CurrentSchema
                };
            }

            AppSettings settings = JsonSerializer.Deserialize<AppSettings>(System.IO.File.ReadAllText(File))
                                    ?? new AppSettings();

            // A file with no "schemaVersion" member deserializes with the
            // property at its default, 0 — below CurrentSchema, so this
            // always catches every settings file written before this
            // feature shipped. See SchemaVersion's remarks for why the
            // rewrite happens here, once, rather than being guessed at.
            if (settings.SchemaVersion < CurrentSchema) settings.Migrate();

            return settings;
        }
        catch
        {
            // Same reasoning as the missing-file path above: a fresh set of
            // defaults has nothing to migrate, so it starts at the current
            // schema. Leaving SchemaVersion at its default of 0 here would
            // make the next launch "migrate" a hotkey the user binds against
            // these defaults — including A, HotkeyCode 0 — right back to -1,
            // silently unbinding it the first time a corrupt or unreadable
            // file is replaced by a real one.
            return new AppSettings { SchemaVersion = CurrentSchema };
        }
    }

    /// <summary>
    /// Rewrites a pre-migration stored 0 to -1 in each hotkey-code field, then
    /// saves so this never has to run again for this file. See
    /// <see cref="SchemaVersion"/> for why this exists at all.
    /// </summary>
    private void Migrate()
    {
        // Step 1: the hotkey sentinel moved from 0 to -1, so a stored 0 written
        // before that meant "unbound" and has to be rewritten to say so.
        if (SchemaVersion < 1)
        {
            if (HotkeyCode == 0) HotkeyCode = -1;
            if (ComboCode == 0) ComboCode = -1;
            if (BuildCode == 0) BuildCode = -1;
            if (RecordCode == 0) RecordCode = -1;
            if (ReplayCode == 0) ReplayCode = -1;
            if (SwitcherHotkeyCode == 0) SwitcherHotkeyCode = -1;
        }

        // Step 2: HitFix off, once. It held everybody near 33 clicks a second,
        // and the engine keeps a click readable on its own now. Once rather than
        // every launch, so somebody who turns it back on keeps it on.
        if (SchemaVersion < 2) HitFix = false;

        SchemaVersion = CurrentSchema;
        Save();
    }

    public void Save()
    {
        try
        {
            SettingsPath.WriteAtomic(File,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Losing a preference is not worth taking the app down for.
        }
    }
}
