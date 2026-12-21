using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace JinxyMac.Core.Tests;

/// <summary>
/// Roblox's settings offered one at a time, rather than as one bundle.
/// </summary>
public class FlagSettingsTests
{
    /// <summary>
    /// The guard that matters, and the one the frame-rate flag needed: Roblox
    /// ignores anything off its approved list in silence, so offering such a
    /// setting would be a control that does nothing and says nothing.
    /// </summary>
    [Fact]
    public void EverySettingWritesOnlyFlagsRobloxWillActOn()
    {
        List<string> ignored = FlagSettings.EveryName
            .Where(name => !RobloxFastFlags.Allowlist.Contains(name))
            .ToList();

        Assert.True(ignored.Count == 0,
            "Roblox ignores these, so offering them promises nothing: " + string.Join(", ", ignored));
    }

    /// <summary>
    /// The Direct3D, Vulkan and OpenGL choices are on Roblox's list but mean
    /// nothing on a Mac, and neither does Alt+Enter. They must not have come
    /// across in the port.
    /// </summary>
    [Fact]
    public void NothingWindowsOnlyIsOffered()
    {
        foreach (string name in FlagSettings.EveryName)
        {
            Assert.DoesNotContain("PreferD3D11", name);
            Assert.DoesNotContain("PreferVulkan", name);
            Assert.DoesNotContain("PreferOpenGL", name);
            Assert.DoesNotContain("AltEnter", name);
        }
    }

    [Fact]
    public void EverySettingIsUsableAndSaysWhatItDoes()
    {
        Assert.NotEmpty(FlagSettings.All);

        foreach (FlagSetting s in FlagSettings.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            Assert.False(string.IsNullOrWhiteSpace(s.Hint));
            Assert.NotEmpty(s.Names);

            // The default, plus at least one thing to change it to.
            Assert.True(s.Choices.Count >= 2, s.Title);
            Assert.Empty(s.Choices[0].Values);

            // Every other choice gives a value for every flag it drives, or it
            // would write half a setting.
            foreach (FlagChoice c in s.Choices.Skip(1))
                Assert.Equal(s.Names.Count, c.Values.Length);
        }
    }

    [Fact]
    public void NoTwoSettingsShareAFlag()
    {
        Assert.Equal(
            FlagSettings.All.SelectMany(s => s.Names).Count(),
            FlagSettings.EveryName.Count);
    }

    [Fact]
    public void NoTwoSettingsShareATitle()
    {
        Assert.Equal(
            FlagSettings.All.Count,
            FlagSettings.All.Select(s => s.Title).Distinct().Count());
    }

    // ---- what a choice writes ----

    [Fact]
    public void TheDefaultWritesNothing()
    {
        foreach (FlagSetting s in FlagSettings.All)
            Assert.Empty(s.Flags(0));
    }

    /// <summary>
    /// The texture override needs its own "enabled" flag: setting the level
    /// without it does nothing whatsoever, which is why they are one setting.
    /// </summary>
    [Fact]
    public void ASettingWritesEveryFlagItNeedsAtOnce()
    {
        FlagSetting textures = FlagSettings.All.First(s => s.Title == "Textures");

        IReadOnlyList<FastFlag> flags = textures.Flags(1);

        Assert.Equal(2, flags.Count);
        Assert.Equal("True", flags.First(f => f.Name == "DFFlagTextureQualityOverrideEnabled").Value);
        Assert.Equal("0", flags.First(f => f.Name == "DFIntTextureQualityOverride").Value);
    }

    [Fact]
    public void AChoiceOutOfRangeWritesNothingRatherThanThrowing()
    {
        FlagSetting first = FlagSettings.All[0];

        Assert.Empty(first.Flags(-1));
        Assert.Empty(first.Flags(99));
    }

    // ---- reading the file back ----

    [Fact]
    public void AnUntouchedFileReadsAsTheDefault()
    {
        var empty = new Dictionary<string, string>();

        foreach (FlagSetting s in FlagSettings.All)
            Assert.Equal(0, FlagSettings.Current(s, empty));
    }

    [Fact]
    public void AWrittenChoiceIsReadBack()
    {
        foreach (FlagSetting s in FlagSettings.All)
        {
            for (int choice = 1; choice < s.Choices.Count; choice++)
            {
                Dictionary<string, string> file = s.Flags(choice)
                    .ToDictionary(f => f.Name, f => f.Value);

                Assert.Equal(choice, FlagSettings.Current(s, file));
            }
        }
    }

    /// <summary>Roblox writes True and true alike, and so do pasted presets.</summary>
    [Fact]
    public void TheValueIsReadWhateverItsCase()
    {
        FlagSetting sky = FlagSettings.All.First(s => s.Title == "Sky");

        var file = new Dictionary<string, string> { [RobloxFastFlags.SkyGrayFlag] = "true" };

        Assert.Equal(1, FlagSettings.Current(sky, file));
    }

    /// <summary>
    /// A value that is none of the offered ones — set by hand or by somebody
    /// else's preset — reads as unknown rather than as the default, which would
    /// be a lie the next press would overwrite.
    /// </summary>
    [Fact]
    public void AValueThatIsNoneOfTheChoicesReadsAsUnknown()
    {
        FlagSetting quality = FlagSettings.All.First(s => s.Title == "Render quality");

        var file = new Dictionary<string, string>
        {
            ["DFIntDebugFRMQualityLevelOverride"] = "7"
        };

        Assert.Equal(-1, FlagSettings.Current(quality, file));
    }

    /// <summary>
    /// Half a setting is not that setting. One of the pair present reads as
    /// unknown, not as the choice it half resembles.
    /// </summary>
    [Fact]
    public void HalfOfAPairedSettingReadsAsUnknown()
    {
        FlagSetting textures = FlagSettings.All.First(s => s.Title == "Textures");

        var file = new Dictionary<string, string> { ["DFIntTextureQualityOverride"] = "0" };

        Assert.Equal(-1, FlagSettings.Current(textures, file));
    }

    /// <summary>
    /// The bundle button and these settings drive the same flags, so pressing
    /// it has to leave every one of them reading as a real choice rather than
    /// as unknown.
    /// </summary>
    [Fact]
    public void TheLowerGraphicsBundleReadsAsRealChoices()
    {
        Dictionary<string, string> file = RobloxFastFlags.FpsBoost
            .ToDictionary(f => f.Name, f => f.Value);

        foreach (FlagSetting s in FlagSettings.All)
        {
            // Only the settings the bundle actually touches.
            if (!s.Names.Any(file.ContainsKey)) continue;

            Assert.True(FlagSettings.Current(s, file) > 0,
                $"{s.Title} reads as unknown after the bundle is applied");
        }
    }
}
