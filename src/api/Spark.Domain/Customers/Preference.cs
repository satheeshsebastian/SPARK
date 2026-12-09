namespace Spark.Domain.Customers;

/// <summary>Decorating preferences (one per account): room types, favorite styles, colors and special requests (AC-010).</summary>
public sealed class Preference
{
    /// <summary>Separator used to persist the selection lists in a single column; never part of an allowed value.</summary>
    public const char Separator = '|';

    private Preference() { }

    /// <summary>Owning account (primary key).</summary>
    public Guid AccountId { get; private set; }

    /// <summary>Selected room types, joined by <see cref="Separator"/>.</summary>
    public string RoomTypes { get; private set; } = "";

    /// <summary>Selected favorite styles, joined by <see cref="Separator"/>.</summary>
    public string Styles { get; private set; } = "";

    /// <summary>Selected favorite colors, joined by <see cref="Separator"/>.</summary>
    public string Colors { get; private set; } = "";

    /// <summary>Free-text special requests.</summary>
    public string? SpecialRequests { get; private set; }

    /// <summary>Last update time.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Creates preferences for an account.</summary>
    public static Preference Create(Guid accountId, IEnumerable<string> roomTypes, IEnumerable<string> styles,
        IEnumerable<string> colors, string? specialRequests, DateTimeOffset now)
    {
        var p = new Preference { AccountId = accountId };
        p.Apply(roomTypes, styles, colors, specialRequests, now);
        return p;
    }

    /// <summary>Replaces the saved selections (preferences can be updated at any time).</summary>
    public void Apply(IEnumerable<string> roomTypes, IEnumerable<string> styles, IEnumerable<string> colors,
        string? specialRequests, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(roomTypes);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(colors);
        RoomTypes = string.Join(Separator, roomTypes);
        Styles = string.Join(Separator, styles);
        Colors = string.Join(Separator, colors);
        SpecialRequests = string.IsNullOrWhiteSpace(specialRequests) ? null : specialRequests.Trim();
        UpdatedAt = now;
    }

    /// <summary>Splits a persisted list column.</summary>
    public static IReadOnlyList<string> Split(string value) =>
        value.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
