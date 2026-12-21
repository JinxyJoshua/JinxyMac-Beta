using System;
using System.Collections.Generic;
using System.Linq;

namespace JinxyMac.Core;

/// <summary>One value a setting can have. No values means it is left to Roblox.</summary>
public sealed record FlagChoice(string Label, params string[] Values);

/// <summary>One thing a player can change, and the flags behind it.</summary>
/// <param name="Names">
/// The flags this setting writes. More than one where they only work together,
/// so half a pair cannot be set on its own.
/// </param>
public sealed record FlagSetting(
    string Title, string Hint, IReadOnlyList<string> Names, IReadOnlyList<FlagChoice> Choices)
{
    /// <summary>The flags a choice writes. Empty for "Roblox default".</summary>
    public IReadOnlyList<FastFlag> Flags(int choice) =>
        choice < 0 || choice >= Choices.Count
            ? Array.Empty<FastFlag>()
            : Choices[choice].Values.Select((v, i) => new FastFlag(Names[i], v, Title)).ToList();
}

/// <summary>
/// Every flag Roblox lets players set, as settings with names that mean something.
/// </summary>
/// <remarks>
/// The page used to offer one button that applied a fixed bundle. This is the
/// same flags as separate choices, so somebody can turn the textures down
/// without also freezing the lighting.
///
/// <para>Flags that only work together are one setting — the texture override
/// needs its "enabled" flag, and setting one without the other does nothing at
/// all. Anything outside <see cref="RobloxFastFlags.Allowlist"/> is ignored by
/// the game, so it is not offered here; a test enforces that.</para>
///
/// <para>Ported from the Windows build, minus the settings that mean nothing on
/// a Mac: the Direct3D, Vulkan and OpenGL backend choices, and what Alt+Enter
/// does.</para>
/// </remarks>
public static class FlagSettings
{
    private static readonly FlagChoice RobloxDefault = new("Roblox default");

    public static IReadOnlyList<FlagSetting> All { get; } = new[]
    {
        Setting("Textures", "How sharp surfaces look",
            new[] { "DFFlagTextureQualityOverrideEnabled", "DFIntTextureQualityOverride" },
            new FlagChoice("Lowest", "True", "0"), new FlagChoice("Low", "True", "1"),
            new FlagChoice("Medium", "True", "2"), new FlagChoice("High", "True", "3")),

        Setting("Render quality", "Overall detail and draw distance",
            new[] { "DFIntDebugFRMQualityLevelOverride" },
            new FlagChoice("1 (most frames)", "1"), new FlagChoice("5", "5"),
            new FlagChoice("10", "10"), new FlagChoice("15", "15"),
            new FlagChoice("21 (best looking)", "21")),

        Setting("Anti-aliasing", "Smooths jagged edges",
            new[] { "FIntDebugForceMSAASamples" },
            new FlagChoice("Off", "1"), new FlagChoice("2x", "2"), new FlagChoice("4x", "4")),

        Setting("Part detail", "How soon builds and models switch to simple shapes",
            new[]
            {
                "DFIntCSGLevelOfDetailSwitchingDistance",
                "DFIntCSGLevelOfDetailSwitchingDistanceL12",
                "DFIntCSGLevelOfDetailSwitchingDistanceL23",
                "DFIntCSGLevelOfDetailSwitchingDistanceL34"
            },
            new FlagChoice("Always simple (most frames)", "0", "0", "0", "0")),

        Setting("Grass", "Grass on terrain",
            new[] { "FIntFRMMaxGrassDistance", "FIntFRMMinGrassDistance" },
            new FlagChoice("Off", "0", "0")),

        Setting("Grass movement", "Grass swaying",
            new[] { "FIntGrassMovementReducedMotionFactor" },
            new FlagChoice("Still", "0")),

        Setting("Sky", "Games with their own sky may ignore this",
            new[] { RobloxFastFlags.SkyGrayFlag },
            new FlagChoice("Plain grey", "True")),

        Setting("Lighting updates", "Frozen stops moving lights and shadows updating",
            new[] { "DFFlagDebugPauseVoxelizer" },
            new FlagChoice("Frozen", "True")),

        Setting("Display scaling", "Off can help on a Retina screen",
            new[] { "DFFlagDisableDPIScale" },
            new FlagChoice("Off", "True"))
    };

    private static FlagSetting Setting(
        string title, string hint, string[] names, params FlagChoice[] choices) =>
        new(title, hint, names, choices.Prepend(RobloxDefault).ToList());

    /// <summary>
    /// Which choice the file holds, or -1 for a value that is none of them.
    /// </summary>
    /// <remarks>
    /// -1 rather than falling back to the default, because somebody may have set
    /// these by hand or from a preset, and showing "Roblox default" over a value
    /// that is not the default would be a lie the next press would overwrite.
    /// </remarks>
    public static int Current(FlagSetting setting, IReadOnlyDictionary<string, string> file)
    {
        if (!setting.Names.Any(file.ContainsKey)) return 0;

        for (int i = 1; i < setting.Choices.Count; i++)
            if (setting.Flags(i).All(f => file.TryGetValue(f.Name, out string? v)
                                          && string.Equals(v, f.Value, StringComparison.OrdinalIgnoreCase)))
                return i;

        return -1;
    }

    /// <summary>Every flag any of these settings can write.</summary>
    public static IReadOnlyList<string> EveryName { get; } =
        All.SelectMany(s => s.Names).Distinct(StringComparer.Ordinal).ToList();
}
