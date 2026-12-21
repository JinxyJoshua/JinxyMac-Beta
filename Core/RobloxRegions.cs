using System;
using System.Collections.Generic;
using System.Linq;

namespace JinxyMac.Core;

/// <summary>A city Roblox runs game servers in.</summary>
public sealed record RobloxRegion(
    string City, string Area, string CountryCode, string Country, double Lat, double Lon)
{
    public string Label => $"{City}, {CountryCode}";

    /// <summary>This city as the answer for an address, in place of a lookup.</summary>
    public ServerRegion At(string ip) => new(ip, CountryCode, Country, Area, City, Lat, Lon);

    /// <summary>Great-circle distance, for ordering cities by how close they are.</summary>
    public double DistanceKm(double lat, double lon)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;

        double a = Math.Pow(Math.Sin(Rad(Lat - lat) / 2), 2)
                   + Math.Cos(Rad(lat)) * Math.Cos(Rad(Lat))
                   * Math.Pow(Math.Sin(Rad(Lon - lon) / 2), 2);

        return 12742 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}

/// <summary>
/// Where Roblox's servers are.
/// </summary>
/// <remarks>
/// This exists because the address lookup is wrong about exactly the addresses
/// that matter. Roblox runs its own 128.116.x.y range, and ip-api places those
/// by registration rather than by where the machine is: it answers Los Angeles
/// for Chicago and Warsaw for Atlanta. Looking the city up in this table first
/// also means no request goes out at all for a Roblox server, which is most of
/// them.
///
/// <para>Ported from the Windows build. The table was worked out there from
/// servers whose data centre was known, in December 2026.</para>
/// </remarks>
public static class RobloxRegions
{
    public static IReadOnlyList<RobloxRegion> All { get; } = new RobloxRegion[]
    {
        new("Ashburn", "Virginia", "US", "United States", 39.0437, -77.4875),
        new("Atlanta", "Georgia", "US", "United States", 33.749, -84.388),
        new("Chicago", "Illinois", "US", "United States", 41.85, -87.65),
        new("Dallas", "Texas", "US", "United States", 32.7831, -96.8067),
        new("Los Angeles", "California", "US", "United States", 34.0522, -118.2437),
        new("Miami", "Florida", "US", "United States", 25.7743, -80.1937),
        new("New York City", "New York", "US", "United States", 40.7143, -74.006),
        new("Seattle", "Washington", "US", "United States", 47.6062, -122.3321),
        new("S\u00e3o Paulo", "S\u00e3o Paulo", "BR", "Brazil", -23.5505, -46.6333),
        new("Santiago de Quer\u00e9taro", "Quer\u00e9taro", "MX", "Mexico", 20.5881, -100.3881),
        new("London", "England", "GB", "United Kingdom", 51.513, -0.08),
        new("Paris", "\u00cele-de-France", "FR", "France", 48.8534, 2.3488),
        new("Frankfurt am Main", "Hesse", "DE", "Germany", 50.1155, 8.6842),
        new("Amsterdam", "North Holland", "NL", "Netherlands", 52.374, 4.8897),
        new("Dublin", "Leinster", "IE", "Ireland", 53.3331, -6.2489),
        new("Milan", "Lombardy", "IT", "Italy", 45.4643, 9.1895),
        new("Istanbul", "Istanbul", "TR", "T\u00fcrkiye", 41.0138, 28.9497),
        new("Doha", "Baladiyat ad Dawhah", "QA", "Qatar", 25.2855, 51.531),
        new("Cape Town", "Western Cape", "ZA", "South Africa", -33.9258, 18.4232),
        new("Mumbai", "Maharashtra", "IN", "India", 19.0728, 72.8826),
        new("Singapore", "Singapore", "SG", "Singapore", 1.2897, 103.8501),
        new("Kuala Lumpur", "Kuala Lumpur", "MY", "Malaysia", 3.1412, 101.6865),
        new("Jakarta", "Jakarta", "ID", "Indonesia", -6.2146, 106.8451),
        new("Manila", "National Capital Region", "PH", "Philippines", 14.6042, 120.9822),
        new("Tokyo", "Kant\u014d", "JP", "Japan", 35.6895, 139.6917),
        new("Sydney", "New South Wales", "AU", "Australia", -33.8678, 151.2073)
    };

    /// <summary>
    /// The third number of 128.116.x.y, Roblox's own range, by city.
    /// </summary>
    /// <remarks>
    /// Worked out from servers whose data centre was known, December 2026. This
    /// is the part lookup services get wrong — they put Chicago in Los Angeles
    /// and Atlanta in Warsaw.
    /// </remarks>
    private static readonly Dictionary<int, string> OwnRange = new()
    {
        [1] = "Los Angeles", [63] = "Los Angeles",
        [2] = "Atlanta",
        [48] = "Chicago",
        [14] = "Dallas", [95] = "Dallas",
        [45] = "Miami", [127] = "Miami",
        [30] = "New York City", [32] = "New York City",
        [53] = "Ashburn", [56] = "Ashburn",
        [115] = "Seattle",
        [86] = "S\u00e3o Paulo",
        [31] = "London",
        [13] = "Paris",
        [5] = "Frankfurt am Main", [44] = "Frankfurt am Main",
        [21] = "Amsterdam",
        [47] = "Mumbai",
        [33] = "Manila",
        [55] = "Tokyo",
        [51] = "Sydney",
        [46] = "Singapore", [50] = "Singapore", [54] = "Singapore", [97] = "Singapore"
    };

    public static RobloxRegion? Named(string? label) =>
        All.FirstOrDefault(r => r.Label.Equals(label, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The city behind one of Roblox's own addresses, or null when it is not one
    /// that is known.
    /// </summary>
    public static RobloxRegion? Of(string? ip)
    {
        if (string.IsNullOrEmpty(ip)) return null;

        string[] parts = ip.Split('.');

        return parts.Length == 4
               && parts[0] == "128" && parts[1] == "116"
               && int.TryParse(parts[2], out int third)
               && OwnRange.TryGetValue(third, out string? city)
            ? All.First(r => r.City == city)
            : null;
    }

    public static IEnumerable<RobloxRegion> Nearest(double lat, double lon) =>
        All.OrderBy(r => r.DistanceKm(lat, lon));
}
