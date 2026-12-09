using Spark.Application.Authorization;
using Spark.Application.AdminPricing;
using Spark.Application.Loyalty;
using Spark.Application.Locations;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;
using Spark.Domain.Customers;
using Spark.Domain.Locations;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Domain.Plans;

namespace Spark.Application.Operations;

/// <summary>A confirmed order with the customer data staff operations need (contact, homes).</summary>
public sealed record OrderSource(PaymentSession Session, string CustomerName, string? Email, string? Phone, IReadOnlyList<CustomerHome> Homes);

/// <summary>A specialty request with its customer, the home it is for and the quote staff gave, if any.</summary>
public sealed record SpecialtySource(SpecialtyRequest Request, string CustomerName, CustomerHome? Home, SpecialtyQuote? Quote);

public enum OpsOutcome { Ok, Invalid, NotFound, Forbidden, GiftNonRefundable, CapacityConflict }

public sealed record OpsResult<T>(OpsOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string>? Errors = null, string? Message = null);

/// <summary>A booking row for staff. Crew managers get masked contact data and no money (AC-094).</summary>
public sealed record BookingView(
    Guid OrderId, string OrderNumber, Guid? LocationId, string? LocationName, string CustomerName, string? Phone, string? Email, bool ContactMasked,
    string Home, string Address, string PackageAndScope, DateOnly? ServiceDate, string Status, string? StaffNote, IReadOnlyList<string> Items, long? TotalMinor, bool IsGift);

public sealed record OrderLineView(string Description, string Tier, string Scope, long? PriceMinor, long? TotalMinor, IReadOnlyList<string> Items);

public sealed record RefundView(Guid Id, string OrderNumber, long AmountMinor, string Reason, DateTimeOffset AtUtc);

/// <summary>An order as staff see it: the immutable snapshot lines, refunds so far and whether a refund is possible.</summary>
public sealed record StaffOrderView(
    BookingView Summary, IReadOnlyList<OrderLineView> Lines, long? RefundedMinor, long? RefundableMinor, bool GiftSent, IReadOnlyList<RefundView> Refunds,
    IReadOnlyList<string> OpenRequests);

public sealed record RefundInput(long? AmountMinor, string? Reason);

public sealed record RefundOutcomeView(RefundView Refund, long RefundedMinor, long RefundableMinor, int LoyaltyReversedPoints, int LoyaltyRestoredPoints, Guid AuditEntryId);

public sealed record StatusInput(string? Status, string? Note);

public sealed record StatusView(string Status, string Label, string? Note, DateTimeOffset? UpdatedUtc);

public sealed record CapacityCell(DateOnly Date, int Booked, int Capacity, bool Full);

public sealed record CapacityRow(string PostalCode, IReadOnlyList<CapacityCell> Cells);

public sealed record CapacityGrid(Guid LocationId, string LocationName, IReadOnlyList<CapacityRow> Rows);

public sealed record CapacityInput(Guid? LocationId, string? PostalCode, DateOnly? Date, int? Capacity);

/// <summary>The answer to "may this booking be made": when full, the customer is offered other dates of the same location (AC-090).</summary>
public sealed record CapacityCheck(bool Allowed, Guid? LocationId, string? LocationName, int Capacity, int Booked, IReadOnlyList<DateOnly> AlternateDates);

public sealed record SpecialtyView(Guid Id, string Reference, string Customer, string What, string Detail, string Status, long? QuoteMinor, Guid? LocationId, string? LocationName);

public interface IBookingRepository
{
    Task<IReadOnlyList<OrderSource>> ListConfirmedOrdersAsync(CancellationToken ct = default);
    Task<OrderSource?> FindOrderAsync(Guid orderId, CancellationToken ct = default);
    /// <summary>Latest staff status row per order.</summary>
    Task<IReadOnlyList<OrderStatusUpdate>> ListLatestStatusesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct = default);
    Task AddStatusAsync(OrderStatusUpdate update, CancellationToken ct = default);
    Task<IReadOnlyList<OrderRefund>> ListRefundsAsync(Guid orderId, CancellationToken ct = default);
    Task AddRefundAsync(OrderRefund refund, CancellationToken ct = default);
    /// <summary>The cart line ids (snapshot line ids) among the given ones whose gift has been sent.</summary>
    Task<IReadOnlyList<Guid>> ListSentGiftLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListOpenRequestNumbersAsync(Guid orderId, CancellationToken ct = default);
    Task<IReadOnlyList<ServiceAreaCapacity>> ListAreaCapacityAsync(Guid locationId, DateOnly from, CancellationToken ct = default);
    Task<ServiceAreaCapacity?> FindAreaCapacityAsync(Guid locationId, string postalCode, DateOnly date, CancellationToken ct = default);
    Task AddAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default);
    Task SaveAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default);
    Task<IReadOnlyList<SpecialtySource>> ListSpecialtyAsync(CancellationToken ct = default);
    Task<SpecialtySource?> FindSpecialtyAsync(Guid requestId, CancellationToken ct = default);
    Task AddQuoteAsync(SpecialtyQuote quote, CancellationToken ct = default);
}

public interface IBookingService
{
    Task<OpsResult<IReadOnlyList<BookingView>>> ListBookingsAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default);
    Task<OpsResult<StaffOrderView>> GetOrderAsync(StaffPrincipal staff, Guid orderId, CancellationToken ct = default);
    Task<OpsResult<StatusView>> UpdateStatusAsync(StaffPrincipal staff, Guid orderId, StatusInput? input, CancellationToken ct = default);
    Task<OpsResult<RefundOutcomeView>> RefundAsync(StaffPrincipal staff, Guid orderId, RefundInput? input, CancellationToken ct = default);
    Task<OpsResult<CapacityGrid>> GetCapacityAsync(StaffPrincipal staff, Guid locationId, DateOnly? from, int? days, CancellationToken ct = default);
    Task<OpsResult<CapacityGrid>> SetCapacityAsync(StaffPrincipal staff, CapacityInput? input, CancellationToken ct = default);
    /// <summary>Whether a visit to a service area on a date still fits; otherwise the other dates of that location on offer.</summary>
    Task<CapacityCheck?> CheckCapacityAsync(string? postalCode, DateOnly date, CancellationToken ct = default);
    Task<OpsResult<IReadOnlyList<SpecialtyView>>> ListSpecialtyAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default);
    Task<OpsResult<SpecialtyView>> QuoteSpecialtyAsync(StaffPrincipal staff, Guid requestId, long? amountMinor, CancellationToken ct = default);
    /// <summary>The status staff set on an order of this customer, shown in order tracking (AC-091). Null when the order is not theirs.</summary>
    Task<StatusView?> GetTrackingAsync(Guid accountId, Guid orderId, CancellationToken ct = default);
}

/// <summary>
/// Location staff operations (UC-019; AC-090..AC-094): capacity per service area and date, bookings and orders scoped to the staff member's
/// locations, order status and specialty quotes, and refunds. Crew managers see masked contact data and no money (ASSUMPTION-011).
/// A refund writes the audit log and adjusts loyalty points; a sent gift is never refundable (Q8).
/// </summary>
public sealed class BookingService : IBookingService, IApplicationService
{
    private readonly IBookingRepository _repo;
    private readonly ILocationRepository _locations;
    private readonly IAvailabilityRepository _dayCapacity;
    private readonly IStaffRoleService _staff;
    private readonly IAuditLog _audit;
    private readonly ILoyaltyLedgerService _loyalty;
    private readonly TimeProvider _time;

    public BookingService(
        IBookingRepository repo, ILocationRepository locations, IAvailabilityRepository dayCapacity, IStaffRoleService staff, IAuditLog audit,
        ILoyaltyLedgerService loyalty, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(dayCapacity);
        ArgumentNullException.ThrowIfNull(staff);
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(loyalty);
        _repo = repo;
        _locations = locations;
        _dayCapacity = dayCapacity;
        _staff = staff;
        _audit = audit;
        _loyalty = loyalty;
        _time = time ?? TimeProvider.System;
    }

    // ---- bookings and orders ----

    public async Task<OpsResult<IReadOnlyList<BookingView>>> ListBookingsAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!Has(staff, StaffPermission.ViewBookings) || (locationId is { } l && !InScope(staff, l)))
            return new OpsResult<IReadOnlyList<BookingView>>(OpsOutcome.Forbidden);
        var locations = await _locations.ListAsync(ct);
        var orders = await _repo.ListConfirmedOrdersAsync(ct);
        var statuses = (await _repo.ListLatestStatusesAsync(orders.Select(o => o.Session.Id).ToList(), ct)).ToDictionary(s => s.OrderId);
        var views = new List<BookingView>();
        foreach (var o in orders)
        {
            var location = LocationOf(o, locations);
            if (!InScope(staff, location?.Id) || (locationId is { } want && location?.Id != want)) continue;
            if (ToView(staff, o, location, statuses.GetValueOrDefault(o.Session.Id)) is { } v) views.Add(v);
        }
        return new OpsResult<IReadOnlyList<BookingView>>(OpsOutcome.Ok, views.OrderBy(v => v.ServiceDate ?? DateOnly.MaxValue).ThenBy(v => v.OrderNumber, StringComparer.Ordinal).ToList());
    }

    public async Task<OpsResult<StaffOrderView>> GetOrderAsync(StaffPrincipal staff, Guid orderId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!Has(staff, StaffPermission.ViewBookings)) return new OpsResult<StaffOrderView>(OpsOutcome.Forbidden);
        var (order, location, snapshot) = await LoadAsync(orderId, ct);
        if (order is null || snapshot is null) return new OpsResult<StaffOrderView>(OpsOutcome.NotFound, Message: "We could not find that order.");
        if (!InScope(staff, location?.Id)) return new OpsResult<StaffOrderView>(OpsOutcome.Forbidden);

        var status = (await _repo.ListLatestStatusesAsync([orderId], ct)).FirstOrDefault();
        var refunds = await _repo.ListRefundsAsync(orderId, ct);
        var refunded = refunds.Sum(r => r.AmountMinor);
        var money = !IsCrew(staff);
        var lines = snapshot.Lines.Select(l => new OrderLineView(
            l.Description, l.Tier, l.Scope, money ? l.Price.Minor : null, money ? l.Total.Minor : null, ItemsOf(l))).ToList();
        var giftSent = await HasSentGiftAsync(snapshot, ct);
        var view = new StaffOrderView(
            ToView(staff, order, location, status)!, lines, money ? refunded : null, money ? Math.Max(0, order.Session.TotalMinor - refunded) : null, giftSent,
            money ? refunds.Select(ToRefundView).ToList() : [], await _repo.ListOpenRequestNumbersAsync(orderId, ct));
        return new OpsResult<StaffOrderView>(OpsOutcome.Ok, view);
    }

    public async Task<OpsResult<StatusView>> UpdateStatusAsync(StaffPrincipal staff, Guid orderId, StatusInput? input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var (order, location, _) = await LoadAsync(orderId, ct);
        if (order is null) return new OpsResult<StatusView>(OpsOutcome.NotFound, Message: "We could not find that order.");
        if (!Has(staff, StaffPermission.UpdateOrderStatus) || !InScope(staff, location?.Id)) return new OpsResult<StatusView>(OpsOutcome.Forbidden);

        var errors = Booking.ValidateStatus(input?.Status, input?.Note);
        if (errors.Count > 0) return new OpsResult<StatusView>(OpsOutcome.Invalid, Errors: errors);
        var update = OrderStatusUpdate.Create(orderId, input!.Status!.Trim().ToUpperInvariant(), input.Note, staff.StaffId, _time.GetUtcNow());
        await _repo.AddStatusAsync(update, ct);
        return new OpsResult<StatusView>(OpsOutcome.Ok, ToStatus(update));
    }

    public async Task<StatusView?> GetTrackingAsync(Guid accountId, Guid orderId, CancellationToken ct = default)
    {
        var order = await _repo.FindOrderAsync(orderId, ct);
        if (order is null || order.Session.AccountId != accountId) return null;
        var latest = (await _repo.ListLatestStatusesAsync([orderId], ct)).FirstOrDefault();
        return ToStatus(latest);
    }

    // ---- refunds ----

    public async Task<OpsResult<RefundOutcomeView>> RefundAsync(StaffPrincipal staff, Guid orderId, RefundInput? input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var (order, location, snapshot) = await LoadAsync(orderId, ct);
        if (order is null || snapshot is null) return new OpsResult<RefundOutcomeView>(OpsOutcome.NotFound, Message: "We could not find that order.");
        if (!Has(staff, StaffPermission.IssueRefunds) || !InScope(staff, location?.Id)) return new OpsResult<RefundOutcomeView>(OpsOutcome.Forbidden);

        // A sent gift is final (AC-093): refused before anything else, no money moves.
        if (await HasSentGiftAsync(snapshot, ct))
            return new OpsResult<RefundOutcomeView>(OpsOutcome.GiftNonRefundable, Message: GiftNonRefundableMessage);

        var refunded = (await _repo.ListRefundsAsync(orderId, ct)).Sum(r => r.AmountMinor);
        var remaining = Math.Max(0, order.Session.TotalMinor - refunded);
        var errors = Booking.ValidateRefund(input?.AmountMinor, input?.Reason, remaining);
        if (errors.Count > 0) return new OpsResult<RefundOutcomeView>(OpsOutcome.Invalid, Errors: errors);

        var amount = input!.AmountMinor!.Value;
        var number = order.Session.OrderNumber ?? orderId.ToString("N")[..8];
        var auditId = await _audit.RecordAsync(
            staff.StaffId, AuditEntry.AreaRefund, $"Refund {number}",
            refunded > 0 ? $"Refunded so far {Booking.Money(refunded)}" : "", $"{Booking.Money(amount)}: {input.Reason!.Trim()}", ct);
        var refund = OrderRefund.Create(orderId, number, amount, input.Reason!, staff.StaffId, auditId, _time.GetUtcNow());
        await _repo.AddRefundAsync(refund, ct);

        var points = await _loyalty.RefundAsync(order.Session.AccountId, number, ct);
        return new OpsResult<RefundOutcomeView>(OpsOutcome.Ok, new RefundOutcomeView(
            ToRefundView(refund), refunded + amount, remaining - amount, points.ReversedPoints, points.RestoredPoints, auditId));
    }

    public const string GiftNonRefundableMessage = "This gift has already been sent to its recipient. Sent gifts are non-refundable.";

    // ---- capacity ----

    public async Task<OpsResult<CapacityGrid>> GetCapacityAsync(StaffPrincipal staff, Guid locationId, DateOnly? from, int? days, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!Has(staff, StaffPermission.SetCapacity) || !InScope(staff, locationId)) return new OpsResult<CapacityGrid>(OpsOutcome.Forbidden);
        var location = await _locations.FindAsync(locationId, ct);
        if (location is null) return new OpsResult<CapacityGrid>(OpsOutcome.NotFound, Message: "Location not found.");
        var start = from ?? Availability.TodayAt(location.TimeZone, _time.GetUtcNow());
        var count = Math.Clamp(days ?? 4, 1, 14);
        return new OpsResult<CapacityGrid>(OpsOutcome.Ok, await BuildGridAsync(location, start, count, ct));
    }

    public async Task<OpsResult<CapacityGrid>> SetCapacityAsync(StaffPrincipal staff, CapacityInput? input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (input?.LocationId is not { } locationId)
            return new OpsResult<CapacityGrid>(OpsOutcome.Invalid, Errors: new Dictionary<string, string> { ["locationId"] = "Choose a location." });
        if (!Has(staff, StaffPermission.SetCapacity) || !InScope(staff, locationId)) return new OpsResult<CapacityGrid>(OpsOutcome.Forbidden);
        var location = await _locations.FindAsync(locationId, ct);
        if (location is null) return new OpsResult<CapacityGrid>(OpsOutcome.NotFound, Message: "Location not found.");

        var today = Availability.TodayAt(location.TimeZone, _time.GetUtcNow());
        var errors = Booking.ValidateCapacity(input.Capacity, input.PostalCode, location.PostalCodes, input.Date, today);
        if (errors.Count > 0) return new OpsResult<CapacityGrid>(OpsOutcome.Invalid, Errors: errors);

        var zip = input.PostalCode!.Trim();
        var date = input.Date!.Value;
        var booked = BookedCounts(await _repo.ListConfirmedOrdersAsync(ct)).GetValueOrDefault((zip, date));
        if (input.Capacity < booked)
            return new OpsResult<CapacityGrid>(OpsOutcome.CapacityConflict,
                Message: $"{zip} already has {booked} booking{(booked == 1 ? "" : "s")} on {date:MMM d}. Capacity cannot be set below that.");

        var now = _time.GetUtcNow();
        if (await _repo.FindAreaCapacityAsync(locationId, zip, date, ct) is { } existing)
        {
            existing.Set(input.Capacity!.Value, staff.StaffId, now);
            await _repo.SaveAreaCapacityAsync(existing, ct);
        }
        else await _repo.AddAreaCapacityAsync(ServiceAreaCapacity.Create(locationId, zip, date, input.Capacity!.Value, staff.StaffId, now), ct);
        return new OpsResult<CapacityGrid>(OpsOutcome.Ok, await BuildGridAsync(location, date, 1, ct));
    }

    public async Task<CapacityCheck?> CheckCapacityAsync(string? postalCode, DateOnly date, CancellationToken ct = default)
    {
        var zip = postalCode?.Trim();
        if (string.IsNullOrEmpty(zip)) return null;
        var location = (await _locations.ListAsync(ct)).FirstOrDefault(l => l.Serves(zip));
        if (location is null) return null;

        var booked = BookedCounts(await _repo.ListConfirmedOrdersAsync(ct));
        var areaRows = await _repo.ListAreaCapacityAsync(location.Id, date, ct);
        var dayRows = await _dayCapacity.ListFromAsync(location.Id, date, ct);
        int Cap(DateOnly d) => EffectiveCapacity(location, areaRows, dayRows, zip, d);
        int Booked(DateOnly d) => booked.GetValueOrDefault((zip, d));

        var capacity = Cap(date);
        if (Booked(date) < capacity) return new CapacityCheck(true, location.Id, location.Name, capacity, Booked(date), []);

        var alternates = new List<DateOnly>();
        for (var i = 1; i <= Booking.AlternateSearchDays && alternates.Count < Booking.AlternateDateCount; i++)
        {
            var d = date.AddDays(i);
            if (Booked(d) < Cap(d)) alternates.Add(d);
        }
        return new CapacityCheck(false, location.Id, location.Name, capacity, Booked(date), alternates);
    }

    // ---- specialty requests ----

    public async Task<OpsResult<IReadOnlyList<SpecialtyView>>> ListSpecialtyAsync(StaffPrincipal staff, Guid? locationId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (!Has(staff, StaffPermission.ViewBookings) || (locationId is { } l && !InScope(staff, l)))
            return new OpsResult<IReadOnlyList<SpecialtyView>>(OpsOutcome.Forbidden);
        var locations = await _locations.ListAsync(ct);
        var views = new List<SpecialtyView>();
        foreach (var s in await _repo.ListSpecialtyAsync(ct))
        {
            var location = s.Home is null ? null : locations.FirstOrDefault(x => x.PostalCodes.Contains(s.Home.Zip));
            if (!InScope(staff, location?.Id) || (locationId is { } want && location?.Id != want)) continue;
            views.Add(ToSpecialty(s, location));
        }
        return new OpsResult<IReadOnlyList<SpecialtyView>>(OpsOutcome.Ok, views.OrderBy(v => v.Status == "NEEDS_QUOTE" ? 0 : 1).ThenBy(v => v.Reference, StringComparer.Ordinal).ToList());
    }

    public async Task<OpsResult<SpecialtyView>> QuoteSpecialtyAsync(StaffPrincipal staff, Guid requestId, long? amountMinor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var source = await _repo.FindSpecialtyAsync(requestId, ct);
        if (source is null) return new OpsResult<SpecialtyView>(OpsOutcome.NotFound, Message: "We could not find that request.");
        var location = source.Home is null ? null : (await _locations.ListAsync(ct)).FirstOrDefault(x => x.PostalCodes.Contains(source.Home.Zip));
        if (!Has(staff, StaffPermission.UpdateOrderStatus) || !InScope(staff, location?.Id)) return new OpsResult<SpecialtyView>(OpsOutcome.Forbidden);

        var errors = new Dictionary<string, string>();
        if (amountMinor is null or <= 0 or > Booking.MaxAmountMinor) errors["amount"] = "Enter a quote amount greater than zero.";
        if (source.Quote is not null) errors["amount"] = "This request already has a quote.";
        if (errors.Count > 0) return new OpsResult<SpecialtyView>(OpsOutcome.Invalid, Errors: errors);

        var quote = SpecialtyQuote.Create(requestId, amountMinor!.Value, staff.StaffId, _time.GetUtcNow());
        await _repo.AddQuoteAsync(quote, ct);
        return new OpsResult<SpecialtyView>(OpsOutcome.Ok, ToSpecialty(source with { Quote = quote }, location));
    }

    // ---- helpers ----

    private async Task<(OrderSource? Order, Location? Location, OrderSnapshot? Snapshot)> LoadAsync(Guid orderId, CancellationToken ct)
    {
        var order = await _repo.FindOrderAsync(orderId, ct);
        if (order is null || OrderSnapshot.FromJson(order.Session.SnapshotJson) is not { } snapshot) return (null, null, null);
        return (order, LocationOf(order, await _locations.ListAsync(ct)), snapshot);
    }

    private async Task<bool> HasSentGiftAsync(OrderSnapshot snapshot, CancellationToken ct) =>
        snapshot.Lines.Any(l => l.Recipient is not null) && (await _repo.ListSentGiftLinesAsync(snapshot.Lines.Select(l => l.LineId).ToList(), ct)).Count > 0;

    private bool Has(StaffPrincipal p, StaffPermission permission) =>
        _staff.Authorize(p, [StaffPermission.StaffAccess, permission], null) == AccessDecision.Allowed;

    /// <summary>Central Admin sees every location; other staff only their own. An order without a known location is Central Admin only.</summary>
    private static bool InScope(StaffPrincipal p, Guid? locationId) =>
        StaffPolicy.Allows(p.Role, StaffPermission.ViewAllLocations) || (locationId is { } l && p.LocationIds.Contains(l));

    private static bool IsCrew(StaffPrincipal p) => p.Role == StaffRole.LocationCrewManager;

    private async Task<CapacityGrid> BuildGridAsync(Location location, DateOnly start, int days, CancellationToken ct)
    {
        var booked = BookedCounts(await _repo.ListConfirmedOrdersAsync(ct));
        var areaRows = await _repo.ListAreaCapacityAsync(location.Id, start, ct);
        var dayRows = await _dayCapacity.ListFromAsync(location.Id, start, ct);
        var rows = location.PostalCodes.Select(zip => new CapacityRow(zip, Enumerable.Range(0, days).Select(i =>
        {
            var d = start.AddDays(i);
            var cap = EffectiveCapacity(location, areaRows, dayRows, zip, d);
            var b = booked.GetValueOrDefault((zip, d));
            return new CapacityCell(d, b, cap, b >= cap);
        }).ToList())).ToList();
        return new CapacityGrid(location.Id, location.Name, rows);
    }

    /// <summary>The service-area row wins, then the day override of the location, then its default capacity.</summary>
    private static int EffectiveCapacity(Location location, IEnumerable<ServiceAreaCapacity> areaRows, IEnumerable<LocationDayCapacity> dayRows, string zip, DateOnly date) =>
        areaRows.FirstOrDefault(r => r.PostalCode == zip && r.Date == date)?.Capacity
        ?? dayRows.LastOrDefault(r => r.Date == date)?.Capacity
        ?? location.DefaultCapacity;

    private static Dictionary<(string Zip, DateOnly Date), int> BookedCounts(IEnumerable<OrderSource> orders)
    {
        var counts = new Dictionary<(string, DateOnly), int>();
        foreach (var o in orders)
        {
            if (OrderSnapshot.FromJson(o.Session.SnapshotJson) is not { } snapshot) continue;
            foreach (var line in snapshot.Lines)
            {
                if (line.ServiceDate is not { } date || HomeOf(o, line) is not { } home) continue;
                counts[(home.Zip, date)] = counts.GetValueOrDefault((home.Zip, date)) + 1;
            }
        }
        return counts;
    }

    private static CustomerHome? HomeOf(OrderSource o, SnapshotLine line) =>
        line.HomeLabel is { } label ? o.Homes.FirstOrDefault(h => HomeName(h) == label) : null;

    private static string HomeName(CustomerHome h) => !string.IsNullOrWhiteSpace(h.Nickname) ? h.Nickname! : $"{h.Street}, {h.City} {h.State}";

    private static string Address(CustomerHome h) => $"{h.Street}, {h.City} {h.State} {h.Zip}";

    private static Location? LocationOf(OrderSource o, IReadOnlyList<Location> locations)
    {
        if (OrderSnapshot.FromJson(o.Session.SnapshotJson) is not { } snapshot) return null;
        foreach (var line in snapshot.Lines)
            if (HomeOf(o, line) is { } home && locations.FirstOrDefault(l => l.PostalCodes.Contains(home.Zip)) is { } l) return l;
        return null;
    }

    private static IReadOnlyList<string> ItemsOf(SnapshotLine l) =>
        (l.Interior?.Items ?? []).Concat(l.Exterior?.Items ?? []).Select(i => $"{i.Item} x{i.Qty} ({i.Scope})")
        .Concat(l.AddOns.Select(a => $"{a.Item} x{a.Qty} (add-on)")).ToList();

    private static BookingView? ToView(StaffPrincipal staff, OrderSource o, Location? location, OrderStatusUpdate? status)
    {
        if (OrderSnapshot.FromJson(o.Session.SnapshotJson) is not { } snapshot) return null;
        var crew = IsCrew(staff);
        var homes = snapshot.Lines.Select(l => HomeOf(o, l)).OfType<CustomerHome>().ToList();
        var first = homes.FirstOrDefault();
        var dates = snapshot.Lines.Where(l => l.ServiceDate is not null).Select(l => l.ServiceDate!.Value).ToList();
        return new BookingView(
            o.Session.Id, o.Session.OrderNumber ?? "", location?.Id, location?.Name, o.CustomerName, o.Phone,
            crew ? Booking.MaskEmail(o.Email) : o.Email, crew,
            first is null ? snapshot.Lines.Select(l => l.HomeLabel ?? "").FirstOrDefault() ?? "" : HomeName(first), first is null ? "" : Address(first),
            string.Join("; ", snapshot.Lines.Select(l => l.Description)), dates.Count == 0 ? null : dates.Min(),
            status?.Status ?? BookingStatus.Confirmed, status?.Note, snapshot.Lines.SelectMany(ItemsOf).ToList(),
            crew ? null : o.Session.TotalMinor, snapshot.Lines.Any(l => l.Recipient is not null));
    }

    private static StatusView ToStatus(OrderStatusUpdate? u) =>
        u is null ? new StatusView(BookingStatus.Confirmed, BookingStatus.Label(BookingStatus.Confirmed), null, null)
                  : new StatusView(u.Status, BookingStatus.Label(u.Status), u.Note, u.AtUtc);

    private static RefundView ToRefundView(OrderRefund r) => new(r.Id, r.OrderNumber, r.AmountMinor, r.Reason, r.AtUtc);

    private static SpecialtyView ToSpecialty(SpecialtySource s, Location? location) => new(
        s.Request.Id, Booking.QuoteRef(s.Request.Id), s.CustomerName, s.Request.RequestType, s.Request.Description,
        s.Quote is null ? "NEEDS_QUOTE" : "QUOTED", s.Quote?.AmountMinor, location?.Id, location?.Name);
}
