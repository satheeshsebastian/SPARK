using FluentAssertions;
using NSubstitute;
using Spark.Application.Cart;
using Spark.Application.Checkout;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Application.Loyalty;
using Spark.Application.Pricing;
using Spark.Domain.Checkout;
using Spark.Domain.Pricing;

namespace Spark.Application.Tests.Checkout;

public class CheckoutValidationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeRepo : ICheckoutValidationRepository
    {
        public List<CheckoutValidation> Items { get; } = [];
        public Task<CheckoutValidation?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(v => v.Id == id && v.AccountId == accountId));
        public Task AddAsync(CheckoutValidation validation, CancellationToken ct = default) { Items.Add(validation); return Task.CompletedTask; }
    }

    private sealed class FakeTax : ITaxService
    {
        public List<TaxRequest> Requests { get; } = [];
        public Func<TaxRequest, TaxResponse> Respond { get; set; } = r => new TaxResponse(r.Lines.Sum(l => l.TaxableMinor) * 825 / 10000, 8.25m, "TX", [], "ref-1");
        public Exception? Fail { get; set; }
        public Task<TaxResponse> CalculateAsync(TaxRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Fail is null ? Task.FromResult(Respond(request)) : Task.FromException<TaxResponse>(Fail);
        }
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Home { get; } = Guid.NewGuid();
        public List<CartLineView> Lines { get; } = [];
        public FakeRepo Repo { get; } = new();
        public FakeTax Tax { get; } = new();
        public DateOnly? NextDate { get; set; } = new DateOnly(2026, 12, 14);
        public bool Serviceable { get; set; } = true;
        public int Balance { get; set; } = 1240;
        public long Discount { get; set; }
        public bool CapApplied { get; set; }
        public ICartService Cart { get; } = Substitute.For<ICartService>();
        public IQuoteCalculatorService Quotes { get; } = Substitute.For<IQuoteCalculatorService>();
        public ICustomerProfileService Profiles { get; } = Substitute.For<ICustomerProfileService>();
        public IAvailabilityService Availability { get; } = Substitute.For<IAvailabilityService>();
        public ILoyaltyLedgerService Loyalty { get; } = Substitute.For<ILoyaltyLedgerService>();
        public CheckoutValidationService Svc { get; }

        public Fixture()
        {
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Cart.GetAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(new CartResult(CartOutcome.Ok, BuildCart())));
            Quotes.QuoteAsync(Arg.Any<Guid>(), Arg.Any<QuoteRequest?>(), Arg.Any<CancellationToken>()).Returns(c =>
            {
                var req = c.ArgAt<QuoteRequest?>(1)!;
                var q = req.Lines!.Select((r, i) =>
                {
                    var line = Lines.First(l => l.PackageId == r.PackageId);
                    return new QuoteLine($"L{i + 1}", line.PackageId, line.PackageName, Guid.NewGuid(), "SIGNATURE",
                        new QuoteInterior(line.PriceMinor - 10000, 4, 3, 1, 10000, 10000, line.PriceMinor), null,
                        [new QuoteAddOn(Guid.NewGuid(), "Extra wreath", 2, 2500, 5000)], line.PriceMinor);
                }).ToList();
                return Task.FromResult(new QuoteResult(QuoteOutcome.Ok, Lines: q));
            });
            Profiles.GetHomeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c =>
                Task.FromResult(CustomerResult<HomeDto>.Ok(new HomeDto(c.ArgAt<Guid>(1), "Maple Lane", "412 Maple St", "Plano", "TX", "75074", "US", "single-family", 2400, null, false, null))));
            Availability.CheckHomeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c =>
                Task.FromResult(new HomeAvailabilityResult(AvailabilityOutcome.Ok, c.ArgAt<Guid>(1),
                    new AvailabilityResult(Serviceable, Guid.NewGuid(), "Plano", "America/Chicago", NextDate))));
            Loyalty.GetSummaryAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(new LoyaltySummary(Balance, [], [])));
            Svc = new CheckoutValidationService(Cart, Profiles, Availability, Quotes, Loyalty, Tax, Repo, time);
        }

        public CartLineView AddLine(string name, string season, int year, long price, Guid? home = null, string? recipient = null)
        {
            var l = new CartLineView(Guid.NewGuid(), Guid.NewGuid(), name, season, year, "BOTH", ["INTERIOR", "EXTERIOR"], null, "SIGNATURE", 4,
                [], [], [], recipient is null ? home ?? Home : home, "Maple Lane", recipient, price, true, null, null, null);
            Lines.Add(l);
            return l;
        }

        private CartView BuildCart()
        {
            var subtotal = Lines.Where(l => l.Available).Sum(l => l.PriceMinor);
            var discounts = Discount > 0
                ? new List<Spark.Application.Pricing.AppliedDiscount> { new(Guid.NewGuid(), "Multi-season", "MULTI_SEASON", 10, Discount, []) }
                : new List<Spark.Application.Pricing.AppliedDiscount>();
            return new CartView("home", [new CartGroupView("g", "HOME", "For: Maple Lane", subtotal, Lines.ToList())], Lines.Count,
                Lines.Count(l => !l.Available), subtotal, discounts, Discount, 25, 0, CapApplied, subtotal - Discount);
        }
    }

    private static CheckoutValidationRequest Req(Guid? prev = null, int? pts = null, bool? accept = null) => new(prev, pts, accept);

    // ---- AC-064 ----
    [Fact]
    public async Task Validate_WhenCartIsValid_ShouldReturnSummaryAndStoreValidationWithinWindow()
    {
        var f = new Fixture();
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Outcome.Should().Be(CheckoutOutcome.Ok);
        r.Summary!.Lines.Single().ServiceDate.Should().Be(new DateOnly(2026, 12, 14));
        f.Repo.Items.Should().ContainSingle().Which.ExpiresUtc.Should().Be(Now + CheckoutValidation.Window);
        r.Summary.ValidationId.Should().Be(f.Repo.Items[0].Id);
        await f.Availability.Received(1).CheckHomeAsync(f.Account, f.Home, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Validate_WhenCartEmpty_ShouldBeRejected()
    {
        var f = new Fixture();

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Outcome.Should().Be(CheckoutOutcome.Rejected);
        r.Code.Should().Be(CheckoutValidationService.EmptyCart);
        f.Repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Validate_WhenAPackageIsNoLongerAvailable_ShouldBlockBeforeTax()
    {
        var f = new Fixture();
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);
        f.Lines.Add(f.Lines[0] with { Id = Guid.NewGuid(), Available = false });

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Outcome.Should().Be(CheckoutOutcome.Rejected);
        r.Code.Should().Be(CheckoutValidationService.CartUnavailable);
        f.Tax.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Validate_WhenHomeNotServiceableOrNoDate_ShouldBlock(bool serviceable, bool hasDate)
    {
        var f = new Fixture { Serviceable = serviceable, NextDate = hasDate ? new DateOnly(2026, 12, 14) : null };
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Outcome.Should().Be(CheckoutOutcome.Rejected);
        r.Code.Should().Be(CheckoutValidationService.LocationUnavailable);
        f.Repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Validate_WhenPriceRejectedByPricing_ShouldBlock()
    {
        var f = new Fixture();
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);
        f.Quotes.QuoteAsync(Arg.Any<Guid>(), Arg.Any<QuoteRequest?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QuoteResult(QuoteOutcome.Rejected, Code: "ROOMS_ABOVE_MAX", Message: "Too many rooms.")));

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Code.Should().Be(CheckoutValidationService.PriceUnavailable);
        r.Message.Should().Be("Too many rooms.");
    }

    [Fact]
    public async Task Validate_WhenTaxChangedSincePreviousValidation_ShouldReturnPriceChangedWithChangesAndNewQuote()
    {
        var f = new Fixture();
        f.AddLine("Christmas Classic", "Christmas", 2026, 100000);
        var first = await f.Svc.ValidateAsync(f.Account, null);
        f.NextDate = new DateOnly(2026, 12, 15);
        f.Tax.Respond = r => new TaxResponse(20810, 8.25m, "TX", [], "ref-2");

        var second = await f.Svc.ValidateAsync(f.Account, Req(first.Summary!.ValidationId));

        second.Outcome.Should().Be(CheckoutOutcome.PriceChanged);
        second.Code.Should().Be(CheckoutValidationService.PriceChanged);
        second.Changes!.Select(c => c.Kind).Should().Contain(["DATE", "TAX", "TOTAL"]);
        second.Summary!.Tax.TotalMinor.Should().Be(20810);
        second.Summary.ValidationId.Should().NotBe(first.Summary.ValidationId);
    }

    [Fact]
    public async Task Validate_WhenNothingChanged_ShouldBeOkWithPreviousValidationId()
    {
        var f = new Fixture();
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);
        var first = await f.Svc.ValidateAsync(f.Account, null);

        var again = await f.Svc.ValidateAsync(f.Account, Req(first.Summary!.ValidationId));

        again.Outcome.Should().Be(CheckoutOutcome.Ok);
    }

    [Fact]
    public async Task Validate_WhenPreviousValidationBelongsToAnotherAccount_ShouldIgnoreIt()
    {
        var f = new Fixture();
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);
        var other = CheckoutValidation.Create(Guid.NewGuid(), 1, 0, "{}", false, Now);
        f.Repo.Items.Add(other);

        (await f.Svc.ValidateAsync(f.Account, Req(other.Id))).Outcome.Should().Be(CheckoutOutcome.Ok);
    }

    // ---- AC-065 ----
    [Fact]
    public async Task Validate_ShouldItemizePartsExtraRoomsAddOnsDiscountsPointsTaxAndTotal()
    {
        var f = new Fixture { Discount = 10000 };
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);

        var r = await f.Svc.ValidateAsync(f.Account, Req(pts: 500));

        var s = r.Summary!;
        s.Lines.Single().Items.Select(i => (i.Kind, i.AmountMinor)).Should().Equal(("INTERIOR", 90000L), ("EXTRA_ROOMS", 10000L), ("ADD_ON", 5000L));
        s.SubtotalMinor.Should().Be(100000);
        s.Discounts.Single().SavingsMinor.Should().Be(10000);
        s.DiscountTotalMinor.Should().Be(10000);
        s.Tax.TotalMinor.Should().Be(7425); // 8.25% of 90,000
        s.Tax.Label.Should().Be("Sales tax (tax service, TX 8.25%)");
        s.PointsApplied.Should().Be(500);
        s.PointsValueMinor.Should().Be(2500);
        s.FeesMinor.Should().Be(0);
        s.TotalDueMinor.Should().Be(100000 - 10000 + 7425 - 2500);
    }

    [Fact]
    public async Task Validate_WhenCapBinds_ShouldFlagEveryDiscountAsCapApplied()
    {
        var f = new Fixture { Discount = 25000, CapApplied = true };
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Summary!.CapApplied.Should().BeTrue();
        r.Summary.Discounts.Should().OnlyContain(d => d.CapApplied);
    }

    [Fact]
    public async Task Validate_WhenPointsExceedBalanceOrAreNegative_ShouldClampOrReject()
    {
        var f = new Fixture { Balance = 100 };
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);

        (await f.Svc.ValidateAsync(f.Account, Req(pts: 5000))).Summary!.PointsApplied.Should().Be(100);
        var bad = await f.Svc.ValidateAsync(f.Account, Req(pts: -1));
        bad.Outcome.Should().Be(CheckoutOutcome.Invalid);
        bad.Errors.Should().ContainKey("pointsToApply");
    }

    // ---- AC-066 ----
    [Fact]
    public async Task Validate_WhenPlanSpansSeasonsAndYears_ShouldShowScheduleSummingToTotalAndRequireAcceptance()
    {
        var f = new Fixture { Discount = 12345 };
        f.AddLine("Spring Blossom", "Spring", 2027, 33333);
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100001);
        f.AddLine("Christmas Classic", "Christmas", 2026, 77777);

        var r = await f.Svc.ValidateAsync(f.Account, null);

        var sch = r.Summary!.Schedule;
        sch.Required.Should().BeTrue();
        sch.Accepted.Should().BeFalse();
        sch.Installments.Select(i => i.Label).Should().Equal("Fall 2026", "Christmas 2026", "Spring 2027");
        sch.Installments.Sum(i => i.AmountMinor).Should().Be(r.Summary.TotalDueMinor);
        sch.RenewalTerms.Should().Contain("opt-in");
    }

    [Fact]
    public async Task Validate_WhenScheduleAcceptedOnMultiSeasonPlan_ShouldRecordAcceptance()
    {
        var f = new Fixture();
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);
        f.AddLine("Spring Blossom", "Spring", 2027, 50000);

        var r = await f.Svc.ValidateAsync(f.Account, Req(accept: true));

        r.Summary!.Schedule.Accepted.Should().BeTrue();
        f.Repo.Items.Single().ScheduleAccepted.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_WhenSingleSeason_ShouldNotRequireAcceptance()
    {
        var f = new Fixture();
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);
        f.AddLine("Fall Gift", "Fall", 2026, 50000);

        var r = await f.Svc.ValidateAsync(f.Account, Req(accept: true));

        r.Summary!.Schedule.Required.Should().BeFalse();
        r.Summary.Schedule.Accepted.Should().BeFalse();
    }

    // ---- AC-067 ----
    [Theory]
    [InlineData(typeof(TaxServiceUnavailableException))]
    public async Task Validate_WhenTaxServiceFails_ShouldBlockWithRetryMessageAndStoreNothing(Type exception)
    {
        var f = new Fixture { Tax = { Fail = (Exception)Activator.CreateInstance(exception)! } };
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Outcome.Should().Be(CheckoutOutcome.TaxUnavailable);
        r.Code.Should().Be(CheckoutValidationService.TaxUnavailable);
        r.Message.Should().Contain("try again").And.Contain("never guess tax");
        r.Summary.Should().BeNull();
        f.Repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Validate_WhenTaxServiceReturnsNegativeTax_ShouldTreatItAsUnavailable()
    {
        var f = new Fixture();
        f.Tax.Respond = _ => new TaxResponse(-1, null, null, [], null);
        f.AddLine("Fall Cozy Home", "Fall", 2026, 100000);

        (await f.Svc.ValidateAsync(f.Account, null)).Outcome.Should().Be(CheckoutOutcome.TaxUnavailable);
        f.Repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Validate_WhenOnlyGiftLinesWithoutAHome_ShouldAskForAServiceAddress()
    {
        var f = new Fixture();
        f.AddLine("Spring Blossom", "Spring", 2027, 50000, recipient: "Jordan Lee");

        var r = await f.Svc.ValidateAsync(f.Account, null);

        r.Code.Should().Be(CheckoutValidationService.TaxAddressRequired);
        f.Tax.Requests.Should().BeEmpty();
    }

    // ---- AC-068 ----
    [Fact]
    public async Task Validate_ShouldSendServiceAddressAndTaxableLineAmountsAndStoreTheResponseInTheSnapshot()
    {
        var f = new Fixture { Discount = 10000 };
        var a = f.AddLine("Fall Cozy Home", "Fall", 2026, 60000);
        var b = f.AddLine("Fall Porch", "Fall", 2026, 40000);

        var r = await f.Svc.ValidateAsync(f.Account, null);

        var sent = f.Tax.Requests.Single();
        sent.Address.Should().Be(new TaxAddress("412 Maple St", "Plano", "TX", "75074", "US"));
        sent.Lines.Select(l => (l.LineId, l.TaxableMinor)).Should().Equal((a.Id.ToString(), 54000L), (b.Id.ToString(), 36000L));
        sent.Lines.Sum(l => l.TaxableMinor).Should().Be(90000);
        var stored = f.Repo.Items.Single();
        stored.SnapshotJson.Should().Contain("ref-1").And.Contain("412 Maple St");
        stored.TaxMinor.Should().Be(r.Summary!.Tax.TotalMinor);
        stored.TotalMinor.Should().Be(r.Summary.TotalDueMinor);
    }

    [Fact]
    public void Allocate_ShouldAlwaysSumToTheTotal()
    {
        CheckoutValidationService.Allocate(100, [1, 1, 1]).Sum().Should().Be(100);
        CheckoutValidationService.Allocate(7, [0, 0]).Sum().Should().Be(7);
        CheckoutValidationService.Allocate(5, []).Should().BeEmpty();
    }
}
