using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminPricing;
using Spark.Application.Authorization;
using Spark.Application.Locations;
using Spark.Application.Loyalty;
using Spark.Application.Operations;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;
using Spark.Domain.Customers;
using Spark.Domain.Locations;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Domain.Plans;

namespace Spark.Application.Tests.Operations;

public class BookingServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 12, 14);

    private sealed class FakeRepo : IBookingRepository
    {
        public List<OrderSource> Orders { get; } = [];
        public List<OrderStatusUpdate> Statuses { get; } = [];
        public List<OrderRefund> Refunds { get; } = [];
        public List<Guid> SentGiftLines { get; } = [];
        public List<ServiceAreaCapacity> Areas { get; } = [];
        public List<SpecialtySource> Specialty { get; } = [];
        public List<SpecialtyQuote> Quotes { get; } = [];

        public Task<IReadOnlyList<OrderSource>> ListConfirmedOrdersAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<OrderSource>>(Orders.ToList());
        public Task<OrderSource?> FindOrderAsync(Guid orderId, CancellationToken ct = default) => Task.FromResult(Orders.FirstOrDefault(o => o.Session.Id == orderId));
        public Task<IReadOnlyList<OrderStatusUpdate>> ListLatestStatusesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrderStatusUpdate>>(Statuses.Where(s => orderIds.Contains(s.OrderId)).GroupBy(s => s.OrderId).Select(g => g.OrderByDescending(s => s.AtUtc).First()).ToList());
        public Task AddStatusAsync(OrderStatusUpdate update, CancellationToken ct = default) { Statuses.Add(update); return Task.CompletedTask; }
        public Task<IReadOnlyList<OrderRefund>> ListRefundsAsync(Guid orderId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<OrderRefund>>(Refunds.Where(r => r.OrderId == orderId).ToList());
        public Task AddRefundAsync(OrderRefund refund, CancellationToken ct = default) { Refunds.Add(refund); return Task.CompletedTask; }
        public Task<IReadOnlyList<Guid>> ListSentGiftLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(SentGiftLines.Where(lineIds.Contains).ToList());
        public Task<IReadOnlyList<string>> ListOpenRequestNumbersAsync(Guid orderId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<ServiceAreaCapacity>> ListAreaCapacityAsync(Guid locationId, DateOnly from, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ServiceAreaCapacity>>(Areas.Where(a => a.LocationId == locationId && a.Date >= from).ToList());
        public Task<ServiceAreaCapacity?> FindAreaCapacityAsync(Guid locationId, string postalCode, DateOnly date, CancellationToken ct = default) =>
            Task.FromResult(Areas.FirstOrDefault(a => a.LocationId == locationId && a.PostalCode == postalCode && a.Date == date));
        public Task AddAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default) { Areas.Add(capacity); return Task.CompletedTask; }
        public Task SaveAreaCapacityAsync(ServiceAreaCapacity capacity, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<SpecialtySource>> ListSpecialtyAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SpecialtySource>>(Specialty.Select(s => s with { Quote = Quotes.FirstOrDefault(q => q.SpecialtyRequestId == s.Request.Id) }).ToList());
        public Task<SpecialtySource?> FindSpecialtyAsync(Guid requestId, CancellationToken ct = default) =>
            Task.FromResult(Specialty.Where(s => s.Request.Id == requestId).Select(s => s with { Quote = Quotes.FirstOrDefault(q => q.SpecialtyRequestId == requestId) }).FirstOrDefault());
        public Task AddQuoteAsync(SpecialtyQuote quote, CancellationToken ct = default) { Quotes.Add(quote); return Task.CompletedTask; }
    }

    private readonly FakeRepo _repo = new();
    private readonly Location _plano = Location.Create("Plano", "America/Chicago", ["75074"], 2);
    private readonly Location _austin = Location.Create("Austin", "America/Chicago", ["78701"], 2);
    private readonly ILocationRepository _locations = Substitute.For<ILocationRepository>();
    private readonly IAvailabilityRepository _day = Substitute.For<IAvailabilityRepository>();
    private readonly IAuditLog _audit = Substitute.For<IAuditLog>();
    private readonly ILoyaltyLedgerService _loyalty = Substitute.For<ILoyaltyLedgerService>();
    private readonly Guid _account = Guid.NewGuid();
    private readonly BookingService _sut;

    public BookingServiceTests()
    {
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);
        _locations.ListAsync(Arg.Any<CancellationToken>()).Returns([_plano, _austin]);
        _locations.FindAsync(_plano.Id, Arg.Any<CancellationToken>()).Returns(_plano);
        _locations.FindAsync(_austin.Id, Arg.Any<CancellationToken>()).Returns(_austin);
        _day.ListFromAsync(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        _audit.RecordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        _loyalty.RefundAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new RefundResult(LoyaltyOutcome.Ok, 120, 0, 40));
        var staff = new StaffRoleService(Substitute.For<IStaffRepository>(), Substitute.For<Spark.Application.Identity.IPasswordHasher>(), clock);
        _sut = new BookingService(_repo, _locations, _day, staff, _audit, _loyalty, clock);
    }

    private StaffPrincipal Crew(Location? l = null) => new(Guid.NewGuid(), StaffRole.LocationCrewManager, [(l ?? _plano).Id]);
    private StaffPrincipal Admin(Location? l = null) => new(Guid.NewGuid(), StaffRole.LocationAdmin, [(l ?? _plano).Id]);
    private static StaffPrincipal Central() => new(Guid.NewGuid(), StaffRole.CentralAdmin, []);

    private static SnapshotMoney M(long minor) => new(minor);

    private static OrderSnapshot Snapshot(DateOnly date, Guid lineId, string home = "Maple Lane", string? recipient = null) => new(
        1, "pv_1", "USD",
        [new SnapshotLine(
            lineId, Guid.NewGuid(), "Fall Cozy Home", 7, "FALL", "Fall", 2026, "SIGNATURE", "BOTH", ["Interior"], "Fall Cozy Home (both parts)", date, home, recipient,
            new SnapshotInterior(3, 3, ["Living room"], M(56000), 0, M(13000), [new SnapshotItem("Living room", "Mantel garland", "MG-1", 1, null)]),
            new SnapshotExterior(["Porch"], M(43000), []), [new SnapshotAddOn("Extra wreath", 1, M(2500), M(2500))], M(100000), [], new SnapshotTax(M(8250), 8.25m, "TX"), M(108250))],
        M(100000), M(0), M(0), M(0), M(8250), M(108250), "ref");

    private OrderSource Order(DateOnly? date = null, string zip = "75074", Guid? lineId = null, string? recipient = null, Guid? account = null)
    {
        var acct = account ?? _account;
        var s = PaymentSession.Create(Guid.NewGuid(), acct, Guid.NewGuid(), PayModes.Full, null, false, 1, 108250, 108250, "cs_" + Guid.NewGuid().ToString("N"),
            Snapshot(date ?? Day, lineId ?? Guid.NewGuid(), recipient: recipient).ToJson(), Now.AddDays(-1), TimeSpan.FromMinutes(30));
        s.Confirm("evt_" + Guid.NewGuid().ToString("N"), null, Now.AddDays(-1));
        var home = CustomerHome.Create(acct, "Maple Lane", "412 Maple St", "Plano", "TX", zip, HomeType.SingleFamily, 2400, null, Now);
        var o = new OrderSource(s, "Jordan Rivera", "jordan@example.com", "555-0100", [home]);
        _repo.Orders.Add(o);
        return o;
    }

    // ---- AC-090 ----
    [Fact]
    public async Task CheckCapacityAsync_WhenAreaIsFull_ShouldBlockAndOfferOtherDatesOfTheLocation()
    {
        Order(Day);
        Order(Day);

        var check = await _sut.CheckCapacityAsync("75074", Day);

        check!.Allowed.Should().BeFalse();
        check.LocationId.Should().Be(_plano.Id);
        check.AlternateDates.Should().Equal(Day.AddDays(1), Day.AddDays(2), Day.AddDays(3));
    }

    [Fact]
    public async Task CheckCapacityAsync_WhenDateAlsoFullElsewhere_ShouldSkipFullAlternates()
    {
        Order(Day);
        Order(Day);
        Order(Day.AddDays(1));
        Order(Day.AddDays(1));

        var check = await _sut.CheckCapacityAsync("75074", Day);

        check!.AlternateDates.Should().NotContain(Day.AddDays(1)).And.HaveCount(3);
    }

    [Fact]
    public async Task CheckCapacityAsync_WhenRoomLeft_ShouldAllow()
    {
        Order(Day);

        var check = await _sut.CheckCapacityAsync("75074", Day);

        check!.Allowed.Should().BeTrue();
        check.Booked.Should().Be(1);
        check.Capacity.Should().Be(2);
    }

    [Fact]
    public async Task CheckCapacityAsync_WhenZipNotServed_ShouldReturnNull()
    {
        (await _sut.CheckCapacityAsync("99999", Day)).Should().BeNull();
    }

    [Fact]
    public async Task SetCapacityAsync_WhenValid_ShouldSaveAreaCapacityThatBlocksBooking()
    {
        var staff = Admin();

        var r = await _sut.SetCapacityAsync(staff, new CapacityInput(_plano.Id, "75074", Day, 1));
        Order(Day);

        r.Outcome.Should().Be(OpsOutcome.Ok);
        _repo.Areas.Should().ContainSingle(a => a.Capacity == 1 && a.UpdatedByStaffId == staff.StaffId);
        (await _sut.CheckCapacityAsync("75074", Day))!.Allowed.Should().BeFalse();
    }

    [Fact]
    public async Task SetCapacityAsync_WhenSavedTwice_ShouldUpdateTheSameRow()
    {
        await _sut.SetCapacityAsync(Admin(), new CapacityInput(_plano.Id, "75074", Day, 1));
        await _sut.SetCapacityAsync(Crew(), new CapacityInput(_plano.Id, "75074", Day, 5));

        _repo.Areas.Should().ContainSingle().Which.Capacity.Should().Be(5);
    }

    [Fact]
    public async Task SetCapacityAsync_WhenBelowExistingBookings_ShouldBeBlocked()
    {
        Order(Day);
        Order(Day);

        var r = await _sut.SetCapacityAsync(Admin(), new CapacityInput(_plano.Id, "75074", Day, 1));

        r.Outcome.Should().Be(OpsOutcome.CapacityConflict);
        _repo.Areas.Should().BeEmpty();
    }

    [Fact]
    public async Task SetCapacityAsync_WhenOtherLocation_ShouldBeForbidden()
    {
        var r = await _sut.SetCapacityAsync(Admin(_austin), new CapacityInput(_plano.Id, "75074", Day, 3));

        r.Outcome.Should().Be(OpsOutcome.Forbidden);
        _repo.Areas.Should().BeEmpty();
    }

    [Fact]
    public async Task SetCapacityAsync_WhenInvalid_ShouldReturnFieldErrors()
    {
        var r = await _sut.SetCapacityAsync(Admin(), new CapacityInput(_plano.Id, "78701", new DateOnly(2020, 1, 1), -1));

        r.Outcome.Should().Be(OpsOutcome.Invalid);
        r.Errors!.Keys.Should().BeEquivalentTo("postalCode", "date", "capacity");
    }

    [Fact]
    public async Task GetCapacityAsync_ShouldShowBookedAndFullPerAreaAndDate()
    {
        Order(Day);
        Order(Day);

        var r = await _sut.GetCapacityAsync(Admin(), _plano.Id, Day, 2);

        var row = r.Value!.Rows.Should().ContainSingle().Subject;
        row.PostalCode.Should().Be("75074");
        row.Cells[0].Should().Be(new CapacityCell(Day, 2, 2, true));
        row.Cells[1].Should().Be(new CapacityCell(Day.AddDays(1), 0, 2, false));
    }

    // ---- AC-091 ----
    [Fact]
    public async Task UpdateStatusAsync_WhenStaffOfLocationSaves_ShouldShowInCustomerTracking()
    {
        var order = Order();

        var r = await _sut.UpdateStatusAsync(Crew(), order.Session.Id, new StatusInput("in_progress", "Crew on site"));
        var tracking = await _sut.GetTrackingAsync(_account, order.Session.Id);

        r.Outcome.Should().Be(OpsOutcome.Ok);
        tracking!.Status.Should().Be(BookingStatus.InProgress);
        tracking.Label.Should().Be("In progress");
        tracking.Note.Should().Be("Crew on site");
    }

    [Fact]
    public async Task GetTrackingAsync_WhenNoStaffUpdateOrOtherCustomer_ShouldDefaultOrHide()
    {
        var order = Order();

        (await _sut.GetTrackingAsync(_account, order.Session.Id))!.Status.Should().Be(BookingStatus.Confirmed);
        (await _sut.GetTrackingAsync(Guid.NewGuid(), order.Session.Id)).Should().BeNull();
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenOtherLocationOrInvalid_ShouldRefuse()
    {
        var order = Order();

        (await _sut.UpdateStatusAsync(Admin(_austin), order.Session.Id, new StatusInput("COMPLETED", null))).Outcome.Should().Be(OpsOutcome.Forbidden);
        (await _sut.UpdateStatusAsync(Admin(), order.Session.Id, new StatusInput("NOPE", null))).Outcome.Should().Be(OpsOutcome.Invalid);
        (await _sut.UpdateStatusAsync(Admin(), Guid.NewGuid(), new StatusInput("COMPLETED", null))).Outcome.Should().Be(OpsOutcome.NotFound);
        _repo.Statuses.Should().BeEmpty();
    }

    [Fact]
    public async Task ListSpecialtyAsync_ThenQuote_ShouldBeScopedAndSavedOnce()
    {
        var home = CustomerHome.Create(_account, "Maple Lane", "412 Maple St", "Plano", "TX", "75074", HomeType.SingleFamily, 2400, null, Now);
        var request = SpecialtyRequest.Create(_account, Guid.NewGuid(), Guid.NewGuid(), "Other", "12-ft entry tree and stair ribbon", true, Now);
        _repo.Specialty.Add(new SpecialtySource(request, "Jordan Rivera", home, null));

        (await _sut.ListSpecialtyAsync(Admin(_austin), null)).Value.Should().BeEmpty();
        (await _sut.ListSpecialtyAsync(Admin(), null)).Value!.Single().Status.Should().Be("NEEDS_QUOTE");

        var quoted = await _sut.QuoteSpecialtyAsync(Admin(), request.Id, 34000);
        var again = await _sut.QuoteSpecialtyAsync(Admin(), request.Id, 35000);

        quoted.Value!.Status.Should().Be("QUOTED");
        quoted.Value.QuoteMinor.Should().Be(34000);
        again.Outcome.Should().Be(OpsOutcome.Invalid);
        (await _sut.QuoteSpecialtyAsync(Admin(_austin), request.Id, 100)).Outcome.Should().Be(OpsOutcome.Forbidden);
    }

    // ---- AC-092 ----
    [Fact]
    public async Task RefundAsync_WhenAdminOfLocation_ShouldRecordAuditAndAdjustLoyalty()
    {
        var order = Order();
        var admin = Admin();

        var r = await _sut.RefundAsync(admin, order.Session.Id, new RefundInput(43000, "Customer unhappy"));

        r.Outcome.Should().Be(OpsOutcome.Ok);
        r.Value!.RefundedMinor.Should().Be(43000);
        r.Value.RefundableMinor.Should().Be(108250 - 43000);
        r.Value.LoyaltyReversedPoints.Should().Be(120);
        _repo.Refunds.Should().ContainSingle(x => x.AmountMinor == 43000 && x.StaffId == admin.StaffId);
        await _audit.Received(1).RecordAsync(admin.StaffId, AuditEntry.AreaRefund, $"Refund {order.Session.OrderNumber}", "", "$430.00: Customer unhappy", Arg.Any<CancellationToken>());
        await _loyalty.Received(1).RefundAsync(_account, order.Session.OrderNumber, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RefundAsync_WhenCentralAdmin_ShouldRefundAnyLocation()
    {
        var order = Order();

        (await _sut.RefundAsync(Central(), order.Session.Id, new RefundInput(1000, "Goodwill"))).Outcome.Should().Be(OpsOutcome.Ok);
    }

    [Fact]
    public async Task RefundAsync_WhenCrewManagerOrOtherLocationAdmin_ShouldBeForbiddenAndMoveNothing()
    {
        var order = Order();

        (await _sut.RefundAsync(Crew(), order.Session.Id, new RefundInput(1000, "x"))).Outcome.Should().Be(OpsOutcome.Forbidden);
        (await _sut.RefundAsync(Admin(_austin), order.Session.Id, new RefundInput(1000, "x"))).Outcome.Should().Be(OpsOutcome.Forbidden);

        _repo.Refunds.Should().BeEmpty();
        await _audit.DidNotReceiveWithAnyArgs().RecordAsync(default, default!, default!, default, default, default);
    }

    [Fact]
    public async Task RefundAsync_WhenAmountExceedsWhatIsLeftOrReasonMissing_ShouldBeInvalid()
    {
        var order = Order();
        await _sut.RefundAsync(Admin(), order.Session.Id, new RefundInput(100000, "First"));

        var r = await _sut.RefundAsync(Admin(), order.Session.Id, new RefundInput(20000, " "));

        r.Outcome.Should().Be(OpsOutcome.Invalid);
        r.Errors!.Keys.Should().BeEquivalentTo("amount", "reason");
        _repo.Refunds.Should().HaveCount(1);
    }

    // ---- AC-093 ----
    [Fact]
    public async Task RefundAsync_WhenGiftWasSent_ShouldBeRefusedWithNoMoneyMoved()
    {
        var line = Guid.NewGuid();
        var order = Order(lineId: line, recipient: "Sam");
        _repo.SentGiftLines.Add(line);

        var r = await _sut.RefundAsync(Central(), order.Session.Id, new RefundInput(1000, "Please"));

        r.Outcome.Should().Be(OpsOutcome.GiftNonRefundable);
        r.Message.Should().Be(BookingService.GiftNonRefundableMessage);
        _repo.Refunds.Should().BeEmpty();
        await _audit.DidNotReceiveWithAnyArgs().RecordAsync(default, default!, default!, default, default, default);
        await _loyalty.DidNotReceiveWithAnyArgs().RefundAsync(default, default, default);
    }

    [Fact]
    public async Task RefundAsync_WhenGiftNotYetSent_ShouldBeAllowed()
    {
        var order = Order(recipient: "Sam");

        (await _sut.RefundAsync(Central(), order.Session.Id, new RefundInput(1000, "Changed mind"))).Outcome.Should().Be(OpsOutcome.Ok);
    }

    // ---- AC-094 ----
    [Fact]
    public async Task ListBookingsAsync_WhenCrewManager_ShouldMaskContactAndHideMoneyButKeepVisitData()
    {
        Order();

        var crew = (await _sut.ListBookingsAsync(Crew(), null)).Value!.Single();
        var admin = (await _sut.ListBookingsAsync(Admin(), null)).Value!.Single();

        crew.ContactMasked.Should().BeTrue();
        crew.Email.Should().Be("j***@example.com");
        crew.TotalMinor.Should().BeNull();
        crew.CustomerName.Should().Be("Jordan Rivera");
        crew.Phone.Should().Be("555-0100");
        crew.Address.Should().Be("412 Maple St, Plano TX 75074");
        crew.Items.Should().Contain("Mantel garland x1 (Living room)");
        admin.Email.Should().Be("jordan@example.com");
        admin.TotalMinor.Should().Be(108250);
    }

    [Fact]
    public async Task GetOrderAsync_WhenCrewManager_ShouldHidePricesAndRefunds()
    {
        var order = Order();
        await _sut.RefundAsync(Admin(), order.Session.Id, new RefundInput(500, "x"));

        var crew = (await _sut.GetOrderAsync(Crew(), order.Session.Id)).Value!;
        var admin = (await _sut.GetOrderAsync(Admin(), order.Session.Id)).Value!;

        crew.Lines.Single().PriceMinor.Should().BeNull();
        crew.RefundableMinor.Should().BeNull();
        crew.Refunds.Should().BeEmpty();
        admin.Lines.Single().TotalMinor.Should().Be(108250);
        admin.Refunds.Should().ContainSingle();
    }

    [Fact]
    public async Task ListBookingsAsync_ShouldBeScopedToTheStaffLocations()
    {
        Order();
        Order(zip: "78701");

        (await _sut.ListBookingsAsync(Admin(), null)).Value.Should().ContainSingle();
        (await _sut.ListBookingsAsync(Central(), null)).Value.Should().HaveCount(2);
        (await _sut.ListBookingsAsync(Admin(), _austin.Id)).Outcome.Should().Be(OpsOutcome.Forbidden);
    }
}
