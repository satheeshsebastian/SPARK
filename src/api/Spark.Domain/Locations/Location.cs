using System.Text.RegularExpressions;

namespace Spark.Domain.Locations;

/// <summary>A service location (UC-025): time zone, service-area US ZIP codes and default daily capacity.</summary>
public sealed partial class Location
{
    public const int MaxNameLength = 100;
    public const int MaxPostalCodes = 200;
    public const int MaxDefaultCapacity = 1000;

    /// <summary>US time zones offered by the admin screen (IANA ids; Phoenix has no DST).</summary>
    public static readonly IReadOnlyList<string> TimeZones =
        ["America/New_York", "America/Chicago", "America/Denver", "America/Phoenix", "America/Los_Angeles"];

    private Location() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public string TimeZone { get; private set; } = "";
    public string PostalCodesCsv { get; private set; } = "";
    public int DefaultCapacity { get; private set; }
    public bool Active { get; private set; } = true;

    public IReadOnlyList<string> PostalCodes =>
        PostalCodesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex(@"^\d{5}$")]
    private static partial Regex Zip();

    /// <summary>Splits comma/space separated input, de-duplicates and validates 5-digit ZIPs.</summary>
    public static (IReadOnlyList<string> Codes, IReadOnlyList<string> Errors) ParsePostalCodes(IEnumerable<string>? raw)
    {
        var codes = new List<string>();
        var errors = new List<string>();
        foreach (var part in (raw ?? []).SelectMany(r => (r ?? "").Split([',', ' ', ';', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries)))
        {
            var z = part.Trim();
            if (!Zip().IsMatch(z)) { errors.Add($"'{(z.Length > 12 ? z[..12] : z)}' is not a 5-digit ZIP code."); continue; }
            if (!codes.Contains(z)) codes.Add(z);
        }
        if (codes.Count > MaxPostalCodes) errors.Add($"At most {MaxPostalCodes} ZIP codes are allowed.");
        return (codes, errors);
    }

    /// <summary>Validates every field and returns messages keyed by field name; empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(string? name, string? timeZone, IReadOnlyList<string> codes, int? capacity)
    {
        var e = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(name)) e["name"] = "Name is required.";
        else if (name.Trim().Length > MaxNameLength) e["name"] = $"Name must be at most {MaxNameLength} characters.";
        if (timeZone is null || !TimeZones.Contains(timeZone)) e["timeZone"] = "Choose a supported US time zone.";
        if (capacity is null || capacity < 0 || capacity > MaxDefaultCapacity)
            e["defaultCapacity"] = $"Default capacity must be between 0 and {MaxDefaultCapacity}.";
        if (codes.Count == 0) e["postalCodes"] = "At least one service-area ZIP code is required.";
        return e;
    }

    public static Location Create(string name, string timeZone, IEnumerable<string> postalCodes, int defaultCapacity)
    {
        var codes = postalCodes.Distinct().ToList();
        var errors = Validate(name, timeZone, codes, defaultCapacity);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        return new Location
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            TimeZone = timeZone,
            PostalCodesCsv = string.Join(',', codes),
            DefaultCapacity = defaultCapacity,
        };
    }

    public void Update(string name, string timeZone, IEnumerable<string> postalCodes, int defaultCapacity, bool active)
    {
        var codes = postalCodes.Distinct().ToList();
        var errors = Validate(name, timeZone, codes, defaultCapacity);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        Name = name.Trim();
        TimeZone = timeZone;
        PostalCodesCsv = string.Join(',', codes);
        DefaultCapacity = defaultCapacity;
        Active = active;
    }

    public bool Serves(string postalCode) => Active && PostalCodes.Contains(postalCode);
}
