using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminPricing;
using Spark.Application.Cart;
using Spark.Application.Catalog;
using Spark.Application.Checkout;
using Spark.Application.Customers;
using Spark.Application.Gifts;
using Spark.Application.Packages;
using Spark.Application.Payments;
using Spark.Domain.Catalog;
using Spark.Domain.Checkout;
using Spark.Domain.Orders;
using Spark.Domain.Packages;
using Spark.Domain.Payments;
using System.Text.Json;

namespace Spark.Application.Tests.Payments;

public class PaymentSessionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeSessions : IPaymentSessionRepository
    {
        public List<PaymentSession> Items { get; } = [];
        public Task<PaymentSession?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(s => s.Id == id && s.AccountId == accountId));
        public Task<PaymentSession?> FindByProviderSessionAsync(string providerSessionId, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(s => s.ProviderSessionId == providerSessionId));
        public Task AddAsync(PaymentSession session, CancellationToken ct = default) { Items.Add(session); return Task.CompletedTask; }
        public Task SaveAsync(PaymentSession session, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeValidations : ICheckoutValidationRepository
    {
        public List<CheckoutValidation> Items { get; } = [];
        public Task<CheckoutValidation?> FindAsync(Guid accountId, Guid id, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(v => v.Id == id && v.AccountId == accountId));
        public Task AddAsync(CheckoutValidation validation, CancellationToken ct = default) { Items.Add(validation); return Task.CompletedTask; }
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Tier { get; } = Guid.NewGuid();
        private readonly RoomType _living = RoomType.Create(AreaKind.Interior, "Living room");
        private readonly RoomType _porch = RoomType.Create(AreaKind.Exterior, "Porch");
        public Guid Living => _living.Id;
        public Guid Porch => _porch.Id;
        public Guid Wreath { get; } = Guid.NewGuid();
        public Guid LineId { get; } = Guid.NewGuid();
        public Package Package { get; }
        public FakeSessions Sessions { get; } = new();
        public FakeValidations Validations { get; } = new();
        public ICartService Cart { get; } = Substitute.For<ICartService>();
        public IPackageRepository Packages { get; } = Substitute.For<IPackageRepository>();
        public ITierRepository Tiers { get; } = Substitute.For<ITierRepository>();
        public ICatalogItemRepository Items { get; } = Substitute.For<ICatalogItemRepository>();
        public IPricingConfigService Pricing { get; } = Substitute.For<IPricingConfigService>();
        public IPaymentProvider Provider { get; } = Substitute.For<IPaymentProvider>();
        public IGiftService Gifts { get; } = Substitute.For<IGiftService>();
        public ICustomerProfileService Profiles { get; } = Substitute.For<ICustomerProfileService>();
        public IReceiptSender Receipts { get; } = Substitute.For<IReceiptSender>();
        public PaymentSessionService Svc { get; }
        public long LinePrice { get; set; } = 100000;
        public bool TwoInstallments { get; set; }
        public CheckoutValidation Validation { get; private set; } = null!;

        public Fixture()
        {
            Package = Package.Create("Fall Cozy Home", "Fall", 3, 5, Guid.NewGuid(), "Cozy", null, null);
            Package.ReplacePart(PackagePartKind.Interior, [new(Living, false, null, [new(Wreath, [new TierContentDraft(Tier, 2, "Premium faux")])])]);
            Package.ReplacePart(PackagePartKind.Exterior, [new(Porch, false, null, [new(Wreath, [new TierContentDraft(Tier, 1, null)])])]);
            Packages.FindAsync(Package.Id, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Package?>(Package));
            Tiers.ListRoomTypesAsync(AreaKind.Interior, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([_living]));
            Tiers.ListRoomTypesAsync(AreaKind.Exterior, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([_porch]));
            Items.FindAsync(Wreath, Arg.Any<CancellationToken>()).Returns(Task.FromResult<CatalogItem?>(CatalogItem.Create("WR-1", "Mantel garland", "Seasonal", "each", null, null, null)));
            Pricing.GetAsync(Arg.Any<DateOnly?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(new PricingConfigView(
                new PricingConfigSnapshot(7, null, "terms", 20m, new Dictionary<Guid, long>(), new Dictionary<string, long>(),
                    new Dictionary<Guid, bool>(), new Dictionary<string, decimal>(), null), [])));
            Cart.GetAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(new CartResult(CartOutcome.Ok, BuildCart())));
            Provider.CreateHostedSessionAsync(Arg.Any<HostedSessionRequest>(), Arg.Any<CancellationToken>())
                .Returns(c => new HostedSession("cs_" + c.Arg<HostedSessionRequest>().SessionId.ToString("N"), "/pay/hosted?session=" + c.Arg<HostedSessionRequest>().SessionId));
            Profiles.GetProfileAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new ProfileDto("Jordan Rivera", "jordan@example.com", null));
            Receipts.SendAsync(Arg.Any<ReceiptMessage>(), Arg.Any<CancellationToken>()).Returns(true);
            Gifts.MarkPaidAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Svc = new PaymentSessionService(Validations, Cart, Packages, Tiers, Items, Pricing, Provider, Sessions, Gifts, Profiles, Receipts, time);
            Validate();
        }

        public CartLineView CartLine() => new(LineId, Package.Id, "Fall Cozy Home", "Fall", 2026, "BOTH", ["INTERIOR", "EXTERIOR"], Tier, "SIGNATURE", 4,
            [new CartNamed(Living, "Living room")], [], [], Guid.NewGuid(), "Maple Lane", null, LinePrice, true, null, null, null);

        private CartView BuildCart() => new("home", [new CartGroupView("g", "HOME", "For: Maple Lane", LinePrice, [CartLine()])], 1, 0, LinePrice, [], 0, 25, 0, false, LinePrice);

        /// <summary>Stores a successful checkout validation: 100000 line, 10000 discount, 7425 tax, total 97425.</summary>
        public void Validate(DateTimeOffset? created = null)
        {
            var items = new List<CheckoutItem>
            {
                new("INTERIOR", "Interior", 3, 80000), new("EXTRA_ROOMS", "Extra rooms", 1, 10000), new("ADD_ON", "Extra wreath", 2, 10000),
            };
            var line = new CheckoutLine(LineId.ToString(), "Fall Cozy Home", "Fall", 2026, "BOTH", "Signature", "Fall Cozy Home, Fall 2026, interior + exterior, Signature, 4 rooms, Maple Lane",
                "Maple Lane", null, new DateOnly(2026, 12, 14), items, 100000);
            var installments = TwoInstallments
                ? new List<CheckoutInstallment> { new("Fall 2026", "Fall", 2026, 48713), new("Spring 2027", "Spring", 2027, 48712) }
                : [new CheckoutInstallment("Fall 2026", "Fall", 2026, 97425)];
            var summary = new CheckoutSummary(
                Guid.NewGuid(), Now, Now + CheckoutValidation.Window, [line], 100000, [new CheckoutDiscount(Guid.NewGuid(), "Multi-season", 10, 10000, false)], 10000, 25, false,
                0, 0, 1240, 0, new CheckoutTax(7425, 8.25m, "TX", "Sales tax"), 97425,
                new CheckoutSchedule(TwoInstallments, TwoInstallments, installments, "terms"));
            var snapshot = new CheckoutSnapshot(summary,
                new TaxRequest(new TaxAddress("1 St", "Plano", "TX", "75074", "US"), [new TaxLineRequest(LineId.ToString(), "Fall", 90000)]),
                new TaxResponse(7425, 8.25m, "TX", [new TaxLineResult(LineId.ToString(), 7425)], "ref-1"));
            Validation = CheckoutValidation.Create(Account, 97425, 7425, JsonSerializer.Serialize(snapshot), TwoInstallments, created ?? Now);
            Validations.Items.Clear();
            Validations.Items.Add(Validation);
        }

        public CreatePaymentSessionRequest Req(string mode = "FULL", bool autoRenew = false) => new(Validation.Id, mode, null, autoRenew);

        public async Task<PaymentSession> Started(string mode = "FULL")
        {
            var r = await Svc.CreateAsync(Account, Req(mode));
            r.Outcome.Should().Be(PaymentOutcome.Ok);
            return Sessions.Items.Single();
        }

        public void Event(PaymentSession s, string id, string type, string? token = null, string? reason = null) =>
            Provider.VerifyWebhook("body", "sig").Returns(new ProviderEvent(id, type, s.ProviderSessionId, token, reason));
    }

    // ---- create ----
    [Fact]
    public async Task Create_WhenPayInFull_ShouldStartPendingSessionForTheTotalAndSendNoCardData()
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(f.Account, f.Req());

        r.Outcome.Should().Be(PaymentOutcome.Ok);
        r.HostedUrl.Should().StartWith("/pay/hosted");
        var s = f.Sessions.Items.Single();
        s.Status.Should().Be(PaymentStatus.Pending);
        s.AmountDueNowMinor.Should().Be(97425);
        s.PayMode.Should().Be(PayModes.Full);
        r.Session!.Snapshot.Should().BeNull("the order is not final until payment is confirmed");
        await f.Provider.Received(1).CreateHostedSessionAsync(
            Arg.Is<HostedSessionRequest>(q => q.AmountMinor == 97425 && q.Currency == "USD" && q.PayMode == "FULL"), Arg.Any<CancellationToken>());
        typeof(PaymentSession).GetProperties().Select(p => p.Name).Should().NotContain(n => n.Contains("Card", StringComparison.OrdinalIgnoreCase) || n.Contains("Cvv", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Create_WhenInstallments_ShouldChargeTheFirstInstallmentOnly()
    {
        var f = new Fixture { TwoInstallments = true };
        f.Validate();

        var r = await f.Svc.CreateAsync(f.Account, f.Req("installments", autoRenew: true));

        r.Outcome.Should().Be(PaymentOutcome.Ok);
        var s = f.Sessions.Items.Single();
        s.AmountDueNowMinor.Should().Be(48713);
        s.TotalMinor.Should().Be(97425);
        s.InstallmentCount.Should().Be(2);
        s.AutoRenewOptIn.Should().BeTrue();
        r.Session!.Next.Should().Be(new NextCharge("Spring 2027", 48712));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("CRYPTO")]
    public async Task Create_WhenPayModeIsMissingOrUnknown_ShouldBeInvalid(string? mode)
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(f.Account, new CreatePaymentSessionRequest(f.Validation.Id, mode, null, null));

        r.Outcome.Should().Be(PaymentOutcome.Invalid);
        r.Errors.Should().ContainKey("payMode");
        f.Sessions.Items.Should().BeEmpty();
        await f.Provider.DidNotReceiveWithAnyArgs().CreateHostedSessionAsync(default!, default);
    }

    [Fact]
    public async Task Create_WhenValidationExpired_ShouldConflict()
    {
        var f = new Fixture();
        f.Validate(Now - TimeSpan.FromHours(1));

        var r = await f.Svc.CreateAsync(f.Account, f.Req());

        r.Outcome.Should().Be(PaymentOutcome.Conflict);
        r.Code.Should().Be(PaymentSessionService.ValidationExpired);
        f.Sessions.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WhenCartPriceChangedSinceValidation_ShouldConflict()
    {
        var f = new Fixture();
        f.LinePrice = 120000;

        var r = await f.Svc.CreateAsync(f.Account, f.Req());

        r.Outcome.Should().Be(PaymentOutcome.Conflict);
        r.Code.Should().Be(PaymentSessionService.CartChanged);
    }

    [Fact]
    public async Task Create_WhenValidationBelongsToAnotherAccount_ShouldBeNotFound()
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(Guid.NewGuid(), f.Req());

        r.Outcome.Should().Be(PaymentOutcome.NotFound);
    }

    // ---- AC-069 / AC-072 ----
    [Fact]
    public async Task Webhook_WhenPaymentSucceedsInFull_ShouldConfirmOrderAndEmailReceiptWithBookingSummary()
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Event(s, "evt_1", ProviderEventTypes.PaymentSucceeded);

        var r = await f.Svc.HandleWebhookAsync("body", "sig");

        r.Outcome.Should().Be(WebhookOutcome.Processed);
        s.Status.Should().Be(PaymentStatus.Confirmed);
        s.OrderNumber.Should().StartWith("SP-");
        s.PaymentMethodToken.Should().BeNull("pay in full stores no payment method");
        s.ReceiptSentUtc.Should().Be(Now);
        await f.Receipts.Received(1).SendAsync(
            Arg.Is<ReceiptMessage>(m => m.ToEmail == "jordan@example.com" && m.OrderNumber == s.OrderNumber && m.BookingSummary.Single().Contains("Dec 14") && m.PaymentSummary.StartsWith("Paid in full")),
            Arg.Any<CancellationToken>());
        await f.Gifts.Received(1).MarkPaidAsync(f.Account, f.LineId, Arg.Any<CancellationToken>());
        await f.Cart.Received(1).RemoveAsync(f.Account, f.LineId, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Webhook_WhenInstallmentsFirstPaymentSucceeds_ShouldConfirmAndStoreTokenOnly()
    {
        var f = new Fixture { TwoInstallments = true };
        f.Validate();
        var s = await f.Started("INSTALLMENTS");
        f.Event(s, "evt_2", ProviderEventTypes.PaymentSucceeded, token: "pm_abc12345");

        await f.Svc.HandleWebhookAsync("body", "sig");

        s.Status.Should().Be(PaymentStatus.Confirmed);
        s.PaymentMethodToken.Should().Be("pm_abc12345");
        var view = (await f.Svc.GetAsync(f.Account, s.Id)).Session!;
        view.PaymentMethodSaved.Should().BeTrue();
        JsonSerializer.Serialize(view).Should().NotContain("pm_abc12345");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("4242424242424242")]
    public async Task Webhook_WhenInstallmentsEventHasNoValidToken_ShouldNotConfirm(string? token)
    {
        var f = new Fixture { TwoInstallments = true };
        f.Validate();
        var s = await f.Started("INSTALLMENTS");
        f.Event(s, "evt_3", ProviderEventTypes.PaymentSucceeded, token);

        var r = await f.Svc.HandleWebhookAsync("body", "sig");

        r.Outcome.Should().Be(WebhookOutcome.Invalid);
        s.Status.Should().Be(PaymentStatus.Pending);
        s.PaymentMethodToken.Should().BeNull();
        await f.Receipts.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Webhook_WhenSameEventIsDeliveredTwice_ShouldApplyItOnce()
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Event(s, "evt_1", ProviderEventTypes.PaymentSucceeded);

        await f.Svc.HandleWebhookAsync("body", "sig");
        var second = await f.Svc.HandleWebhookAsync("body", "sig");

        second.Outcome.Should().Be(WebhookOutcome.Duplicate);
        await f.Receipts.Received(1).SendAsync(Arg.Any<ReceiptMessage>(), Arg.Any<CancellationToken>());
        await f.Gifts.Received(1).MarkPaidAsync(f.Account, f.LineId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Webhook_WhenReceiptFailedFirstTime_ShouldRetryItOnRedelivery()
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Receipts.SendAsync(Arg.Any<ReceiptMessage>(), Arg.Any<CancellationToken>()).Returns(false, true);
        f.Event(s, "evt_1", ProviderEventTypes.PaymentSucceeded);

        await f.Svc.HandleWebhookAsync("body", "sig");
        s.ReceiptSentUtc.Should().BeNull();
        await f.Svc.HandleWebhookAsync("body", "sig");

        s.ReceiptSentUtc.Should().Be(Now);
        s.Status.Should().Be(PaymentStatus.Confirmed);
    }

    [Fact]
    public async Task Webhook_WhenSignatureInvalid_ShouldChangeNothing()
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Provider.VerifyWebhook(Arg.Any<string>(), Arg.Any<string?>()).Returns((ProviderEvent?)null);

        var r = await f.Svc.HandleWebhookAsync("body", "bad");

        r.Outcome.Should().Be(WebhookOutcome.InvalidSignature);
        s.Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task Webhook_WhenSessionUnknown_ShouldBeIgnored()
    {
        var f = new Fixture();
        f.Provider.VerifyWebhook("body", "sig").Returns(new ProviderEvent("evt_x", ProviderEventTypes.PaymentSucceeded, "cs_unknown", null, null));

        var r = await f.Svc.HandleWebhookAsync("body", "sig");

        r.Outcome.Should().Be(WebhookOutcome.Ignored);
    }

    // ---- AC-070 ----
    [Theory]
    [InlineData(ProviderEventTypes.PaymentFailed, PaymentStatus.Failed)]
    [InlineData(ProviderEventTypes.SessionCancelled, PaymentStatus.Abandoned)]
    [InlineData(ProviderEventTypes.SessionExpired, PaymentStatus.Abandoned)]
    public async Task Webhook_WhenPaymentFailsOrIsAbandoned_ShouldFinalizeNoOrderAndReleaseHold(string type, string expected)
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Event(s, "evt_f", type, reason: "declined");

        await f.Svc.HandleWebhookAsync("body", "sig");

        s.Status.Should().Be(expected);
        s.OrderNumber.Should().BeNull();
        s.HoldReleasedUtc.Should().Be(Now);
        s.IsHeld.Should().BeFalse();
        var view = (await f.Svc.GetAsync(f.Account, s.Id)).Session!;
        view.Snapshot.Should().BeNull();
        view.HoldReleased.Should().BeTrue();
        await f.Receipts.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
        await f.Gifts.DidNotReceiveWithAnyArgs().MarkPaidAsync(default, default, default);
        await f.Cart.DidNotReceiveWithAnyArgs().RemoveAsync(default, default, default, default);
    }

    [Fact]
    public async Task Webhook_WhenSuccessArrivesAfterFailure_ShouldNotFinalizeAnOrder()
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Event(s, "evt_f", ProviderEventTypes.PaymentFailed);
        await f.Svc.HandleWebhookAsync("body", "sig");
        f.Event(s, "evt_late", ProviderEventTypes.PaymentSucceeded);

        var r = await f.Svc.HandleWebhookAsync("body", "sig");

        r.Outcome.Should().Be(WebhookOutcome.Ignored);
        s.Status.Should().Be(PaymentStatus.Failed);
    }

    // ---- AC-073 / AC-074 ----
    [Fact]
    public async Task Confirmed_ShouldStoreFullPackageSnapshotPerLine()
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Event(s, "evt_1", ProviderEventTypes.PaymentSucceeded);
        await f.Svc.HandleWebhookAsync("body", "sig");

        var snap = (await f.Svc.GetAsync(f.Account, s.Id)).Session!.Snapshot!;

        snap.ConfigVersion.Should().Be("pv_7");
        snap.Total.Minor.Should().Be(97425);
        var l = snap.Lines.Single();
        l.PackageName.Should().Be("Fall Cozy Home");
        l.PackageVersion.Should().Be(f.Package.Version);
        l.Tier.Should().Be("Signature");
        l.Parts.Should().BeEquivalentTo("INTERIOR", "EXTERIOR");
        l.Interior!.Should().BeEquivalentTo(new
        {
            DefaultRooms = 3, Rooms = 4, ExtraRooms = 1, RoomTypes = new[] { "Living room" },
            Base = new SnapshotMoney(80000), ExtraRoomPrice = new SnapshotMoney(10000),
        }, o => o.ExcludingMissingMembers());
        l.Interior!.Items.Should().ContainSingle().Which.Should().Be(new SnapshotItem("Living room", "Mantel garland", "WR-1", 2, "Premium faux"));
        l.Exterior!.Items.Should().ContainSingle().Which.Qty.Should().Be(1);
        l.AddOns.Should().ContainSingle().Which.Should().Be(new SnapshotAddOn("Extra wreath", 2, new SnapshotMoney(5000), new SnapshotMoney(10000)));
        l.Discounts.Should().ContainSingle().Which.Amount.Minor.Should().Be(10000);
        l.Tax.Amount.Minor.Should().Be(7425);
        l.Price.Minor.Should().Be(100000);
        l.Total.Minor.Should().Be(97425);
    }

    [Fact]
    public async Task Confirmed_WhenAdminLaterEditsOrRetiresThePackage_ShouldKeepOriginalSnapshot()
    {
        var f = new Fixture();
        var s = await f.Started();
        f.Event(s, "evt_1", ProviderEventTypes.PaymentSucceeded);
        await f.Svc.HandleWebhookAsync("body", "sig");
        var before = (await f.Svc.GetAsync(f.Account, s.Id)).Session!;

        f.Package.UpdateBasics("Renamed Package", "Fall", 4, 6, Guid.NewGuid(), "x", null, null);
        f.Package.ReplacePart(PackagePartKind.Interior, [new(f.Living, false, null, [new(f.Wreath, [new TierContentDraft(f.Tier, 9, "Cheaper")])])]);
        f.Package.SetPrices([new PriceDraft(PackagePartKind.Interior, f.Tier, 1, 1, Now.AddDays(-1))], Now);
        var after = (await f.Svc.GetAsync(f.Account, s.Id)).Session!;

        after.Snapshot.Should().BeEquivalentTo(before.Snapshot);
        after.Snapshot!.Lines.Single().PackageName.Should().Be("Fall Cozy Home");
        after.Snapshot.Lines.Single().Interior!.Items.Single().Qty.Should().Be(2);
        after.BookingSummary.Should().BeEquivalentTo(before.BookingSummary);
    }

    [Fact]
    public async Task Get_WhenSessionBelongsToAnotherAccount_ShouldBeNotFound()
    {
        var f = new Fixture();
        var s = await f.Started();

        var r = await f.Svc.GetAsync(Guid.NewGuid(), s.Id);

        r.Outcome.Should().Be(PaymentOutcome.NotFound);
    }

    // ---- AC-071 ----
    [Theory]
    [InlineData("pm_abc12345", true)]
    [InlineData("4242424242424242", false)]
    [InlineData("pm_4242 4242 4242 4242", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidToken_ShouldAcceptOnlyProviderTokens(string? token, bool expected) =>
        PaymentSession.IsValidToken(token).Should().Be(expected);
}
