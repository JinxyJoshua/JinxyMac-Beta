using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace JinxyMac.Core.Tests;

/// <summary>
/// Placing Roblox's own servers, which the address lookup gets wrong.
/// </summary>
public class RobloxRegionsTests
{
    /// <summary>
    /// The reason the table exists: ip-api answers Los Angeles for this one,
    /// because that is where the range is registered rather than where the
    /// machine is.
    /// </summary>
    [Theory]
    [InlineData("128.116.48.33", "Chicago")]
    [InlineData("128.116.2.7", "Atlanta")]
    [InlineData("128.116.53.1", "Ashburn")]
    [InlineData("128.116.56.200", "Ashburn")]
    [InlineData("128.116.55.9", "Tokyo")]
    [InlineData("128.116.86.4", "S\u00e3o Paulo")]
    public void ARobloxAddressIsPlacedFromTheTable(string ip, string city)
    {
        RobloxRegion region = Assert.IsType<RobloxRegion>(RobloxRegions.Of(ip));

        Assert.Equal(city, region.City);
    }

    /// <summary>Anything outside Roblox's range still goes to the lookup.</summary>
    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("51.81.46.12")]
    [InlineData("128.117.48.33")]
    [InlineData("129.116.48.33")]
    [InlineData("128.116.200.1")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("not an address")]
    [InlineData("128.116.48")]
    public void AnythingElseIsNotPlacedHere(string? ip)
    {
        Assert.Null(RobloxRegions.Of(ip));
    }

    /// <summary>
    /// A placed address becomes the same kind of answer a lookup would have
    /// given, so the page shows it without knowing where it came from.
    /// </summary>
    [Fact]
    public void APlacedAddressReadsLikeALookup()
    {
        ServerRegion region = RobloxRegions.Of("128.116.48.33")!.At("128.116.48.33");

        Assert.Equal("128.116.48.33", region.Ip);
        Assert.Equal("Chicago", region.City);
        Assert.Equal("Illinois", region.Region);
        Assert.Equal("United States", region.Country);
        Assert.Equal("\U0001F1FA\U0001F1F8 Chicago", region.Headline);
        Assert.Equal("Illinois, United States", region.Detail);
    }

    // ---- the table itself ----

    [Fact]
    public void EveryCityIsNamedOnceAndPlacedSomewhereReal()
    {
        Assert.Equal(
            RobloxRegions.All.Count,
            RobloxRegions.All.Select(r => r.City).Distinct().Count());

        foreach (RobloxRegion r in RobloxRegions.All)
        {
            Assert.InRange(r.Lat, -90, 90);
            Assert.InRange(r.Lon, -180, 180);
            Assert.Equal(2, r.CountryCode.Length);
            Assert.NotEmpty(r.Country);
            Assert.NotEmpty(r.Area);
        }
    }

    /// <summary>Every city the address table names has to be in the city list.</summary>
    [Fact]
    public void EveryAddressPointsAtACityThatExists()
    {
        var found = new List<string>();

        // The whole third-number space, so a typo in the table cannot hide.
        for (int third = 0; third <= 255; third++)
            if (RobloxRegions.Of($"128.116.{third}.1") is { } region)
                found.Add(region.City);

        Assert.NotEmpty(found);
        Assert.All(found, city => Assert.Contains(RobloxRegions.All, r => r.City == city));
    }

    [Fact]
    public void ACityIsFoundByItsLabel()
    {
        Assert.Equal("Chicago", RobloxRegions.Named("Chicago, US")!.City);
        Assert.Equal("Chicago", RobloxRegions.Named("chicago, us")!.City);
        Assert.Null(RobloxRegions.Named("Nowhere, ZZ"));
        Assert.Null(RobloxRegions.Named(null));
    }

    // ---- distance ----

    [Fact]
    public void ACityIsNoDistanceFromItself()
    {
        RobloxRegion chicago = RobloxRegions.Named("Chicago, US")!;

        Assert.Equal(0, chicago.DistanceKm(chicago.Lat, chicago.Lon), 3);
    }

    /// <summary>
    /// About 950 km between London and Milan, and about 8750 between London and
    /// Tokyo. Two distances an order of magnitude apart, which is enough to
    /// catch the formula being wrong rather than merely imprecise.
    /// </summary>
    [Fact]
    public void TheDistanceBetweenTwoCitiesIsAboutRight()
    {
        RobloxRegion london = RobloxRegions.Named("London, GB")!;
        RobloxRegion milan = RobloxRegions.Named("Milan, IT")!;
        RobloxRegion tokyo = RobloxRegions.Named("Tokyo, JP")!;

        Assert.InRange(london.DistanceKm(milan.Lat, milan.Lon), 850, 1050);
        Assert.InRange(london.DistanceKm(tokyo.Lat, tokyo.Lon), 9300, 9800);
    }

    [Fact]
    public void NearestPutsTheClosestCityFirst()
    {
        RobloxRegion london = RobloxRegions.Named("London, GB")!;

        Assert.Equal("London", RobloxRegions.Nearest(london.Lat, london.Lon).First().City);

        // Sydney from Sydney, to show it is not simply returning the list order.
        RobloxRegion sydney = RobloxRegions.Named("Sydney, AU")!;

        Assert.Equal("Sydney", RobloxRegions.Nearest(sydney.Lat, sydney.Lon).First().City);
    }

    [Fact]
    public void NearestReturnsEveryCity()
    {
        Assert.Equal(RobloxRegions.All.Count, RobloxRegions.Nearest(0, 0).Count());
    }
}
