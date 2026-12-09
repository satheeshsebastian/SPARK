using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Domain.Catalog;
using Spark.Domain.Gifts;
using Spark.Domain.Locations;

namespace Spark.Application.Gifts;

/// <summary>An Interior room type the recipient can pick.</summary>
public sealed record GiftRoomTypeOption(Guid Id, string Name);

/// <summary>Whether an address is served and, when it is, the dates the serving location can book.</summary>
public sealed record GiftServiceAreaView(bool Serviceable, string? LocationName, IReadOnlyList<DateOnly> Dates);

/// <summary>What the recipient sees when opening a valid gift link (SCR-026).</summary>
public sealed record GiftRedeemView(
    string? SenderName, string? RecipientName, string PackageName, string Season, int Year, string Scope, string? Tier, int? Rooms,
    string? Message, bool NeedsRoomTypes, IReadOnlyList<GiftRoomTypeOption> RoomTypes, GiftServiceAreaView? ServiceArea);

/// <summary>The address, chosen room types and chosen date a recipient submits.</summary>
public sealed record GiftRedeemRequest(string? Street, string? City, string? Zip, IReadOnlyList<Guid>? RoomTypes, DateOnly? Date);

/// <summary>Outcome of opening or redeeming a link. NotFound = unknown link; Gone = expired or already redeemed; OutOfArea and Unavailable = address or date cannot be booked.</summary>
public enum GiftRedeemOutcome { Ok, Invalid, NotFound, Gone, OutOfArea, Unavailable }

public sealed record GiftRedeemResult(
    GiftRedeemOutcome Outcome, GiftRedeemView? View = null, GiftRedemption? Redemption = null,
    IReadOnlyDictionary<string, string>? Errors = null, string? Message = null);

public interface IGiftRedemptionRepository
{
    Task<Gift?> FindGiftByTokenAsync(string token, CancellationToken ct = default);
    Task<GiftRedemption?> FindByGiftAsync(Guid giftId, CancellationToken ct = default);
    /// <summary>Redemptions already booked at the location on or after the day, counted per date.</summary>
    Task<IReadOnlyDictionary<DateOnly, int>> CountByDateAsync(Guid locationId, DateOnly from, CancellationToken ct = default);
    /// <summary>Stores the booking; false when the gift already has one (lost a redemption race).</summary>
    Task<bool> TryAddAsync(GiftRedemption redemption, CancellationToken ct = default);
}

public interface IGiftRedemptionService
{
    /// <summary>Opens a gift link. With a ZIP, also reports whether it is served and the dates available (AC-075, AC-076).</summary>
    Task<GiftRedeemResult> OpenAsync(string? token, string? zip, CancellationToken ct = default);

    /// <summary>Books the gift at the location serving the address (AC-075); an invalid, expired or redeemed link books nothing (AC-076).</summary>
    Task<GiftRedeemResult> RedeemAsync(string? token, GiftRedeemRequest? request, CancellationToken ct = default);
}

/// <summary>
/// Gift redemption by the recipient (UC-012; AC-075, AC-076). The link must belong to a sent, unexpired, not yet redeemed gift; the
/// address must be inside a service area; room types are required when the package has an Interior part; the date must be one the
/// serving location can still book.
/// </summary>
public sealed class GiftRedemptionService : IGiftRedemptionService, IApplicationService
{
    /// <summary>How many bookable dates are offered at most.</summary>
    public const int MaxDates = 14;

    private const int SearchDays = 120;
    private const int MaxTokenLength = 128;

    private readonly IGiftRedemptionRepository _repo;
    private readonly ILocationService _locations;
    private readonly ILocationRepository _locationRepo;
    private readonly IAvailabilityRepository _capacity;
    private readonly ITierRepository _tiers;
    private readonly ICustomerProfileRepository _accounts;
    private readonly TimeProvider _time;

    public GiftRedemptionService(IGiftRedemptionRepository repo, ILocationService locations, ILocationRepository locationRepo,
        IAvailabilityRepository capacity, ITierRepository tiers, ICustomerProfileRepository accounts, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(locationRepo);
        ArgumentNullException.ThrowIfNull(capacity);
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(accounts);
        _repo = repo;
        _locations = locations;
        _locationRepo = locationRepo;
        _capacity = capacity;
        _tiers = tiers;
        _accounts = accounts;
        _time = time ?? TimeProvider.System;
    }

    public async Task<GiftRedeemResult> OpenAsync(string? token, string? zip, CancellationToken ct = default)
    {
        var (gift, failure) = await FindRedeemableAsync(token, ct);
        if (gift is null) return failure!;

        GiftServiceAreaView? area = null;
        if (GiftRedemption.NormalizeZip(zip) is { } z) area = (await ResolveAsync(z, ct)).View;
        return new GiftRedeemResult(GiftRedeemOutcome.Ok, await ViewAsync(gift, area, ct));
    }

    public async Task<GiftRedeemResult> RedeemAsync(string? token, GiftRedeemRequest? request, CancellationToken ct = default)
    {
        var (gift, failure) = await FindRedeemableAsync(token, ct);
        if (gift is null) return failure!;

        var errors = new Dictionary<string, string>(GiftRedemption.ValidateAddress(request?.Street, request?.City, request?.Zip));
        if (request?.Date is null) errors["date"] = "Choose an available date.";
        var roomTypes = request?.RoomTypes ?? [];
        var needsRooms = GiftRedemption.NeedsRoomTypes(gift.Scope);
        if (needsRooms) await ValidateRoomTypesAsync(gift, roomTypes, errors, ct);
        if (errors.Count > 0) return new GiftRedeemResult(GiftRedeemOutcome.Invalid, Errors: errors);

        var zip = GiftRedemption.NormalizeZip(request!.Zip)!;
        var (view, location, bookable) = await ResolveAsync(zip, ct);
        if (!view.Serviceable || location is null)
            return new GiftRedeemResult(GiftRedeemOutcome.OutOfArea, Message: "That address is outside our service areas, so a date cannot be chosen.");
        if (!bookable.Contains(request.Date!.Value))
            return new GiftRedeemResult(GiftRedeemOutcome.Unavailable, Message: "That date is not available. Choose another date.");

        var redemption = GiftRedemption.Create(gift.Id, location.Id, location.Name, request.Street!, request.City!, zip,
            needsRooms ? roomTypes : [], request.Date.Value, _time.GetUtcNow());
        if (!await _repo.TryAddAsync(redemption, ct))
            return new GiftRedeemResult(GiftRedeemOutcome.Gone, Message: "This gift has already been redeemed.");
        return new GiftRedeemResult(GiftRedeemOutcome.Ok, Redemption: redemption);
    }

    private async Task<(Gift? Gift, GiftRedeemResult? Failure)> FindRedeemableAsync(string? token, CancellationToken ct)
    {
        var t = token?.Trim();
        if (string.IsNullOrEmpty(t) || t.Length > MaxTokenLength || await _repo.FindGiftByTokenAsync(t, ct) is not { } gift)
            return (null, new GiftRedeemResult(GiftRedeemOutcome.NotFound, Message: "This gift link is not valid."));
        if (gift.Status != GiftStatus.Sent || !GiftRedemption.IsLinkValid(gift.SentUtc, _time.GetUtcNow()))
            return (null, new GiftRedeemResult(GiftRedeemOutcome.Gone, Message: "This gift link has expired or cannot be used."));
        if (await _repo.FindByGiftAsync(gift.Id, ct) is not null)
            return (null, new GiftRedeemResult(GiftRedeemOutcome.Gone, Message: "This gift has already been redeemed."));
        return (gift, null);
    }

    private async Task ValidateRoomTypesAsync(Gift gift, IReadOnlyList<Guid> chosen, Dictionary<string, string> errors, CancellationToken ct)
    {
        var allowed = (await _tiers.ListRoomTypesAsync(AreaKind.Interior, ct)).Where(r => r.Active).Select(r => r.Id).ToHashSet();
        if (gift.Rooms is { } rooms && chosen.Count != rooms)
            errors["roomTypes"] = $"Choose {rooms} {(rooms == 1 ? "room type" : "room types")}.";
        else if (chosen.Count == 0)
            errors["roomTypes"] = "Choose the room types.";
        else if (chosen.Any(id => !allowed.Contains(id)))
            errors["roomTypes"] = "Choose room types from the list.";
    }

    private async Task<(GiftServiceAreaView View, Location? Location, HashSet<DateOnly> Bookable)> ResolveAsync(string zip, CancellationToken ct)
    {
        var area = await _locations.CheckServiceAreaAsync(zip, ct);
        var location = area.Serviceable && area.LocationId is { } id ? await _locationRepo.FindAsync(id, ct) : null;
        if (location is null || !location.Active) return (new GiftServiceAreaView(false, null, []), null, []);

        var today = Availability.TodayAt(location.TimeZone, _time.GetUtcNow());
        var overrides = (await _capacity.ListFromAsync(location.Id, today, ct)).GroupBy(o => o.Date).ToDictionary(g => g.Key, g => g.Last().Capacity);
        var booked = await _repo.CountByDateAsync(location.Id, today, ct);
        var dates = new List<DateOnly>();
        for (var i = 0; i < SearchDays && dates.Count < MaxDates; i++)
        {
            var d = today.AddDays(Availability.LeadDays + i);
            var capacity = overrides.TryGetValue(d, out var cap) ? cap : location.DefaultCapacity;
            if (capacity - booked.GetValueOrDefault(d) > 0) dates.Add(d);
        }
        return (new GiftServiceAreaView(true, location.Name, dates), location, dates.ToHashSet());
    }

    private async Task<GiftRedeemView> ViewAsync(Gift gift, GiftServiceAreaView? area, CancellationToken ct)
    {
        var sender = (await _accounts.GetAccountContactAsync(gift.AccountId, ct))?.Name;
        var tier = gift.TierId is { } tierId ? (await _tiers.FindTierAsync(tierId, ct))?.Name : null;
        var needs = GiftRedemption.NeedsRoomTypes(gift.Scope);
        var rooms = needs
            ? (await _tiers.ListRoomTypesAsync(AreaKind.Interior, ct)).Where(r => r.Active).Select(r => new GiftRoomTypeOption(r.Id, r.Name)).ToList()
            : [];
        return new GiftRedeemView(sender, gift.RecipientName, gift.PackageName, gift.Season, gift.Year, gift.Scope, tier, gift.Rooms, gift.Message, needs, rooms, area);
    }
}
