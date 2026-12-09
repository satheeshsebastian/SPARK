using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Spark.Domain.Cart;

namespace Spark.Domain.Gifts;

/// <summary>Where a gift is in its life: waiting for payment, paid and waiting for its send date, or sent to the recipient.</summary>
public static class GiftStatus
{
    public const string PendingPayment = "PENDING_PAYMENT";
    public const string Scheduled = "SCHEDULED";
    public const string Sent = "SENT";
}

/// <summary>
/// A package gift (UC-011; AC-062, AC-063). It stores the package selection the purchaser made (package, part, tier, room count,
/// room types, areas, add-ons), the recipient's email, the gift message, the send date and the acceptance of the gift terms
/// (version and time). It is created when the purchaser adds the gift to the cart and is scheduled once paid; it is sent
/// on the send date. Prices are never stored: the cart line always carries the live price.
/// </summary>
public sealed class Gift
{
    public const int MaxEmailLength = 254;
    public const int MaxMessageLength = 500;
    public const int MaxRecipientNameLength = 120;
    public const int MaxSendDateDaysAhead = 365;

    private Gift() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    /// <summary>The cart line created for this gift, so checkout can pay it.</summary>
    public Guid? CartLineId { get; private set; }
    /// <summary>Opaque, unguessable token the recipient uses to open the gift.</summary>
    public string Token { get; private set; } = "";
    public string RecipientEmail { get; private set; } = "";
    public string? RecipientName { get; private set; }
    public string? Message { get; private set; }
    public DateOnly SendDate { get; private set; }
    public Guid PackageId { get; private set; }
    public string PackageName { get; private set; } = "";
    public string Season { get; private set; } = "";
    public int Year { get; private set; }
    /// <summary>INTERIOR, EXTERIOR or BOTH.</summary>
    public string Scope { get; private set; } = "";
    public Guid? TierId { get; private set; }
    public int? Rooms { get; private set; }
    public string RoomTypesJson { get; private set; } = "[]";
    public string AreasJson { get; private set; } = "[]";
    public string AddOnsJson { get; private set; } = "[]";
    public bool TermsAccepted { get; private set; }
    /// <summary>Number of the admin pricing configuration version whose gift terms were shown and accepted (0 = baseline).</summary>
    public int TermsVersion { get; private set; }
    public DateTimeOffset TermsAcceptedUtc { get; private set; }
    public string Status { get; private set; } = GiftStatus.PendingPayment;
    public DateTimeOffset CreatedUtc { get; private set; }
    public DateTimeOffset? PaidUtc { get; private set; }
    public DateTimeOffset? SentUtc { get; private set; }

    public IReadOnlyList<Guid> RoomTypes => JsonSerializer.Deserialize<List<Guid>>(RoomTypesJson) ?? [];
    public IReadOnlyList<Guid> Areas => JsonSerializer.Deserialize<List<Guid>>(AreasJson) ?? [];
    public IReadOnlyList<CartAddOn> AddOns => JsonSerializer.Deserialize<List<CartAddOn>>(AddOnsJson) ?? [];

    /// <summary>True when the text is a plausible single email address.</summary>
    public static bool IsValidEmail(string? email)
    {
        var e = email?.Trim();
        if (string.IsNullOrEmpty(e) || e.Length > MaxEmailLength || e.Contains(' ')) return false;
        return MailAddress.TryCreate(e, out var m) && m.Address == e && e[(e.LastIndexOf('@') + 1)..].Contains('.');
    }

    /// <summary>Field errors for the gift details; empty when valid. A send date may be today or up to a year ahead.</summary>
    public static IReadOnlyDictionary<string, string> Validate(string? email, string? recipientName, string? message, DateOnly? sendDate, bool? termsAccepted, DateOnly today)
    {
        var e = new Dictionary<string, string>();
        if (!IsValidEmail(email)) e["recipientEmail"] = "Enter a valid recipient email address.";
        if (recipientName is { Length: > MaxRecipientNameLength }) e["recipientName"] = $"Use at most {MaxRecipientNameLength} characters.";
        if (message is { Length: > MaxMessageLength }) e["message"] = $"Use at most {MaxMessageLength} characters.";
        if (sendDate is null) e["sendDate"] = "Choose the date the gift is sent.";
        else if (sendDate < today) e["sendDate"] = "The send date cannot be in the past.";
        else if (sendDate > today.AddDays(MaxSendDateDaysAhead)) e["sendDate"] = "Choose a send date within the next year.";
        if (termsAccepted != true) e["termsAccepted"] = "Accept the gift terms to continue.";
        return e;
    }

    /// <summary>Creates a gift from a validated cart line; the terms must have been accepted.</summary>
    public static Gift Create(Guid accountId, Guid cartLineId, string email, string? recipientName, string? message, DateOnly sendDate,
        Guid packageId, string packageName, string season, int year, string scope, Guid? tierId, int? rooms,
        IEnumerable<Guid> roomTypes, IEnumerable<Guid> areas, IEnumerable<CartAddOn> addOns, int termsVersion, DateTimeOffset now)
    {
        if (accountId == Guid.Empty || packageId == Guid.Empty) throw new ArgumentException("Account and package are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        return new Gift
        {
            Id = Guid.NewGuid(),
            AccountId = accountId,
            CartLineId = cartLineId,
            Token = NewToken(),
            RecipientEmail = email.Trim(),
            RecipientName = string.IsNullOrWhiteSpace(recipientName) ? null : recipientName.Trim(),
            Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim(),
            SendDate = sendDate,
            PackageId = packageId,
            PackageName = packageName,
            Season = season,
            Year = year,
            Scope = scope,
            TierId = tierId,
            Rooms = rooms,
            RoomTypesJson = JsonSerializer.Serialize(roomTypes),
            AreasJson = JsonSerializer.Serialize(areas),
            AddOnsJson = JsonSerializer.Serialize(addOns),
            TermsAccepted = true,
            TermsVersion = termsVersion,
            TermsAcceptedUtc = now,
            Status = GiftStatus.PendingPayment,
            CreatedUtc = now,
        };
    }

    /// <summary>Marks the gift paid so it is sent on its send date.</summary>
    public void MarkPaid(DateTimeOffset now)
    {
        if (Status != GiftStatus.PendingPayment) return;
        Status = GiftStatus.Scheduled;
        PaidUtc = now;
    }

    /// <summary>True when the gift is paid, not yet sent, and its send date has come.</summary>
    public bool IsDue(DateOnly today) => Status == GiftStatus.Scheduled && SendDate <= today;

    /// <summary>Marks the gift sent; once sent it is final and non-refundable.</summary>
    public void MarkSent(DateTimeOffset now)
    {
        if (Status != GiftStatus.Scheduled) return;
        Status = GiftStatus.Sent;
        SentUtc = now;
    }

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
