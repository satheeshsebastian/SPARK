namespace Spark.Domain.Plans;

/// <summary>
/// A specialty decor or accommodation request attached to a plan line (UC-007; AC-044). While one exists the line is
/// flagged <see cref="CustomQuoteStatus"/> and its cost is "to be quoted": excluded from the payable total until staff
/// confirm a price (AC-045). Plan lines themselves are not modified; the flag is derived from these requests.
/// </summary>
public sealed class SpecialtyRequest
{
    public const string CustomQuoteStatus = "CUSTOM_QUOTE";
    public const int MinDescriptionLength = 10;
    public const int MaxDescriptionLength = 1000;

    public static readonly IReadOnlyList<string> Types =
    [
        "Large outdoor inflatable or display",
        "Tall tree (over 9 ft)",
        "Accessibility accommodation",
        "Other",
    ];

    private SpecialtyRequest() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid PlanId { get; private set; }
    public Guid PlanLineId { get; private set; }
    public string RequestType { get; private set; } = "";
    public string Description { get; private set; } = "";
    /// <summary>Always <see cref="CustomQuoteStatus"/> until staff confirm a price.</summary>
    public string Status { get; private set; } = CustomQuoteStatus;
    /// <summary>The customer acknowledged the cost is to be quoted and not in the payable total (AC-045).</summary>
    public bool Acknowledged { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Field errors; empty when valid.</summary>
    public static IReadOnlyDictionary<string, string> Validate(string? type, string? description, bool acknowledged)
    {
        var e = new Dictionary<string, string>();
        if (type is not null && !Types.Contains(type)) e["requestType"] = "Choose one of the listed request types.";
        var d = description?.Trim() ?? "";
        if (d.Length < MinDescriptionLength) e["description"] = $"Please describe your request (at least {MinDescriptionLength} characters).";
        else if (d.Length > MaxDescriptionLength) e["description"] = $"Keep the description under {MaxDescriptionLength} characters.";
        if (!acknowledged) e["acknowledged"] = "Please confirm you understand this cost is to be quoted.";
        return e;
    }

    public static SpecialtyRequest Create(Guid accountId, Guid planId, Guid planLineId, string? type, string description, bool acknowledged, DateTimeOffset now)
    {
        var errors = Validate(type, description, acknowledged);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors.Values));
        if (accountId == Guid.Empty || planId == Guid.Empty || planLineId == Guid.Empty)
            throw new ArgumentException("Account, plan and plan line are required.");
        return new SpecialtyRequest
        {
            Id = Guid.NewGuid(), AccountId = accountId, PlanId = planId, PlanLineId = planLineId,
            RequestType = string.IsNullOrWhiteSpace(type) ? "Other" : type, Description = description.Trim(),
            Status = CustomQuoteStatus, Acknowledged = acknowledged, CreatedUtc = now,
        };
    }
}
