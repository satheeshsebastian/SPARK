using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;

namespace Spark.Application.Orders;

/// <summary>An order in the customer's history: its current service status and booking summary (AC-077).</summary>
public sealed record OrderSummaryView(
    Guid Id, string OrderNumber, DateTimeOffset PlacedUtc, string Status, long TotalMinor, string Plan, IReadOnlyList<string> BookingSummary, string? OpenRequestNumber);

/// <summary>A change or cancellation request as the customer sees it.</summary>
public sealed record ChangeRequestView(
    Guid Id, string Number, Guid OrderId, string Type, string Status, string Reason, DateOnly? RequestedDate, DateTimeOffset CreatedUtc, Guid? LocationId, string? LocationName);

/// <summary>The order with the immutable snapshot, exactly as purchased (AC-078). Never rebuilt from the live catalog.</summary>
public sealed record OrderDetailView(
    OrderSummaryView Summary, string PayMode, int InstallmentCount, long AmountPaidNowMinor, OrderSnapshot Snapshot, IReadOnlyList<ChangeRequestView> Requests);

public sealed record CreateChangeRequestInput(string? Type, string? Reason, string? RequestedDate);

public enum OrderOutcome { Ok, Invalid, NotFound }

public sealed record OrderResult<T>(OrderOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string>? Errors = null, string? Message = null);

public interface IOrderRepository
{
    /// <summary>The account's confirmed orders, newest first.</summary>
    Task<IReadOnlyList<PaymentSession>> ListOrdersAsync(Guid accountId, CancellationToken ct = default);
    /// <summary>A confirmed order of the account.</summary>
    Task<PaymentSession?> FindOrderAsync(Guid accountId, Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<ChangeRequest>> ListRequestsAsync(Guid accountId, CancellationToken ct = default);
    /// <summary>The OPEN requests of the given locations, oldest first: the staff queue of those locations.</summary>
    Task<IReadOnlyList<ChangeRequest>> ListOpenByLocationsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken ct = default);
    Task AddRequestAsync(ChangeRequest request, CancellationToken ct = default);
}

public interface IOrderService
{
    Task<IReadOnlyList<OrderSummaryView>> ListAsync(Guid accountId, CancellationToken ct = default);
    Task<OrderResult<OrderDetailView>> GetAsync(Guid accountId, Guid orderId, CancellationToken ct = default);
    /// <summary>Creates an OPEN request; the order is left unchanged (AC-079).</summary>
    Task<OrderResult<ChangeRequestView>> RequestChangeAsync(Guid accountId, Guid orderId, CreateChangeRequestInput? input, CancellationToken ct = default);
    /// <summary>The OPEN requests of the given locations (the location queue read by the staff review story).</summary>
    Task<IReadOnlyList<ChangeRequestView>> ListOpenForLocationsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken ct = default);
}

/// <summary>
/// Order history, tracking, the package snapshot and change/cancellation requests (UC-014; AC-077..AC-079). Everything shown comes from the
/// immutable order snapshot. A request never changes the order; it is queued for the staff of the order's location.
/// </summary>
public sealed class OrderService : IOrderService, IApplicationService
{
    public const string ReviewMessage = "Your order stays as it is until our staff review your request. We will email you the outcome.";

    private readonly IOrderRepository _orders;
    private readonly ICustomerProfileService _profiles;
    private readonly ILocationRepository _locations;
    private readonly ILocationService _areas;
    private readonly TimeProvider _time;

    public OrderService(IOrderRepository orders, ICustomerProfileService profiles, ILocationRepository locations, ILocationService areas, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(areas);
        _orders = orders;
        _profiles = profiles;
        _locations = locations;
        _areas = areas;
        _time = time ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<OrderSummaryView>> ListAsync(Guid accountId, CancellationToken ct = default)
    {
        var orders = await _orders.ListOrdersAsync(accountId, ct);
        var requests = await _orders.ListRequestsAsync(accountId, ct);
        return orders.Select(o => Summarize(o, requests)).OfType<OrderSummaryView>().ToList();
    }

    public async Task<OrderResult<OrderDetailView>> GetAsync(Guid accountId, Guid orderId, CancellationToken ct = default)
    {
        if (await _orders.FindOrderAsync(accountId, orderId, ct) is not { } order || OrderSnapshot.FromJson(order.SnapshotJson) is not { } snapshot)
            return new OrderResult<OrderDetailView>(OrderOutcome.NotFound, Message: "We could not find that order.");
        var requests = (await _orders.ListRequestsAsync(accountId, ct)).Where(r => r.OrderId == orderId).ToList();
        var views = new List<ChangeRequestView>();
        foreach (var r in requests) views.Add(await ToViewAsync(r, ct));
        return new OrderResult<OrderDetailView>(OrderOutcome.Ok, new OrderDetailView(
            Summarize(order, requests)!, order.PayMode, order.InstallmentCount, order.AmountDueNowMinor, snapshot, views));
    }

    public async Task<OrderResult<ChangeRequestView>> RequestChangeAsync(Guid accountId, Guid orderId, CreateChangeRequestInput? input, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var type = input?.Type?.Trim().ToUpperInvariant();
        if (!ChangeRequest.IsValidType(type)) errors["type"] = "Choose change or cancel.";
        var reason = input?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) errors["reason"] = "Please add a short note so staff know what to change.";
        else if (reason.Length > ChangeRequest.MaxReasonLength) errors["reason"] = $"Keep the note under {ChangeRequest.MaxReasonLength} characters.";
        DateOnly? requested = null;
        if (!string.IsNullOrWhiteSpace(input?.RequestedDate))
        {
            if (DateOnly.TryParseExact(input.RequestedDate.Trim(), "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d)) requested = d;
            else errors["requestedDate"] = "Enter the date as YYYY-MM-DD.";
        }
        if (errors.Count > 0) return new OrderResult<ChangeRequestView>(OrderOutcome.Invalid, Errors: errors);

        if (await _orders.FindOrderAsync(accountId, orderId, ct) is not { } order || OrderSnapshot.FromJson(order.SnapshotJson) is not { } snapshot)
            return new OrderResult<ChangeRequestView>(OrderOutcome.NotFound, Message: "We could not find that order.");

        var locationId = await ResolveLocationAsync(accountId, snapshot, ct);
        var request = ChangeRequest.Create(Guid.NewGuid(), orderId, accountId, locationId, type!, reason!, requested, _time.GetUtcNow());
        await _orders.AddRequestAsync(request, ct);
        return new OrderResult<ChangeRequestView>(OrderOutcome.Ok, await ToViewAsync(request, ct), Message: ReviewMessage);
    }

    public async Task<IReadOnlyList<ChangeRequestView>> ListOpenForLocationsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var list = new List<ChangeRequestView>();
        foreach (var r in await _orders.ListOpenByLocationsAsync(locationIds, ct)) list.Add(await ToViewAsync(r, ct));
        return list;
    }

    private OrderSummaryView? Summarize(PaymentSession order, IReadOnlyList<ChangeRequest> requests)
    {
        if (OrderSnapshot.FromJson(order.SnapshotJson) is not { } snapshot) return null;
        var open = requests.Where(r => r.OrderId == order.Id && r.Status == ChangeRequestStatus.Open).OrderByDescending(r => r.CreatedUtc).FirstOrDefault();
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        return new OrderSummaryView(
            order.Id, order.OrderNumber ?? "", order.CompletedUtc ?? order.CreatedUtc, Order.StatusOf(snapshot, open is not null, today), order.TotalMinor,
            string.Join(", ", snapshot.Lines.Select(l => l.Description)), snapshot.Lines.Select(BookingText).ToList(), open?.Number);
    }

    private static string BookingText(SnapshotLine l) =>
        $"{l.Description} - {(l.ServiceDate is { } d ? d.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture) : "date to be scheduled")}";

    private async Task<ChangeRequestView> ToViewAsync(ChangeRequest r, CancellationToken ct)
    {
        var name = r.LocationId is { } id ? (await _locations.FindAsync(id, ct))?.Name : null;
        return new ChangeRequestView(r.Id, r.Number, r.OrderId, r.Type, r.Status, r.Reason, r.RequestedDate, r.CreatedUtc, r.LocationId, name);
    }

    /// <summary>The order's location: where the home the first line was booked for is served (by its zip), else the first of the customer's homes that is served.</summary>
    private async Task<Guid?> ResolveLocationAsync(Guid accountId, OrderSnapshot snapshot, CancellationToken ct)
    {
        var homes = await _profiles.ListHomesAsync(accountId, ct);
        foreach (var line in snapshot.Lines)
            if (line.HomeLabel is { } label && homes.FirstOrDefault(h => HomeName(h) == label) is { } home
                && (home.LocationId ?? (await _areas.CheckServiceAreaAsync(home.Zip, ct)).LocationId) is { } id)
                return id;
        foreach (var home in homes)
            if ((home.LocationId ?? (await _areas.CheckServiceAreaAsync(home.Zip, ct)).LocationId) is { } id) return id;
        return null;
    }

    private static string HomeName(HomeDto h) => !string.IsNullOrWhiteSpace(h.Nickname) ? h.Nickname! : $"{h.Street}, {h.City} {h.State}";
}
