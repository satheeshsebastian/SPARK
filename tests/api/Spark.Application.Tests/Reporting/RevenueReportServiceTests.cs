using FluentAssertions;
using NSubstitute;
using Spark.Application.Authorization;
using Spark.Application.Locations;
using Spark.Application.Operations;
using Spark.Application.Reporting;
using Spark.Domain.Authorization;
using Spark.Domain.Customers;
using Spark.Domain.Gifts;
using Spark.Domain.Locations;
using Spark.Domain.Loyalty;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Domain.Reporting;

namespace Spark.Application.Tests.Reporting;

public class RevenueReportServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeOrders : IBookingRepository
    {
        public List<OrderSource> Orders { get; } = [];
        public Task<IReadOnlyList<OrderSource>> ListConfirmedOrdersAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<OrderSource>>(Orders.ToList());
        public Task<OrderSource?> FindOrderAsync(Guid orderId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<OrderStatusUpdate>> ListLatestStatusesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct = default) => throw new NotSupportedException();
        public Task AddStatusAsync(OrderStatusUpdate update, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<OrderRefund>> ListRefundsAsync(Guid orderId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task AddRefundAsync(OrderRefund refund, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListSentGiftLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> ListOpenRequestNumbersAsync(Guid orderId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ServiceAreaCapacity>> ListAreaCapacityAsync(Guid locationId, DateOnly from, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ServiceAreaCapacity?> FindAreaCapacityAsync(Guid locationId, string postalCode, DateOnly date, CancellationToken ct = default) => throw new NotSupportedException();
        public Task AddAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default) => throw new NotSupportedException();
        public Task SaveAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<SpecialtySource>> ListSpecialtyAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<SpecialtySource?> FindSpecialtyAsync(Guid requestId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task AddQuoteAsync(SpecialtyQuote quote, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class FakeReport : IRevenueReportRepository
    {
        public List<OrderRefund> Refunds { get; } = [];
        public List<LoyaltyEntry> Loyalty { get; } = [];
        public List<GiftRedemption> Gifts { get; } = [];
        public Task<IReadOnlyList<OrderRefund>> ListRefundsAsync(DateTimeOffset f, DateTimeOffset t, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrderRefund>>(Refunds.Where(r => r.AtUtc >= f && r.AtUtc < t).ToList());
        public Task<IReadOnlyList<LoyaltyEntry>> ListLoyaltyAsync(DateTimeOffset f, DateTimeOffset t, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LoyaltyEntry>>(Loyalty.Where(e => e.At >= f && e.At < t).ToList());
        public Task<IReadOnlyList<GiftRedemption>> ListGiftRedemptionsAsync(DateTimeOffset f, DateTimeOffset t, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<GiftRedemption>>(Gifts.Where(g => g.CreatedUtc >= f && g.CreatedUtc < t).ToList());
    }

    private readonly FakeOrders _orders = new();
    private readonly FakeReport _repo = new();
    private readonly Location _plano = Location.Create("Plano", "America/Chicago", ["75074"], 2);
    private readonly Location _austin = Location.Create("Austin", "America/Chicago", ["78701"], 2);
    private readonly Guid _account = Guid.NewGuid();
    private readonly RevenueReportService _sut;

    public RevenueReportServiceTests()
    {
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);
        var locations = Substitute.For<ILocationRepository>();
        locations.ListAsync(Arg.Any<CancellationToken>()).Returns([_plano, _austin]);
        var staff = new StaffRoleService(Substitute.For<IStaffRepository>(), Substitute.For<Spark.Application.Identity.IPasswordHasher>(), clock);
        _sut = new RevenueReportService(_orders, _repo, locations, staff, clock);
    }

    private StaffPrincipal Crew() => new(Guid.NewGuid(), StaffRole.LocationCrewManager, [_plano.Id]);
    private StaffPrincipal Admin(Location l) => new(Guid.NewGuid(), StaffRole.LocationAdmin, [l.Id]);
    private static StaffPrincipal Central() => new(Guid.NewGuid(), StaffRole.CentralAdmin, []);

    private static SnapshotMoney M(long minor) => new(minor);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Guid> PackageIds = new();

    private static SnapshotLine Line(string package, string tier, string scope, string home, long total, int extraRooms = 0) => new(
        Guid.NewGuid(), PackageIds.GetOrAdd(package, _ => Guid.NewGuid()), package, 1, "FALL", "Fall", 2026, tier, scope, [], package, null, home, null,
        new SnapshotInterior(3, 3 + extraRooms, [], M(0), extraRooms, M(1000), []), null, [], M(total), [], new SnapshotTax(M(0), null, null), M(total));

    /// <summary>A confirmed order of the given lines whose total is the sum of the lines plus an order-level fee.</summary>
    private OrderSource Order(DateTimeOffset completed, string zip, long fee, params SnapshotLine[] lines)
    {
        var total = lines.Sum(l => l.Total.Minor) + fee;
        var snapshot = new OrderSnapshot(1, "pv", "USD", lines, M(total), M(0), M(0), M(fee), M(0), M(total), null);
        var s = PaymentSession.Create(Guid.NewGuid(), _account, Guid.NewGuid(), PayModes.Full, null, false, 1, total, total, "cs_" + Guid.NewGuid().ToString("N"),
            snapshot.ToJson(), completed.AddMinutes(-5), TimeSpan.FromMinutes(30));
        s.Confirm("evt_" + Guid.NewGuid().ToString("N"), null, completed);
        var home = CustomerHome.Create(_account, "Home " + zip, "1 Main St", "City", "TX", zip, HomeType.SingleFamily, 2000, null, completed);
        var o = new OrderSource(s, "Jordan", null, null, [home]);
        _orders.Orders.Add(o);
        return o;
    }

    private static RevenueReportRequest Dec(Guid? location = null, string? season = null) => new(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), location, season);

    [Fact]
    public void Allocate_ShouldSplitInProportionAndAlwaysAddUp()
    {
        RevenueReport.Allocate(100, [1, 1, 1]).Sum().Should().Be(100);
        RevenueReport.Allocate(100, [1, 1, 1]).Should().Equal(34, 33, 33);
        RevenueReport.Allocate(500, [0, 0]).Should().Equal(500, 0);
        RevenueReport.Allocate(0, [5, 5]).Should().Equal(0, 0);
    }

    // ---- AC-095 / AC-096 ----
    [Fact]
    public async Task GetRevenueAsync_ShouldReconcileToOrdersAndRefundsByLocationAndSeason()
    {
        var a = Order(Now.AddDays(-3), "75074", 333, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 60000), Line("Fall Cozy", "SIGNATURE", "EXTERIOR", "Home 75074", 40001));
        Order(Now.AddDays(-2), "78701", 0, Line("Winter Glow", "ESSENTIAL", "INTERIOR", "Home 78701", 25000));
        _repo.Refunds.Add(OrderRefund.Create(a.Session.Id, a.Session.OrderNumber!, 10001, "Damaged", Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(-1)));

        var r = (await _sut.GetRevenueAsync(Central(), Dec())).Value!;

        r.GrossMinor.Should().Be(100334 + 25000);
        r.RefundsMinor.Should().Be(10001);
        r.RevenueMinor.Should().Be(r.GrossMinor - r.RefundsMinor);
        r.Bookings.Should().Be(3);
        r.Orders.Should().Be(2);
        r.ByLocation.Sum(x => x.RevenueMinor).Should().Be(r.RevenueMinor);
        r.BySeason.Sum(x => x.RevenueMinor).Should().Be(r.RevenueMinor);
        r.ByLocation.Single(x => x.Label == "Austin").RevenueMinor.Should().Be(25000);
        r.ByLocation.Single(x => x.Label == "Plano").Bookings.Should().Be(2);
        r.AverageOrderMinor.Should().Be((long)Math.Round(r.RevenueMinor / 2m, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public async Task GetRevenueAsync_ShouldCountOrdersOnlyInTheRangeAndRefundsOnlyWhenIssuedInIt()
    {
        var old = Order(Now.AddDays(-60), "75074", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 50000));
        Order(Now.AddDays(-1), "75074", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 20000));
        _repo.Refunds.Add(OrderRefund.Create(old.Session.Id, old.Session.OrderNumber!, 5000, "Late refund", Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(-1)));

        var r = (await _sut.GetRevenueAsync(Central(), Dec())).Value!;

        r.GrossMinor.Should().Be(20000);
        r.RefundsMinor.Should().Be(5000);
        r.Bookings.Should().Be(1);
        r.Empty.Should().BeFalse();
    }

    [Fact]
    public async Task GetRevenueAsync_WithoutRange_ShouldDefaultToTheLastThirtyDaysOfTheInjectedClock()
    {
        Order(Now.AddDays(-29), "75074", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 10000));
        Order(Now.AddDays(-31), "75074", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 99999));

        var r = (await _sut.GetRevenueAsync(Central(), null)).Value!;

        r.To.Should().Be(new DateOnly(2026, 12, 9));
        r.From.Should().Be(new DateOnly(2026, 11, 10));
        r.RevenueMinor.Should().Be(10000);
    }

    [Fact]
    public async Task GetRevenueAsync_ShouldShowDiscountGiftAndLoyaltySupportingTables()
    {
        var discounted = Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 50000) with { Discounts = [new SnapshotDiscount("Early bird", M(2000))] };
        var o = Order(Now.AddDays(-2), "75074", 0, discounted);
        _repo.Gifts.Add(GiftRedemption.Create(Guid.NewGuid(), _plano.Id, "Plano", "1 Main St", "Plano", "75074", [], new DateOnly(2026, 12, 20), Now.AddDays(-1)));
        _repo.Loyalty.Add(LoyaltyEntry.Earn(_account, o.Session.OrderNumber!, "L", "SIGNATURE", 50000, 1.5m, 750, "Earned", Now.AddDays(-1)));
        _repo.Loyalty.Add(LoyaltyEntry.Reversal(_account, o.Session.OrderNumber!, 100, Now.AddDays(-1)));
        _repo.Loyalty.Add(LoyaltyEntry.Earn(_account, "SP-OTHER", "L", "SIGNATURE", 1, 1m, 5, "Other order", Now.AddDays(-1)));

        var location = (await _sut.GetRevenueAsync(Admin(_plano), Dec())).Value!;
        var central = (await _sut.GetRevenueAsync(Central(), Dec())).Value!;

        location.Discounts.Should().ContainSingle().Which.Should().Be(new DiscountUsage("Early bird", 1, 2000));
        location.GiftRedemptions.Should().ContainSingle().Which.Redemptions.Should().Be(1);
        location.Loyalty.Should().Be(new LoyaltyActivity(750, 0, 100, 0, 2));
        central.Loyalty.EarnedPoints.Should().Be(755);
    }

    [Fact]
    public async Task GetRevenueAsync_WhenLocationRole_ShouldSeeOnlyItsLocation()
    {
        Order(Now.AddDays(-2), "75074", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 50000));
        Order(Now.AddDays(-2), "78701", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 78701", 70000));

        var own = (await _sut.GetRevenueAsync(Admin(_plano), Dec())).Value!;
        var other = await _sut.GetRevenueAsync(Admin(_plano), Dec(_austin.Id));

        own.RevenueMinor.Should().Be(50000);
        own.Scope.Should().Be("Plano");
        own.ByLocation.Should().ContainSingle();
        other.Outcome.Should().Be(OpsOutcome.Forbidden);
    }

    [Fact]
    public async Task GetRevenueAsync_WhenCrewManager_ShouldBeForbidden()
    {
        (await _sut.GetRevenueAsync(Crew(), Dec())).Outcome.Should().Be(OpsOutcome.Forbidden);
        (await _sut.GetPackagesAsync(Crew(), null, Dec())).Outcome.Should().Be(OpsOutcome.Forbidden);
    }

    [Fact]
    public async Task GetRevenueAsync_WhenRangeIsReversed_ShouldBeInvalid()
    {
        var r = await _sut.GetRevenueAsync(Central(), new RevenueReportRequest(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 1), null, null));

        r.Outcome.Should().Be(OpsOutcome.Invalid);
        r.Errors.Should().ContainKey("to");
    }

    [Fact]
    public async Task GetRevenueAsync_WithNothingInRange_ShouldBeEmpty()
    {
        var r = (await _sut.GetRevenueAsync(Central(), Dec())).Value!;

        r.Empty.Should().BeTrue();
        r.RevenueMinor.Should().Be(0);
        r.AverageOrderMinor.Should().Be(0);
    }

    [Fact]
    public async Task GetRevenueAsync_ShouldFilterBySeason()
    {
        Order(Now.AddDays(-2), "75074", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 50000));
        Order(Now.AddDays(-2), "75074", 0, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 70000) with { Season = "Winter", Collection = "WINTER" });

        (await _sut.GetRevenueAsync(Central(), Dec(season: "winter"))).Value!.RevenueMinor.Should().Be(70000);
        (await _sut.GetRevenueAsync(Central(), Dec(season: "Fall 2026"))).Value!.RevenueMinor.Should().Be(50000);
    }

    // ---- AC-097 ----
    [Fact]
    public async Task GetPackagesAsync_ShouldGroupByPackagePartAndTierAndReconcileToTheHeadline()
    {
        var a = Order(Now.AddDays(-3), "75074", 500, Line("Fall Cozy", "SIGNATURE", "BOTH", "Home 75074", 60000, extraRooms: 2), Line("Retired Glow", "ESSENTIAL", "INTERIOR", "Home 75074", 30000));
        Order(Now.AddDays(-2), "78701", 0, Line("Fall Cozy", "PREMIUM", "EXTERIOR", "Home 78701", 25000));
        _repo.Refunds.Add(OrderRefund.Create(a.Session.Id, a.Session.OrderNumber!, 1001, "Partial", Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(-1)));
        var headline = (await _sut.GetRevenueAsync(Central(), Dec())).Value!;

        var byPackage = (await _sut.GetPackagesAsync(Central(), null, Dec())).Value!;
        var byPart = (await _sut.GetPackagesAsync(Central(), "part", Dec())).Value!;
        var byTier = (await _sut.GetPackagesAsync(Central(), "TIER", Dec())).Value!;

        byPackage.Report.Rows.Select(x => x.Label).Should().BeEquivalentTo("Fall Cozy", "Retired Glow");
        byPackage.Report.Rows.Single(x => x.Label == "Fall Cozy").Should().Match<PackageRow>(x => x.Bookings == 2 && x.BothBookings == 1 && x.ExteriorBookings == 1 && x.ExtraRoomRevenueMinor == 2000);
        byPart.Report.Rows.Select(x => x.Label).Should().BeEquivalentTo("Both", "Interior", "Exterior");
        byTier.Report.Rows.Select(x => x.Label).Should().BeEquivalentTo("Signature", "Essential", "Premium");
        foreach (var v in new[] { byPackage, byPart, byTier })
        {
            v.Report.Totals.RevenueMinor.Should().Be(headline.RevenueMinor);
            v.Report.Totals.Bookings.Should().Be(headline.Bookings);
            v.Report.Rows.Sum(x => x.RevenueMinor).Should().Be(headline.RevenueMinor);
            v.Reconciles.Should().BeTrue();
        }
    }

    [Fact]
    public async Task GetPackagesAsync_WhenGroupByUnknown_ShouldBeInvalid()
    {
        var r = await _sut.GetPackagesAsync(Central(), "colour", Dec());

        r.Outcome.Should().Be(OpsOutcome.Invalid);
        r.Errors.Should().ContainKey("groupBy");
    }

    [Fact]
    public async Task GetPackagesAsync_WithNoOrders_ShouldBeEmpty()
    {
        var r = (await _sut.GetPackagesAsync(Admin(_plano), null, Dec())).Value!;

        r.Empty.Should().BeTrue();
        r.Report.Rows.Should().BeEmpty();
    }
}
