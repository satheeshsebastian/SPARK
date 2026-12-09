namespace Spark.Domain.Audit;

/// <summary>
/// One append-only audit entry (AC-089): who changed what and when, with the values before and after. Entries are only ever added;
/// the domain has no mutators and the repository exposes no update or delete.
/// </summary>
public sealed class AuditEntry
{
    public const string AreaPricing = "PRICING";
    public const string AreaPackage = "PACKAGE";
    public const string AreaPromotion = "PROMOTION";
    public const string AreaRefund = "REFUND";

    public const int MaxTextLength = 4000;
    public const int MaxActionLength = 200;

    /// <summary>The areas an entry can belong to (contract admin v2: price, package, promotion, refund).</summary>
    public static readonly IReadOnlyList<string> Areas = [AreaPricing, AreaPackage, AreaPromotion, AreaRefund];

    private AuditEntry() { }

    public Guid Id { get; private set; }
    public DateTimeOffset OccurredUtc { get; private set; }
    public Guid ActorId { get; private set; }
    public string ActorName { get; private set; } = "";
    public string Area { get; private set; } = "";
    public string Action { get; private set; } = "";
    /// <summary>Text of the values before the change; empty when nothing existed before.</summary>
    public string Before { get; private set; } = "";
    /// <summary>Text of the values after the change.</summary>
    public string After { get; private set; } = "";

    /// <summary>Creates an entry; the area must be one of <see cref="Areas"/>.</summary>
    public static AuditEntry Create(DateTimeOffset at, Guid actorId, string? actorName, string area, string action, string? before, string? after)
    {
        if (!Areas.Contains(area)) throw new ArgumentOutOfRangeException(nameof(area));
        if (string.IsNullOrWhiteSpace(action)) throw new ArgumentException("An action is required.", nameof(action));
        return new AuditEntry
        {
            Id = Guid.NewGuid(),
            OccurredUtc = at,
            ActorId = actorId,
            ActorName = Clip(string.IsNullOrWhiteSpace(actorName) ? "Staff" : actorName.Trim(), 120),
            Area = area,
            Action = Clip(action.Trim(), MaxActionLength),
            Before = Clip(before ?? "", MaxTextLength),
            After = Clip(after ?? "", MaxTextLength),
        };
    }

    private static string Clip(string s, int max) => s.Length > max ? s[..max] : s;
}
