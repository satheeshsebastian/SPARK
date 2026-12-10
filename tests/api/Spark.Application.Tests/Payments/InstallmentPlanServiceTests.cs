using FluentAssertions;
using NSubstitute;
using Spark.Application.Authorization;
using Spark.Application.Checkout;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Application.Operations;
using Spark.Application.Payments;
using Spark.Domain.Authorization;
using Spark.Domain.Checkout;
using Spark.Domain.Customers;
using Spark.Domain.Locations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using System.Text.Json;

namespace Spark.Application.Tests.Payments;

public class InstallmentPlanServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = Start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeRepo : IInstallmentPlanRepository
    {
        public List<PaymentSession> Sessions { get; } = [];
        public List<InstallmentPlan> Plans { get; } = [];
        public List<PastDueItem> Queue { get; } = [];
        public int Saves { get; private set; }

        public Task<IReadOnlyList<PaymentSession>> ListUnplannedOrdersAsync(Guid? accountId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PaymentSession>>(Sessions.Where(s => s.Status == PaymentStatus.Confirmed && s.PayMode == PayModes.Installments
                && (accountId is null || s.AccountId == accountId) && Plans.All(p => p.OrderId != s.Id)).ToList());
        public Task<IReadOnlyList<InstallmentPlan>> ListByAccountAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<InstallmentPlan>>(Plans.Where(p => p.AccountId == accountId).ToList());
        public Task<InstallmentPlan?> FindAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
            Task.FromResult(Plans.FirstOrDefault(p => p.Id == planId && p.AccountId == accountId));
        public Task<IReadOnlyList<InstallmentPlan>> ListDueAsync(DateOnly today, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<InstallmentPlan>>(Plans.Where(p => p.Installments.Any(i => i.Status == InstallmentStatus.Scheduled && i.DueDate <= today)).ToList());
        public Task AddAsync(InstallmentPlan plan, CancellationToken ct = default) { Plans.Add(plan); return Task.CompletedTask; }
        public Task SaveAsync(CancellationToken ct = default) { Saves++; return Task.CompletedTask; }
        public Task AddPastDueAsync(PastDueItem item, CancellationToken ct = default) { Queue.Add(item); return Task.CompletedTask; }
        public Task<IReadOnlyList<PastDueItem>> ListPastDueAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PastDueItem>>(Queue.Where(i => locationIds is null || (i.LocationId is { } l && locationIds.Contains(l))).ToList());
    }

    private sealed class FakeValidations : ICheckoutValidationRepository
    {
        public List<CheckoutValidation> Items { get; } = [];
        public Task<CheckoutValidation?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(v => v.Id == id && v.AccountId == accountId));
        public Task AddAsync(CheckoutValidation validation, CancellationToken ct = default) { Items.Add(validation); return Task.CompletedTask; }
    }

    private readonly Clock _clock = new();
    private readonly FakeRepo _repo = new();
    private readonly FakeValidations _validations = new();
    private readonly ICustomerProfileService _profiles = Substitute.For<ICustomerProfileService>();
    private readonly IBookingRepository _orders = Substitute.For<IBookingRepository>();
    private readonly ILocationRepository _locations = Substitute.For<ILocationRepository>();
    private readonly IInstallmentCharger _charger = Substitute.For<IInstallmentCharger>();
    private readonly IInstallmentNotifier _notifier = Substitute.For<IInstallmentNotifier>();
    private readonly Location _plano = Location.Create("Dallas-Fort Worth", "America/Chicago", ["75074"], 4);
    private readonly Location _austin = Location.Create("Austin", "America/Chicago", ["78701"], 4);
    private readonly Guid _account = Guid.NewGuid();
    private readonly InstallmentPlanService _sut;

    public InstallmentPlanServiceTests()
    {
        _profiles.GetProfileAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new ProfileDto("Jordan Rivera", "jordan@example.com", null));
        _locations.ListAsync(Arg.Any<CancellationToken>()).Returns([_plano, _austin]);
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(true));
        _notifier.SendPastDueAsync(Arg.Any<PastDueNotice>(), Arg.Any<CancellationToken>()).Returns(true);
        var staff = new StaffRoleService(Substitute.For<IStaffRepository>(), Substitute.For<Spark.Application.Identity.IPasswordHasher>(), _clock);
        _sut = new InstallmentPlanService(_repo, _validations, _profiles, _orders, _locations, staff, _charger, _notifier, _clock);
    }

    private static SnapshotMoney M(long minor) => new(minor);

    private static SnapshotLine Line(string season, int year, long price) => new(
        Guid.NewGuid(), Guid.NewGuid(), $"{season} Home", 1, "Cozy", season, year, "SIGNATURE", "BOTH", [], $"{season} {year} package", null, "Maple Lane", null,
        null, null, [], M(price), [], new SnapshotTax(M(0), null, null), M(price));

    private static OrderSnapshot Snapshot(long total, params (string Season, int Year, long Price)[] lines) => new(
        1, "pv_1", "USD", lines.Select(l => Line(l.Season, l.Year, l.Price)).ToList(), M(total), M(0), M(0), M(0), M(0), M(total), "ref");

    private static readonly (string, int, long)[] ThreeSeasons = [("Christmas", 2026, 50000), ("Spring", 2027, 30000), ("Fall", 2027, 20000)];

    /// <summary>A confirmed INSTALLMENTS order with the saved token, placed at <paramref name="confirmed"/>, and its order source for the location lookup.</summary>
    private PaymentSession Confirmed(Guid? account = null, bool autoRenew = false, long total = 100000, string token = "pm_sim_abc12345", string zip = "75074",
        (string Season, int Year, long Price)[]? lines = null, DateTimeOffset? confirmed = null)
    {
        var acct = account ?? _account;
        var at = confirmed ?? Start;
        var s = PaymentSession.Create(Guid.NewGuid(), acct, Guid.NewGuid(), PayModes.Installments, null, autoRenew, 3, 50000, total, "cs_" + Guid.NewGuid().ToString("N"),
            Snapshot(total, lines ?? ThreeSeasons).ToJson(), at, TimeSpan.FromMinutes(30));
        s.Confirm("evt_" + Guid.NewGuid().ToString("N"), token, at);
        _repo.Sessions.Add(s);
        var home = CustomerHome.Create(acct, "Maple Lane", "412 Maple St", "Plano", "TX", zip, HomeType.SingleFamily, 2400, null, at);
        _orders.FindOrderAsync(s.Id, Arg.Any<CancellationToken>()).Returns(new OrderSource(s, "Jordan Rivera", "jordan@example.com", "555-0100", [home]));
        return s;
    }

    private static StaffPrincipal Crew(Location l) => new(Guid.NewGuid(), StaffRole.LocationCrewManager, [l.Id]);
    private static StaffPrincipal Admin(Location l) => new(Guid.NewGuid(), StaffRole.LocationAdmin, [l.Id]);
    private static StaffPrincipal Central() => new(Guid.NewGuid(), StaffRole.CentralAdmin, []);

    private CheckoutValidation Validation(long total, params (string Season, int Year, long Price)[] lines)
    {
        var checkoutLines = lines.Select(l => new CheckoutLine(Guid.NewGuid().ToString(), $"{l.Season} Home", l.Season, l.Year, "BOTH", "Signature", "desc", "Maple Lane",
            null, null, [], l.Price)).ToList();
        var summary = new CheckoutSummary(Guid.NewGuid(), Start, Start + CheckoutValidation.Window, checkoutLines, checkoutLines.Sum(l => l.PriceMinor), [], 0, 25, false,
            0, 0, 0, 0, new CheckoutTax(0, null, null, "Sales tax"), total, new CheckoutSchedule(false, false, [], "terms"));
        var snapshot = new CheckoutSnapshot(summary,
            new TaxRequest(new TaxAddress("1 St", "Plano", "TX", "75074", "US"), []), new TaxResponse(0, null, null, [], "ref"));
        var v = CheckoutValidation.Create(_account, total, 0, JsonSerializer.Serialize(snapshot), false, Start);
        _validations.Items.Add(v);
        return v;
    }

    // ---- AC-110: the schedule ----

    [Fact]
    public void Split_WhenTotalDoesNotDivide_ShouldAddUpExactlyAndGiveTheRemainderToTheFirst()
    {
        var parts = InstallmentSchedule.Split(100001, [1, 1, 1]);

        parts.Sum().Should().Be(100001);
        parts.Should().Equal(33335, 33333, 33333);
    }

    [Theory]
    [InlineData(231655, 3)]
    [InlineData(1, 3)]
    [InlineData(0, 2)]
    [InlineData(999999999999, 7)]
    public void Split_ForAnyTotal_ShouldSumToTheTotal(long total, int parts)
    {
        var weights = Enumerable.Range(1, parts).Select(i => (long)i * 17).ToList();

        var result = InstallmentSchedule.Split(total, weights);

        result.Sum().Should().Be(total);
        result.Should().OnlyContain(a => a >= 0);
    }

    [Fact]
    public void Split_WhenAllWeightsAreZero_ShouldSplitEvenly()
    {
        InstallmentSchedule.Split(10, [0, 0, 0]).Should().Equal(4, 3, 3);
    }

    [Fact]
    public void Split_WhenTotalIsNegative_ShouldThrow()
    {
        var act = () => InstallmentSchedule.Split(-1, [1]);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Build_ForSeveralSeasons_ShouldOrderThemAndDueEachBeforeItsSeason()
    {
        var today = new DateOnly(2026, 12, 8);
        var weights = new List<SeasonWeight> { new("Fall", 2027, 20000), new("Christmas", 2026, 50000), new("Spring", 2027, 30000), new("Spring", 2027, 0) };

        var plan = InstallmentSchedule.Build(weights, 231655, today);

        plan.Select(p => p.Label).Should().Equal("Christmas 2026", "Spring 2027", "Fall 2027");
        plan.Sum(p => p.AmountMinor).Should().Be(231655);
        plan[0].DueDate.Should().Be(today, "the first installment confirms the order");
        plan[1].DueDate.Should().Be(new DateOnly(2027, 3, 1)).And.BeBefore(InstallmentSchedule.SeasonStart("Spring", 2027));
        plan[2].DueDate.Should().Be(new DateOnly(2027, 9, 1)).And.BeBefore(InstallmentSchedule.SeasonStart("Fall", 2027));
        plan.Select(p => p.Sequence).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Build_WhenARemainderExists_ShouldGiveItToTheFirstInstallment()
    {
        var plan = InstallmentSchedule.Build([new("Christmas", 2026, 1), new("Spring", 2027, 1), new("Fall", 2027, 1)], 100001, new DateOnly(2026, 12, 8));

        plan.Select(p => p.AmountMinor).Should().Equal(33335, 33333, 33333);
    }

    [Fact]
    public void Build_WhenTheDueDateHasAlreadyPassed_ShouldDueOnTheOrderDateNeverEarlier()
    {
        var order = new DateOnly(2027, 2, 25);

        var plan = InstallmentSchedule.Build([new("Christmas", 2026, 1), new("Spring", 2027, 1)], 100, order);

        plan.Should().OnlyContain(p => p.DueDate >= order);
    }

    [Theory]
    [InlineData("Spring", 3)]
    [InlineData("Summer", 6)]
    [InlineData("Fall", 9)]
    [InlineData("Christmas", 12)]
    [InlineData("Halloween", 1)]
    public void SeasonStart_ShouldBeKnownPerSeason(string season, int month)
    {
        InstallmentSchedule.SeasonStart(season, 2027).Month.Should().Be(month);
    }

    [Fact]
    public void Build_WhenAWeightIsNegative_ShouldThrow()
    {
        var act = () => InstallmentSchedule.Build([new("Fall", 2026, -1)], 10, new DateOnly(2026, 1, 1));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ---- AC-109: the options ----

    [Fact]
    public async Task GetOptions_WhenCartSpansSeasons_ShouldShowBothOptionsWithTotalDueNowAndCompleteSchedule()
    {
        var v = Validation(231655, ("Christmas", 2026, 100000), ("Spring", 2027, 100000), ("Fall", 2027, 100000));

        var r = await _sut.GetOptionsAsync(_account, v.Id);

        r.Outcome.Should().Be(InstallmentOutcome.Ok);
        var o = r.Value!;
        o.InstallmentsEligible.Should().BeTrue();
        o.Full.DueNowMinor.Should().Be(231655);
        o.Full.Schedule.Should().ContainSingle().Which.AmountMinor.Should().Be(231655);
        o.Installments!.Schedule.Should().HaveCount(3);
        o.Installments.Schedule.Sum(s => s.AmountMinor).Should().Be(231655);
        o.Installments.DueNowMinor.Should().Be(o.Installments.Schedule[0].AmountMinor).And.Be(77219, "the remainder goes to the first installment");
        o.TermsVersion.Should().Be(RenewalConsentTerms.Version);
        o.RenewalTerms.Should().Contain("opt-in");
    }

    [Fact]
    public async Task GetOptions_WhenCartIsASingleSeason_ShouldOfferPayInFullOnly()
    {
        var v = Validation(50000, ("Fall", 2026, 30000), ("Fall", 2026, 20000));

        var r = await _sut.GetOptionsAsync(_account, v.Id);

        r.Value!.InstallmentsEligible.Should().BeFalse();
        r.Value.Installments.Should().BeNull();
        r.Value.Full.DueNowMinor.Should().Be(50000);
    }

    [Fact]
    public async Task GetOptions_WhenValidationMissingUnknownOrOtherAccounts_ShouldBeRefused()
    {
        var v = Validation(1000, ("Fall", 2026, 1000));

        (await _sut.GetOptionsAsync(_account, null)).Outcome.Should().Be(InstallmentOutcome.Invalid);
        (await _sut.GetOptionsAsync(_account, Guid.Empty)).Outcome.Should().Be(InstallmentOutcome.Invalid);
        (await _sut.GetOptionsAsync(_account, Guid.NewGuid())).Outcome.Should().Be(InstallmentOutcome.NotFound);
        (await _sut.GetOptionsAsync(Guid.NewGuid(), v.Id)).Outcome.Should().Be(InstallmentOutcome.NotFound);
    }

    [Fact]
    public async Task GetOptions_WhenValidationExpired_ShouldConflict()
    {
        var v = Validation(1000, ("Fall", 2026, 1000));
        _clock.Now = Start + CheckoutValidation.Window + TimeSpan.FromMinutes(1);

        var r = await _sut.GetOptionsAsync(_account, v.Id);

        r.Outcome.Should().Be(InstallmentOutcome.Conflict);
        r.Code.Should().Be(InstallmentPlanService.ValidationExpired);
    }

    [Fact]
    public async Task GetOptions_WhenStoredValidationIsUnreadable_ShouldBeInvalid()
    {
        var v = CheckoutValidation.Create(_account, 1, 0, "not json", false, Start);
        _validations.Items.Add(v);

        var r = await _sut.GetOptionsAsync(_account, v.Id);

        r.Outcome.Should().Be(InstallmentOutcome.Invalid);
        r.Code.Should().Be("VALIDATION_UNREADABLE");
    }

    // ---- AC-111: plans and consent ----

    [Fact]
    public async Task List_WhenOrderWasConfirmedWithTheTick_ShouldStoreConsentWithTimestampAndTermsVersion()
    {
        Confirmed(autoRenew: true);

        var plans = await _sut.ListAsync(_account);

        var plan = plans.Should().ContainSingle().Subject;
        plan.AutoRenew.OptedIn.Should().BeTrue();
        plan.AutoRenew.Active.Should().BeTrue();
        plan.AutoRenew.ConsentUtc.Should().Be(Start);
        plan.AutoRenew.TermsVersion.Should().Be(RenewalConsentTerms.Version);
        plan.Installments.Select(i => i.Status).Should().Equal(InstallmentStatus.Paid, InstallmentStatus.Scheduled, InstallmentStatus.Scheduled);
        plan.Installments.Sum(i => i.AmountMinor).Should().Be(100000);
    }

    [Fact]
    public async Task List_WhenOrderWasConfirmedWithoutTheTick_ShouldCreateNoConsentAndNoRenewal()
    {
        Confirmed(autoRenew: false);

        var plan = (await _sut.ListAsync(_account)).Single();

        plan.AutoRenew.OptedIn.Should().BeFalse();
        plan.AutoRenew.Active.Should().BeFalse();
        plan.AutoRenew.ConsentUtc.Should().BeNull();
        plan.AutoRenew.TermsVersion.Should().BeNull();
        _repo.Plans.Single().RenewalActive.Should().BeFalse();
    }

    [Fact]
    public async Task List_WhenCalledTwice_ShouldNotCreateASecondPlan()
    {
        Confirmed();

        await _sut.ListAsync(_account);
        await _sut.ListAsync(_account);

        _repo.Plans.Should().HaveCount(1);
    }

    [Fact]
    public async Task List_ShouldOnlyShowTheOwnersPlansAndNeverTheSavedPaymentMethod()
    {
        Confirmed();
        Confirmed(account: Guid.NewGuid());

        var mine = await _sut.ListAsync(_account);

        mine.Should().HaveCount(1);
        JsonSerializer.Serialize(mine).Should().NotContain("pm_sim_abc12345");
    }

    [Fact]
    public async Task List_WhenSessionIsNotConfirmedOrHasNoToken_ShouldCreateNoPlan()
    {
        var pending = PaymentSession.Create(Guid.NewGuid(), _account, Guid.NewGuid(), PayModes.Installments, null, false, 3, 1, 2, "cs_x",
            Snapshot(2, ThreeSeasons).ToJson(), Start, TimeSpan.FromMinutes(30));
        _repo.Sessions.Add(pending);

        (await _sut.ListAsync(_account)).Should().BeEmpty();
    }

    [Fact]
    public async Task SetAutoRenew_WhenRevoked_ShouldStopRenewalAndKeepTheSchedule()
    {
        Confirmed(autoRenew: true);
        var plan = (await _sut.ListAsync(_account)).Single();
        _clock.Now = Start.AddDays(10);

        var r = await _sut.SetAutoRenewAsync(_account, plan.Id, false, null);

        r.Outcome.Should().Be(InstallmentOutcome.Ok);
        r.Value!.AutoRenew.Active.Should().BeFalse();
        r.Value.AutoRenew.RevokedUtc.Should().Be(Start.AddDays(10));
        r.Value.AutoRenew.ConsentUtc.Should().Be(Start, "the consent history stays");
        r.Value.Installments.Select(i => (i.AmountMinor, i.DueDate)).Should().Equal(plan.Installments.Select(i => (i.AmountMinor, i.DueDate)));
    }

    [Fact]
    public async Task SetAutoRenew_WhenRevokedTwice_ShouldKeepTheFirstRevocation()
    {
        Confirmed(autoRenew: true);
        var plan = (await _sut.ListAsync(_account)).Single();
        await _sut.SetAutoRenewAsync(_account, plan.Id, false, null);
        _clock.Now = Start.AddDays(5);

        var r = await _sut.SetAutoRenewAsync(_account, plan.Id, false, null);

        r.Value!.AutoRenew.RevokedUtc.Should().Be(Start);
    }

    [Fact]
    public async Task SetAutoRenew_WhenOptingInWithCurrentTerms_ShouldStoreConsentAnewAndClearTheRevocation()
    {
        Confirmed(autoRenew: false);
        var plan = (await _sut.ListAsync(_account)).Single();
        _clock.Now = Start.AddDays(3);

        var r = await _sut.SetAutoRenewAsync(_account, plan.Id, true, RenewalConsentTerms.Version);

        r.Outcome.Should().Be(InstallmentOutcome.Ok);
        r.Value!.AutoRenew.Active.Should().BeTrue();
        r.Value.AutoRenew.ConsentUtc.Should().Be(Start.AddDays(3));
        r.Value.AutoRenew.TermsVersion.Should().Be(RenewalConsentTerms.Version);
        r.Value.AutoRenew.RevokedUtc.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1999-01")]
    public async Task SetAutoRenew_WhenOptingInWithoutTheCurrentTermsVersion_ShouldBeInvalid(string? version)
    {
        Confirmed();
        var plan = (await _sut.ListAsync(_account)).Single();

        var r = await _sut.SetAutoRenewAsync(_account, plan.Id, true, version);

        r.Outcome.Should().Be(InstallmentOutcome.Invalid);
        r.Errors.Should().ContainKey("termsVersion");
        _repo.Plans.Single().AutoRenewOptIn.Should().BeFalse();
    }

    [Fact]
    public async Task SetAutoRenew_WhenOptInMissing_ShouldBeInvalid()
    {
        var r = await _sut.SetAutoRenewAsync(_account, Guid.NewGuid(), null, null);

        r.Outcome.Should().Be(InstallmentOutcome.Invalid);
        r.Errors.Should().ContainKey("optIn");
    }

    [Fact]
    public async Task SetAutoRenew_WhenPlanIsAnotherCustomersOrUnknown_ShouldBeNotFound()
    {
        var other = Guid.NewGuid();
        Confirmed(account: other);
        var theirs = (await _sut.ListAsync(other)).Single();

        (await _sut.SetAutoRenewAsync(_account, theirs.Id, false, null)).Outcome.Should().Be(InstallmentOutcome.NotFound);
        (await _sut.SetAutoRenewAsync(_account, Guid.NewGuid(), false, null)).Outcome.Should().Be(InstallmentOutcome.NotFound);
        _repo.Plans.Single().AutoRenewOptIn.Should().BeFalse();
    }

    [Fact]
    public async Task SetAutoRenew_WhenEveryInstallmentIsPaid_ShouldRefuseOptIn()
    {
        Confirmed(lines: [("Fall", 2026, 100000)]);
        var plan = (await _sut.ListAsync(_account)).Single();

        var r = await _sut.SetAutoRenewAsync(_account, plan.Id, true, RenewalConsentTerms.Version);

        r.Outcome.Should().Be(InstallmentOutcome.Conflict);
        r.Code.Should().Be(InstallmentPlanService.NothingScheduled);
    }

    // ---- AC-112: scheduled charges ----

    [Fact]
    public async Task RunDueCharges_WhenAnInstallmentIsDue_ShouldChargeTheSavedMethodOnceAndMarkItPaid()
    {
        Confirmed();
        await _sut.ListAsync(_account);
        _clock.Now = new DateTimeOffset(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

        var run = await _sut.RunDueChargesAsync();

        run.Should().Be(new ChargeRunResult(1, 0));
        var plan = _repo.Plans.Single();
        plan.Installments.Select(i => i.Status).Should().Equal(InstallmentStatus.Paid, InstallmentStatus.Paid, InstallmentStatus.Scheduled);
        await _charger.Received(1).ChargeAsync(
            Arg.Is<InstallmentChargeRequest>(c => c.PaymentMethodToken == "pm_sim_abc12345" && c.AmountMinor == plan.Installments[1].AmountMinor && c.Currency == "USD"),
            Arg.Any<CancellationToken>());
        var again = await _sut.RunDueChargesAsync();
        again.Should().Be(new ChargeRunResult(0, 0));
        await _charger.Received(1).ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunDueCharges_WhenNothingIsDueYet_ShouldChargeNothing()
    {
        Confirmed();
        _clock.Now = Start.AddDays(20);

        var run = await _sut.RunDueChargesAsync();

        run.Should().Be(new ChargeRunResult(0, 0));
        await _charger.DidNotReceive().ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunDueCharges_WhenTheChargeFails_ShouldMarkPastDueEmailTheCustomerAndQueueForTheOrdersLocationWithoutCancelling()
    {
        var session = Confirmed();
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(false, "The provider declined the payment."));
        _clock.Now = new DateTimeOffset(2027, 3, 3, 8, 0, 0, TimeSpan.Zero);

        var run = await _sut.RunDueChargesAsync();

        run.Should().Be(new ChargeRunResult(0, 1));
        var plan = _repo.Plans.Single();
        var failed = plan.Installments.Single(i => i.Sequence == 2);
        failed.Status.Should().Be(InstallmentStatus.PastDue);
        failed.FailureReason.Should().Be("The provider declined the payment.");
        await _notifier.Received(1).SendPastDueAsync(
            Arg.Is<PastDueNotice>(n => n.ToEmail == "jordan@example.com" && n.OrderNumber == session.OrderNumber && n.Sequence == 2 && n.InstallmentCount == 3 && n.AmountMinor == failed.AmountMinor),
            Arg.Any<CancellationToken>());
        var item = _repo.Queue.Should().ContainSingle().Subject;
        item.LocationId.Should().Be(_plano.Id);
        item.InstallmentId.Should().Be(failed.Id);
        item.CustomerEmailed.Should().BeTrue();
        item.AmountMinor.Should().Be(failed.AmountMinor);
        session.Status.Should().Be(PaymentStatus.Confirmed, "a failed installment never cancels the order");
        plan.Installments.Single(i => i.Sequence == 3).Status.Should().Be(InstallmentStatus.Scheduled);
    }

    [Fact]
    public async Task RunDueCharges_WhenAnInstallmentIsAlreadyPastDue_ShouldNotChargeOrNotifyAgain()
    {
        Confirmed();
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(false, "declined"));
        _clock.Now = new DateTimeOffset(2027, 3, 3, 8, 0, 0, TimeSpan.Zero);
        await _sut.RunDueChargesAsync();

        var again = await _sut.RunDueChargesAsync();

        again.Should().Be(new ChargeRunResult(0, 0));
        await _charger.Received(1).ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>());
        await _notifier.Received(1).SendPastDueAsync(Arg.Any<PastDueNotice>(), Arg.Any<CancellationToken>());
        _repo.Queue.Should().HaveCount(1);
    }

    [Fact]
    public async Task RunDueCharges_WhenTwoInstallmentsAreDueAndTheFirstFails_ShouldNotChargeTheSecond()
    {
        Confirmed();
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(false, "declined"));
        _clock.Now = new DateTimeOffset(2027, 10, 1, 8, 0, 0, TimeSpan.Zero);

        var run = await _sut.RunDueChargesAsync();

        run.Should().Be(new ChargeRunResult(0, 1));
        await _charger.Received(1).ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunDueCharges_WhenTheChargerThrows_ShouldTreatItAsAFailureWithoutLeakingTheError()
    {
        Confirmed();
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns<Task<InstallmentChargeResult>>(_ => throw new HttpRequestException("secret host details"));
        _clock.Now = new DateTimeOffset(2027, 3, 3, 8, 0, 0, TimeSpan.Zero);

        var run = await _sut.RunDueChargesAsync();

        run.PastDue.Should().Be(1);
        _repo.Plans.Single().Installments.Single(i => i.Sequence == 2).FailureReason.Should().Be(InstallmentPlanService.ChargeFailedReason);
    }

    [Fact]
    public async Task RunDueCharges_WhenTheEmailCannotBeSent_ShouldStillQueueTheItemAndSayNotEmailed()
    {
        Confirmed();
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(false, "declined"));
        _notifier.SendPastDueAsync(Arg.Any<PastDueNotice>(), Arg.Any<CancellationToken>()).Returns<Task<bool>>(_ => throw new InvalidOperationException("smtp down"));
        _clock.Now = new DateTimeOffset(2027, 3, 3, 8, 0, 0, TimeSpan.Zero);

        var run = await _sut.RunDueChargesAsync();

        run.PastDue.Should().Be(1);
        _repo.Queue.Should().ContainSingle().Which.CustomerEmailed.Should().BeFalse();
    }

    [Fact]
    public async Task RunDueCharges_WhenTheOrdersHomeIsInNoLocation_ShouldQueueWithoutLocation()
    {
        Confirmed(zip: "99999");
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(false, "declined"));
        _clock.Now = new DateTimeOffset(2027, 3, 3, 8, 0, 0, TimeSpan.Zero);

        await _sut.RunDueChargesAsync();

        _repo.Queue.Single().LocationId.Should().BeNull();
    }

    [Fact]
    public async Task RunDueCharges_ShouldCreateMissingPlansFirst()
    {
        Confirmed();
        _clock.Now = new DateTimeOffset(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

        var run = await _sut.RunDueChargesAsync();

        run.Charged.Should().Be(1);
        _repo.Plans.Should().HaveCount(1);
    }

    // ---- AC-112: staff queue ----

    private async Task SeedQueue()
    {
        Confirmed();
        Confirmed(account: Guid.NewGuid(), zip: "78701");
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(false, "declined"));
        _clock.Now = new DateTimeOffset(2027, 3, 6, 8, 0, 0, TimeSpan.Zero);
        (await _sut.RunDueChargesAsync()).PastDue.Should().Be(2);
    }

    [Fact]
    public async Task ListPastDue_ForLocationAdmin_ShouldShowOnlyTheirLocationWithDaysLate()
    {
        await SeedQueue();

        var r = await _sut.ListPastDueAsync(Admin(_plano), null);

        r.Outcome.Should().Be(InstallmentOutcome.Ok);
        r.Value!.Scope.Should().Be("Dallas-Fort Worth");
        r.Value.LocationScoped.Should().BeTrue();
        var row = r.Value.Items.Should().ContainSingle().Subject;
        row.DaysLate.Should().Be(5);
        row.Sequence.Should().Be(2);
        row.InstallmentCount.Should().Be(3);
        row.CustomerName.Should().Be("Jordan Rivera");
        row.CustomerEmailed.Should().BeTrue();
        row.LocationName.Should().Be("Dallas-Fort Worth");
    }

    [Fact]
    public async Task ListPastDue_ForCentralAdmin_ShouldShowEveryLocationAndCanFilter()
    {
        await SeedQueue();

        var all = await _sut.ListPastDueAsync(Central(), null);
        var one = await _sut.ListPastDueAsync(Central(), _austin.Id);

        all.Value!.Scope.Should().Be("All locations");
        all.Value.LocationScoped.Should().BeFalse();
        all.Value.Items.Should().HaveCount(2);
        one.Value!.Items.Should().ContainSingle().Which.LocationName.Should().Be("Austin");
        one.Value.LocationScoped.Should().BeTrue();
    }

    [Fact]
    public async Task ListPastDue_WhenLocationAdminAsksForAnotherLocation_ShouldBeForbidden()
    {
        await SeedQueue();

        (await _sut.ListPastDueAsync(Admin(_plano), _austin.Id)).Outcome.Should().Be(InstallmentOutcome.Forbidden);
    }

    [Fact]
    public async Task ListPastDue_ForCrewManager_ShouldBeForbiddenBecauseTheQueueCarriesMoney()
    {
        await SeedQueue();

        (await _sut.ListPastDueAsync(Crew(_plano), null)).Outcome.Should().Be(InstallmentOutcome.Forbidden);
    }

    [Fact]
    public async Task ListPastDue_WhenNothingIsPastDue_ShouldBeEmpty()
    {
        var r = await _sut.ListPastDueAsync(Admin(_plano), null);

        r.Value!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task ListPastDue_WhenOrderHasNoLocation_ShouldBeVisibleToCentralAdminOnly()
    {
        Confirmed(zip: "99999");
        _charger.ChargeAsync(Arg.Any<InstallmentChargeRequest>(), Arg.Any<CancellationToken>()).Returns(new InstallmentChargeResult(false, "declined"));
        _clock.Now = new DateTimeOffset(2027, 3, 3, 8, 0, 0, TimeSpan.Zero);
        await _sut.RunDueChargesAsync();

        (await _sut.ListPastDueAsync(Admin(_plano), null)).Value!.Items.Should().BeEmpty();
        (await _sut.ListPastDueAsync(Central(), null)).Value!.Items.Should().ContainSingle().Which.LocationName.Should().BeNull();
    }

    // ---- domain invariants ----

    [Fact]
    public void Plan_WhenScheduleDoesNotAddUpToTheTotal_ShouldThrow()
    {
        var schedule = InstallmentSchedule.Build([new("Fall", 2026, 1), new("Spring", 2027, 1)], 100, new DateOnly(2026, 12, 8));

        var act = () => InstallmentPlan.Create(Guid.NewGuid(), Guid.NewGuid(), "SP-1", "pm_sim_abc12345", 101, schedule, false, Start);

        act.Should().Throw<ArgumentException>().WithMessage("*add up*");
    }

    [Theory]
    [InlineData("4242424242424242")]
    [InlineData("")]
    [InlineData(null)]
    public void Plan_WhenTokenIsNotAProviderToken_ShouldThrow(string? token)
    {
        var schedule = InstallmentSchedule.Build([new("Fall", 2026, 1)], 100, new DateOnly(2026, 12, 8));

        var act = () => InstallmentPlan.Create(Guid.NewGuid(), Guid.NewGuid(), "SP-1", token!, 100, schedule, false, Start);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Installment_ShouldOnlyGoPastDueFromScheduledAndNotBePaidTwice()
    {
        var schedule = InstallmentSchedule.Build([new("Fall", 2026, 1), new("Spring", 2027, 1)], 100, new DateOnly(2026, 12, 8));
        var plan = InstallmentPlan.Create(Guid.NewGuid(), Guid.NewGuid(), "SP-1", "pm_sim_abc12345", 100, schedule, false, Start);
        var paid = plan.Installments[0];
        var next = plan.Installments[1];

        var pastDuePaid = () => paid.MarkPastDue("x", Start);
        var payAgain = () => paid.MarkPaid(Start);
        next.MarkPastDue(new string('x', 500), Start);
        var again = () => next.MarkPastDue("y", Start);

        pastDuePaid.Should().Throw<InvalidOperationException>();
        payAgain.Should().Throw<InvalidOperationException>();
        again.Should().Throw<InvalidOperationException>();
        next.FailureReason!.Length.Should().Be(Installment.MaxReasonLength);
        plan.Next.Should().BeSameAs(next);
        next.MarkPaid(Start.AddDays(1));
        next.FailureReason.Should().BeNull();
        plan.Next.Should().BeNull();
    }

    [Fact]
    public void Plan_OptIn_WhenTermsVersionIsOld_ShouldThrow()
    {
        var schedule = InstallmentSchedule.Build([new("Fall", 2026, 1), new("Spring", 2027, 1)], 100, new DateOnly(2026, 12, 8));
        var plan = InstallmentPlan.Create(Guid.NewGuid(), Guid.NewGuid(), "SP-1", "pm_sim_abc12345", 100, schedule, false, Start);

        var act = () => plan.OptIn("old", Start);

        act.Should().Throw<ArgumentException>();
        plan.AutoRenewOptIn.Should().BeFalse();
    }
}
