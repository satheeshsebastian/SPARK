using FluentAssertions;
using NSubstitute;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Application.Orders;
using Spark.Domain.Locations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;

namespace Spark.Application.Tests.Orders;

public class OrderServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeOrders : IOrderRepository
    {
        public List<PaymentSession> Sessions { get; } = [];
        public List<ChangeRequest> Requests { get; } = [];

        public Task<IReadOnlyList<PaymentSession>> ListOrdersAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PaymentSession>>(Sessions.Where(s => s.AccountId == accountId && s.Status == PaymentStatus.Confirmed).ToList());

        public Task<PaymentSession?> FindOrderAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
            Task.FromResult(Sessions.FirstOrDefault(s => s.Id == id && s.AccountId == accountId && s.Status == PaymentStatus.Confirmed));

        public Task<IReadOnlyList<ChangeRequest>> ListRequestsAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ChangeRequest>>(Requests.Where(r => r.AccountId == accountId).ToList());

        public Task<IReadOnlyList<ChangeRequest>> ListOpenByLocationsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ChangeRequest>>(Requests.Where(r => r.Status == ChangeRequestStatus.Open && r.LocationId is { } l && locationIds.Contains(l)).ToList());

        public Task AddRequestAsync(ChangeRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.CompletedTask;
        }
    }

    private readonly Guid _account = Guid.NewGuid();
    private readonly Guid _locationId = Guid.NewGuid();
    private readonly FakeOrders _repo = new();
    private readonly ICustomerProfileService _profiles = Substitute.For<ICustomerProfileService>();
    private readonly ILocationRepository _locations = Substitute.For<ILocationRepository>();
    private readonly ILocationService _areas = Substitute.For<ILocationService>();
    private readonly OrderService _sut;

    public OrderServiceTests()
    {
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);
        _profiles.ListHomesAsync(_account, Arg.Any<CancellationToken>()).Returns(
            [new HomeDto(Guid.NewGuid(), "Maple Lane", "412 Maple St", "Plano", "TX", "75074", "US", "single-family", 2400, null, false, null)]);
        _areas.CheckServiceAreaAsync("75074", Arg.Any<CancellationToken>()).Returns(new ServiceAreaResult(true, _locationId, "Plano"));
        _locations.FindAsync(_locationId, Arg.Any<CancellationToken>()).Returns(Location.Create("Plano", "America/Chicago", ["75074"], 4));
        _sut = new OrderService(_repo, _profiles, _locations, _areas, clock);
    }

    private static SnapshotMoney M(long minor) => new(minor);

    private static OrderSnapshot Snapshot(DateOnly? date, string homeLabel = "Maple Lane", string name = "Fall Cozy Home") => new(
        1, "pv_1", "USD",
        [new SnapshotLine(
            Guid.NewGuid(), Guid.NewGuid(), name, 7, "FALL", "Fall", 2026, "SIGNATURE", "BOTH", ["Interior", "Exterior"], $"{name} (both parts)", date, homeLabel, null,
            new SnapshotInterior(3, 4, ["Living room", "Dining room", "Bedroom", "Kitchen"], M(56000), 1, M(13000),
                [new SnapshotItem("Living room", "Mantel garland", "MG-1", 1, null)]),
            new SnapshotExterior(["Entryway", "Porch"], M(43000), [new SnapshotItem("Entryway", "Wreath", "WR-1", 2, "Real greens")]),
            [new SnapshotAddOn("Extra wreath", 1, M(2500), M(2500))], M(114500), [], new SnapshotTax(M(9446), 8.25m, "TX"), M(123946))],
        M(114500), M(0), M(0), M(0), M(9446), M(123946), "ref");

    private PaymentSession Order(OrderSnapshot snapshot, Guid? account = null, bool confirm = true)
    {
        var s = PaymentSession.Create(Guid.NewGuid(), account ?? _account, Guid.NewGuid(), PayModes.Full, null, false, 1, 123946, 123946, "cs_" + Guid.NewGuid().ToString("N"),
            snapshot.ToJson(), Now.AddDays(-1), TimeSpan.FromMinutes(30));
        if (confirm) s.Confirm("evt_" + Guid.NewGuid().ToString("N"), null, Now.AddDays(-1));
        _repo.Sessions.Add(s);
        return s;
    }

    // ---- AC-077 ----
    [Fact]
    public async Task ListAsync_WhenOrdersExist_ShouldShowStatusAndBookingSummaryOfConfirmedOrdersOnly()
    {
        var confirmed = Order(Snapshot(new DateOnly(2026, 12, 14)));
        Order(Snapshot(new DateOnly(2026, 12, 20)), confirm: false);
        Order(Snapshot(new DateOnly(2026, 12, 20)), account: Guid.NewGuid());

        var result = await _sut.ListAsync(_account);

        var o = result.Should().ContainSingle().Subject;
        o.Id.Should().Be(confirmed.Id);
        o.OrderNumber.Should().Be(confirmed.OrderNumber);
        o.Status.Should().Be(OrderStatus.Confirmed);
        o.BookingSummary.Should().ContainSingle().Which.Should().Be("Fall Cozy Home (both parts) - Dec 14");
        o.TotalMinor.Should().Be(123946);
    }

    [Fact]
    public async Task ListAsync_WhenServiceDatePassed_ShouldBeCompleted()
    {
        Order(Snapshot(new DateOnly(2026, 11, 1)));

        (await _sut.ListAsync(_account)).Single().Status.Should().Be(OrderStatus.Completed);
    }

    [Fact]
    public async Task ListAsync_WhenNoOrders_ShouldBeEmpty()
    {
        (await _sut.ListAsync(_account)).Should().BeEmpty();
    }

    [Fact]
    public async Task ListAsync_WhenRequestOpen_ShouldShowChangeRequested()
    {
        var o = Order(Snapshot(new DateOnly(2026, 12, 14)));
        var r = await _sut.RequestChangeAsync(_account, o.Id, new CreateChangeRequestInput("CHANGE", "Move to Dec 16", null));

        var list = await _sut.ListAsync(_account);

        list.Single().Status.Should().Be(OrderStatus.ChangeRequested);
        list.Single().OpenRequestNumber.Should().Be(r.Value!.Number);
    }

    // ---- AC-078 ----
    [Fact]
    public async Task GetAsync_WhenOwnOrder_ShouldReturnSnapshotExactlyAsPurchased()
    {
        var o = Order(Snapshot(new DateOnly(2026, 12, 14)));

        var r = await _sut.GetAsync(_account, o.Id);

        r.Outcome.Should().Be(OrderOutcome.Ok);
        var line = r.Value!.Snapshot.Lines.Single();
        line.Tier.Should().Be("SIGNATURE");
        line.Parts.Should().Equal("Interior", "Exterior");
        line.Interior!.RoomTypes.Should().Equal("Living room", "Dining room", "Bedroom", "Kitchen");
        line.Interior.Rooms.Should().Be(4);
        line.Exterior!.Areas.Should().Equal("Entryway", "Porch");
        line.Interior.Items.Single().Qty.Should().Be(1);
        line.Exterior.Items.Single().Qty.Should().Be(2);
        line.AddOns.Single().Item.Should().Be("Extra wreath");
        r.Value.Snapshot.ToJson().Should().Be(OrderSnapshot.FromJson(o.SnapshotJson)!.ToJson());
    }

    [Fact]
    public async Task GetAsync_WhenAnotherCustomersOrUnconfirmedOrUnknown_ShouldBeNotFound()
    {
        var other = Order(Snapshot(null), account: Guid.NewGuid());
        var pending = Order(Snapshot(null), confirm: false);

        (await _sut.GetAsync(_account, other.Id)).Outcome.Should().Be(OrderOutcome.NotFound);
        (await _sut.GetAsync(_account, pending.Id)).Outcome.Should().Be(OrderOutcome.NotFound);
        (await _sut.GetAsync(_account, Guid.NewGuid())).Outcome.Should().Be(OrderOutcome.NotFound);
    }

    // ---- AC-079 ----
    [Fact]
    public async Task RequestChangeAsync_WhenValid_ShouldCreateOpenRequestAtOrderLocationAndLeaveOrderUnchanged()
    {
        var o = Order(Snapshot(new DateOnly(2026, 12, 14)));
        var before = o.SnapshotJson;

        var r = await _sut.RequestChangeAsync(_account, o.Id, new CreateChangeRequestInput("cancel", "  Moving away  ", "2026-12-16"));

        r.Outcome.Should().Be(OrderOutcome.Ok);
        r.Message.Should().Contain("staff review");
        r.Value!.Status.Should().Be(ChangeRequestStatus.Open);
        r.Value.Type.Should().Be(ChangeRequestTypes.Cancel);
        r.Value.Reason.Should().Be("Moving away");
        r.Value.RequestedDate.Should().Be(new DateOnly(2026, 12, 16));
        r.Value.LocationId.Should().Be(_locationId);
        r.Value.LocationName.Should().Be("Plano");
        o.Status.Should().Be(PaymentStatus.Confirmed);
        o.SnapshotJson.Should().Be(before);
        (await _sut.ListOpenForLocationsAsync([_locationId])).Should().ContainSingle().Which.Number.Should().Be(r.Value.Number);
        (await _sut.ListOpenForLocationsAsync([Guid.NewGuid()])).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "note", "type")]
    [InlineData("REFUND", "note", "type")]
    [InlineData("CHANGE", "", "reason")]
    [InlineData("CHANGE", "   ", "reason")]
    public async Task RequestChangeAsync_WhenInvalid_ShouldRejectWithoutCreating(string? type, string reason, string field)
    {
        var o = Order(Snapshot(null));

        var r = await _sut.RequestChangeAsync(_account, o.Id, new CreateChangeRequestInput(type, reason, null));

        r.Outcome.Should().Be(OrderOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
        _repo.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task RequestChangeAsync_WhenDateMalformedOrReasonTooLong_ShouldReject()
    {
        var o = Order(Snapshot(null));

        (await _sut.RequestChangeAsync(_account, o.Id, new CreateChangeRequestInput("CHANGE", "x", "12/16"))).Errors.Should().ContainKey("requestedDate");
        (await _sut.RequestChangeAsync(_account, o.Id, new CreateChangeRequestInput("CHANGE", new string('x', 1001), null))).Errors.Should().ContainKey("reason");
        (await _sut.RequestChangeAsync(_account, o.Id, null)).Outcome.Should().Be(OrderOutcome.Invalid);
    }

    [Fact]
    public async Task RequestChangeAsync_WhenOrderIsNotTheCustomers_ShouldBeNotFound()
    {
        var other = Order(Snapshot(null), account: Guid.NewGuid());

        var r = await _sut.RequestChangeAsync(_account, other.Id, new CreateChangeRequestInput("CHANGE", "x", null));

        r.Outcome.Should().Be(OrderOutcome.NotFound);
        _repo.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task RequestChangeAsync_WhenHomeLabelUnknown_ShouldFallBackToFirstHomeLocation()
    {
        var o = Order(Snapshot(null, homeLabel: "Old home"));

        (await _sut.RequestChangeAsync(_account, o.Id, new CreateChangeRequestInput("CHANGE", "x", null))).Value!.LocationId.Should().Be(_locationId);
    }

    [Fact]
    public void Constructor_WhenDependencyNull_ShouldThrow()
    {
        Action act = () => _ = new OrderService(null!, _profiles, _locations, _areas);

        act.Should().Throw<ArgumentNullException>();
    }
}
