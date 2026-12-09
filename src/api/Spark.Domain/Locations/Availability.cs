namespace Spark.Domain.Locations;

/// <summary>
/// Per-date capacity override for a location (units per day). Dates without an override use the location's default capacity.
/// Capacity 0 closes the date. Staff maintenance of these rows is a later story (US-028); this story only reads them.
/// </summary>
public sealed class LocationDayCapacity
{
    private LocationDayCapacity() { }

    public Guid Id { get; private set; }
    public Guid LocationId { get; private set; }
    public DateOnly Date { get; private set; }
    public int Capacity { get; private set; }

    public static LocationDayCapacity Create(Guid locationId, DateOnly date, int capacity)
    {
        if (capacity < 0 || capacity > Location.MaxDefaultCapacity) throw new ArgumentOutOfRangeException(nameof(capacity));
        return new LocationDayCapacity { Id = Guid.NewGuid(), LocationId = locationId, Date = date, Capacity = capacity };
    }
}

/// <summary>Availability rules: the next bookable date is the first date on or after the lead time with capacity above zero.</summary>
public static class Availability
{
    /// <summary>Minimum whole days between today (location time) and the earliest bookable date.</summary>
    public const int LeadDays = 3;

    /// <summary>How far ahead the search looks before reporting no bookable date.</summary>
    public const int HorizonDays = 365;

    public static DateOnly TodayAt(string timeZone, DateTimeOffset now)
    {
        var tz = Find(timeZone) ?? (WindowsIds.TryGetValue(timeZone, out var w) ? Find(w) : null) ?? TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime);
    }

    // Windows hosts running with invariant globalization cannot resolve IANA ids, so the supported zones map to Windows ids.
    private static readonly Dictionary<string, string> WindowsIds = new()
    {
        ["America/New_York"] = "Eastern Standard Time",
        ["America/Chicago"] = "Central Standard Time",
        ["America/Denver"] = "Mountain Standard Time",
        ["America/Phoenix"] = "US Mountain Standard Time",
        ["America/Los_Angeles"] = "Pacific Standard Time",
    };

    private static TimeZoneInfo? Find(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { return null; }
    }

    public static DateOnly? NextBookableDate(int defaultCapacity, IEnumerable<LocationDayCapacity> overrides, DateOnly today)
    {
        var byDate = overrides.GroupBy(o => o.Date).ToDictionary(g => g.Key, g => g.Last().Capacity);
        var first = today.AddDays(LeadDays);
        for (var i = 0; i < HorizonDays; i++)
        {
            var d = first.AddDays(i);
            if ((byDate.TryGetValue(d, out var cap) ? cap : defaultCapacity) > 0) return d;
        }
        return null;
    }
}
