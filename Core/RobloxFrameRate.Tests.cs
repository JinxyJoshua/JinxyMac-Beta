using System;
using System.IO;
using System.Linq;
using Xunit;

namespace JinxyMac.Core.Tests;

/// <summary>
/// Setting Roblox's own frame-rate ceiling.
/// </summary>
/// <remarks>
/// The setting that works, in place of the FastFlag that does not. Most of this
/// is about not damaging the file: it holds every other graphics setting the
/// player has chosen, and it is Roblox's to format.
/// </remarks>
public class RobloxFrameRateTests
{
    /// <summary>A settings file shaped the way Roblox writes one.</summary>
    private const string Sample = """
    <?xml version="1.0" encoding="UTF-8"?>
    <roblox version="4">
      <Item class="UserGameSettings">
        <Properties>
          <int name="FramerateCap">240</int>
          <token name="SavedQualityLevel">8</token>
          <float name="MasterVolume">0.5</float>
          <bool name="Fullscreen">true</bool>
        </Properties>
      </Item>
    </roblox>
    """;

    // ---- reading ----

    [Fact]
    public void TheCapIsRead()
    {
        Assert.Equal(240, RobloxFrameRate.ReadCap(Sample));
    }

    /// <summary>
    /// The file is Roblox's to format and has used more than one spelling, so
    /// the spacing cannot matter.
    /// </summary>
    [Theory]
    [InlineData("<int name=\"FramerateCap\">120</int>")]
    [InlineData("<int  name = \"FramerateCap\" >120</int>")]
    [InlineData("<int name=\"FramerateCap\"> 120 </int>")]
    [InlineData("<INT NAME=\"FramerateCap\">120</INT>")]
    public void TheCapIsReadWhateverTheSpacing(string line)
    {
        Assert.Equal(120, RobloxFrameRate.ReadCap(line));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<roblox></roblox>")]
    [InlineData("<int name=\"SomethingElse\">240</int>")]
    [InlineData("<int name=\"FramerateCap\">abc</int>")]
    public void WithNoCapLineThereIsNoCap(string? xml)
    {
        Assert.Null(RobloxFrameRate.ReadCap(xml));
    }

    // ---- writing ----

    [Fact]
    public void TheCapIsReplaced()
    {
        string updated = RobloxFrameRate.ReplaceCap(Sample, 144)!;

        Assert.Equal(144, RobloxFrameRate.ReadCap(updated));
    }

    /// <summary>
    /// The one thing that must not happen: the rest of the file is every other
    /// graphics setting the player has chosen.
    /// </summary>
    [Fact]
    public void EverythingElseInTheFileSurvives()
    {
        string updated = RobloxFrameRate.ReplaceCap(Sample, 144)!;

        Assert.Contains("<token name=\"SavedQualityLevel\">8</token>", updated);
        Assert.Contains("<float name=\"MasterVolume\">0.5</float>", updated);
        Assert.Contains("<bool name=\"Fullscreen\">true</bool>", updated);
        Assert.Contains("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", updated);

        // Same file, one number different.
        Assert.Equal(
            Sample.Replace(">240</int>", ">144</int>").Length,
            updated.Length);
    }

    [Fact]
    public void OnlyTheFrameRateLineIsTouched()
    {
        const string twoInts = """
        <int name="FramerateCap">240</int>
        <int name="GraphicsQualityLevel">240</int>
        """;

        string updated = RobloxFrameRate.ReplaceCap(twoInts, 60)!;

        Assert.Contains("<int name=\"GraphicsQualityLevel\">240</int>", updated);
        Assert.Contains("<int name=\"FramerateCap\">60</int>", updated);
    }

    [Fact]
    public void WithNoCapLineThereIsNothingToWrite()
    {
        Assert.Null(RobloxFrameRate.ReplaceCap("<roblox></roblox>", 144));
        Assert.Null(RobloxFrameRate.ReplaceCap(null, 144));
    }

    /// <summary>A nonsense value cannot be written into Roblox's own file.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(999999, RobloxFrameRate.Unlimited)]
    public void AnImpossibleValueIsBroughtIntoRange(int asked, int written)
    {
        Assert.Equal(written, RobloxFrameRate.ReadCap(RobloxFrameRate.ReplaceCap(Sample, asked)));
    }

    [Fact]
    public void EveryOfferedChoiceCanBeWritten()
    {
        foreach (int fps in RobloxFrameRate.Choices)
            Assert.Equal(fps, RobloxFrameRate.ReadCap(RobloxFrameRate.ReplaceCap(Sample, fps)));
    }

    [Fact]
    public void TheChoicesAreSensibleAndInOrder()
    {
        Assert.Equal(RobloxFrameRate.Choices.OrderBy(c => c), RobloxFrameRate.Choices);
        Assert.Equal(RobloxFrameRate.Choices.Distinct(), RobloxFrameRate.Choices);
        Assert.Contains(240, RobloxFrameRate.Choices);
        Assert.Equal(RobloxFrameRate.Unlimited, RobloxFrameRate.Choices[^1]);
    }

    [Fact]
    public void UnlimitedReadsAsAWordRatherThanANumber()
    {
        Assert.Equal("Unlimited", RobloxFrameRate.Label(RobloxFrameRate.Unlimited));
        Assert.Equal("144", RobloxFrameRate.Label(144));
    }

    // ---- the file on disk ----

    [Fact]
    public void TheNewestSettingsFileIsFound()
    {
        using var dir = new FakeRoblox();

        dir.Write("GlobalBasicSettings_12.xml", Sample, DateTime.UtcNow.AddDays(-2));
        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow);

        Assert.EndsWith("_13.xml", new RobloxFrameRate(dir.Path, () => false).FindSettingsFile());
    }

    /// <summary>
    /// Found by pattern rather than by name: the 13 is a version that has moved
    /// before, and hard-coding it would mean this quietly stopped working the
    /// day it moves again.
    /// </summary>
    [Fact]
    public void AFutureVersionOfTheFileIsStillFound()
    {
        using var dir = new FakeRoblox();

        dir.Write("GlobalBasicSettings_14.xml", Sample, DateTime.UtcNow);

        Assert.NotNull(new RobloxFrameRate(dir.Path, () => false).FindSettingsFile());
    }

    /// <summary>This app's own backup must never be mistaken for the real file.</summary>
    [Fact]
    public void TheBackupIsNotMistakenForTheSettings()
    {
        using var dir = new FakeRoblox();

        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow.AddHours(-1));
        dir.Write("GlobalBasicSettings_13.xml.jinxybak", Sample, DateTime.UtcNow);

        Assert.EndsWith("_13.xml", new RobloxFrameRate(dir.Path, () => false).FindSettingsFile());
    }

    [Fact]
    public void WithNoFolderThereIsNoFile()
    {
        var frames = new RobloxFrameRate(
            Path.Combine(Path.GetTempPath(), "jinxy-none-" + Guid.NewGuid().ToString("N")));

        Assert.Null(frames.FindSettingsFile());
        Assert.False(frames.RobloxFound);
        Assert.Null(frames.Current());
    }

    [Fact]
    public void SettingTheCapWritesItAndBacksUpTheOriginalOnce()
    {
        using var dir = new FakeRoblox();
        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow);

        var frames = new RobloxFrameRate(dir.Path, () => false);

        Assert.True(frames.Set(144));
        Assert.Equal(144, frames.Current());
        Assert.True(frames.Applied());

        // The backup is the file as it was, not this app's own output.
        string backup = frames.FindSettingsFile() + ".jinxybak";
        Assert.Equal(240, RobloxFrameRate.ReadCap(File.ReadAllText(backup)));

        // Set again: the backup must still be the original.
        Assert.True(frames.Set(60));
        Assert.Equal(240, RobloxFrameRate.ReadCap(File.ReadAllText(backup)));
    }

    [Fact]
    public void RestorePutsTheFileBack()
    {
        using var dir = new FakeRoblox();
        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow);

        var frames = new RobloxFrameRate(dir.Path, () => false);

        frames.Set(RobloxFrameRate.Unlimited);
        Assert.True(frames.Restore());

        Assert.Equal(240, frames.Current());
        Assert.False(frames.Applied());
    }

    [Fact]
    public void WithNothingAppliedThereIsNothingToRestore()
    {
        using var dir = new FakeRoblox();
        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow);

        Assert.False(new RobloxFrameRate(dir.Path, () => false).Restore());
    }

    [Fact]
    public void SettingTheCapWithNoRobloxSaysSo()
    {
        var frames = new RobloxFrameRate(
            Path.Combine(Path.GetTempPath(), "jinxy-none-" + Guid.NewGuid().ToString("N")));

        Assert.False(frames.Set(144));
        Assert.Equal(FlagAccess.NoRoblox, frames.LastFailure!.State);
    }

    /// <summary>
    /// Roblox writes this line once the frame-rate menu has been touched. Until
    /// then there is nothing to replace, and saying that beats failing silently
    /// or inventing a line in a file whose shape is Roblox's.
    /// </summary>
    [Fact]
    public void AFileWithNoFrameRateLineSaysWhatIsMissing()
    {
        using var dir = new FakeRoblox();
        dir.Write("GlobalBasicSettings_13.xml", "<roblox></roblox>", DateTime.UtcNow);

        var frames = new RobloxFrameRate(dir.Path, () => false);

        Assert.False(frames.Set(144));
        Assert.Contains("frame-rate setting", frames.LastFailure!.Detail);
    }

    /// <summary>
    /// A change made while Roblox is open is undone the moment it closes, since
    /// the client writes this file on exit — so it is refused rather than
    /// written and quietly lost, which would look exactly like not working.
    /// </summary>
    [Fact]
    public void NothingIsWrittenWhileRobloxIsOpen()
    {
        using var dir = new FakeRoblox();
        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow);

        var frames = new RobloxFrameRate(dir.Path, () => true);

        Assert.False(frames.Set(144));
        Assert.Equal(FlagAccess.Locked, frames.LastFailure!.State);

        // And the file is untouched.
        Assert.Equal(240, frames.Current());
        Assert.False(frames.Applied());
    }

    [Fact]
    public void NothingIsPutBackWhileRobloxIsOpenEither()
    {
        using var dir = new FakeRoblox();
        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow);

        new RobloxFrameRate(dir.Path, () => false).Set(120);

        var open = new RobloxFrameRate(dir.Path, () => true);

        Assert.False(open.Restore());
        Assert.Equal(FlagAccess.Locked, open.LastFailure!.State);
        Assert.Equal(120, open.Current());
    }

    /// <summary>Reading is fine while the game is open — only writing is not.</summary>
    [Fact]
    public void TheCurrentCapCanStillBeReadWhileRobloxIsOpen()
    {
        using var dir = new FakeRoblox();
        dir.Write("GlobalBasicSettings_13.xml", Sample, DateTime.UtcNow);

        Assert.Equal(240, new RobloxFrameRate(dir.Path, () => true).Current());
    }

    /// <summary>A folder with a Roblox settings file in it.</summary>
    private sealed class FakeRoblox : IDisposable
    {
        public FakeRoblox()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "jinxy-frames-" + Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Write(string name, string text, DateTime writtenUtc)
        {
            string file = System.IO.Path.Combine(Path, name);

            File.WriteAllText(file, text);
            File.SetLastWriteTimeUtc(file, writtenUtc);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A temp folder left behind is harmless.
            }
        }
    }
}
