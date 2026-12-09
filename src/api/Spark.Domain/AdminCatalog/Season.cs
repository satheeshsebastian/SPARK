namespace Spark.Domain.AdminCatalog;

/// <summary>Where a season stands for the storefront on a given day.</summary>
public enum SeasonAvailability
{
    /// <summary>Booking has not opened yet.</summary>
    Upcoming,
    /// <summary>Booking is open: the season is selectable.</summary>
    Open,
    /// <summary>Booking has closed.</summary>
    Closed,
}

/// <summary>A collection season for one year: booking window and service window (UC-017, AC-027). Dates are calendar dates.</summary>
public sealed class Season
{
    public const int MinYear = 2020;
    public const int MaxYear = 2100;

    /// <summary>Collections offered by the admin screen (SCR-050).</summary>
    public static readonly IReadOnlyList<string> Collections = ["Christmas", "Spring", "Summer", "Fall"];

    private Season() { }

    public Guid Id { get; private set; }
    public string Collection { get; private set; } = "";
    public int Year { get; private set; }
    public DateOnly BookingOpens { get; private set; }
    public DateOnly BookingCloses { get; private set; }
    public DateOnly ServiceStart { get; private set; }
    public DateOnly ServiceEnd { get; private set; }

    /// <summary>Validates every field; messages are keyed by field name and empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(
        string? collection, int? year, DateOnly? bookingOpens, DateOnly? bookingCloses, DateOnly? serviceStart, DateOnly? serviceEnd)
    {
        var e = new Dictionary<string, string>();
        if (collection is null || !Collections.Contains(collection)) e["collection"] = "Choose a supported season.";
        if (year is null || year < MinYear || year > MaxYear) e["year"] = $"Year must be between {MinYear} and {MaxYear}.";
        if (bookingOpens is null) e["bookingOpens"] = "Booking opens is required.";
        if (bookingCloses is null) e["bookingCloses"] = "Booking closes is required.";
        else if (bookingOpens is not null && bookingCloses <= bookingOpens) e["bookingCloses"] = "Booking closes must be after it opens.";
        if (serviceStart is null) e["serviceStart"] = "Service start is required.";
        if (serviceEnd is null) e["serviceEnd"] = "Service end is required.";
        else if (serviceStart is not null && serviceEnd < serviceStart) e["serviceEnd"] = "Service end must not be before service start.";
        return e;
    }

    public static Season Create(string collection, int year, DateOnly bookingOpens, DateOnly bookingCloses, DateOnly serviceStart, DateOnly serviceEnd)
    {
        var s = new Season { Id = Guid.NewGuid() };
        s.Apply(collection, year, bookingOpens, bookingCloses, serviceStart, serviceEnd);
        return s;
    }

    public void Update(string collection, int year, DateOnly bookingOpens, DateOnly bookingCloses, DateOnly serviceStart, DateOnly serviceEnd) =>
        Apply(collection, year, bookingOpens, bookingCloses, serviceStart, serviceEnd);

    /// <summary>Booking opens on <see cref="BookingOpens"/> and stays open through <see cref="BookingCloses"/> (inclusive).</summary>
    public SeasonAvailability AvailabilityOn(DateOnly today) =>
        today < BookingOpens ? SeasonAvailability.Upcoming
        : today > BookingCloses ? SeasonAvailability.Closed
        : SeasonAvailability.Open;

    private void Apply(string collection, int year, DateOnly opens, DateOnly closes, DateOnly serviceStart, DateOnly serviceEnd)
    {
        var errors = Validate(collection, year, opens, closes, serviceStart, serviceEnd);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        Collection = collection;
        Year = year;
        BookingOpens = opens;
        BookingCloses = closes;
        ServiceStart = serviceStart;
        ServiceEnd = serviceEnd;
    }
}
