using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminPricing;
using Spark.Application.Cart;
using Spark.Application.Gifts;
using Spark.Application.Locations;
using Spark.Application.Pricing;
using Spark.Domain.Gifts;
using Spark.Domain.Locations;

namespace Spark.Application.Tests.Gifts;

public class GiftServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 1);

    private sealed class FakeGifts : IGiftRepository
    {
        public List<Gift> Items { get; } = [];
        public Task AddAsync(Gift gift, CancellationToken ct = default) { Items.Add(gift); return Task.CompletedTask; }
        public Task<Gift?> FindByCartLineAsync(Guid accountId, Guid cartLineId, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(g => g.AccountId == accountId && g.CartLineId == cartLineId));
        public Task<IReadOnlyList<Gift>> ListScheduledAsync(DateOnly onOrBefore, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Gift>>(Items.Where(g => g.Status == GiftStatus.Scheduled && g.SendDate <= onOrBefore).ToList());
        public Task SaveAsync(Gift gift, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Package { get; } = Guid.NewGuid();
        public Guid Tier { get; } = Guid.NewGuid();
        public Guid Living { get; } = Guid.NewGuid();
        public FakeGifts Gifts { get; } = new();
        public ICartService Cart { get; } = Substitute.For<ICartService>();
        public IPricingConfigService Pricing { get; } = Substitute.For<IPricingConfigService>();
        public ILocationService Locations { get; } = Substitute.For<ILocationService>();
        public IGiftNotifier Notifier { get; } = Substitute.For<IGiftNotifier>();
        public TimeProvider Time { get; } = Substitute.For<TimeProvider>();
        public GiftService Svc { get; }
        public Guid LineId { get; } = Guid.NewGuid();

        public Fixture(string terms = "Gift terms from admin.")
        {
            Time.GetUtcNow().Returns(Now);
            Pricing.GetAsync(Arg.Any<DateOnly?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(new PricingConfigView(
                new PricingConfigSnapshot(3, null, terms, 20m, new Dictionary<Guid, long>(), new Dictionary<string, long>(),
                    new Dictionary<Guid, bool>(), new Dictionary<string, decimal>(), null), [])));
            Locations.ListAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Location>>(
                [Location.Create("Plano", "America/Chicago", ["75074", "75075"], 4)]));
            Cart.AddAsync(Account, Arg.Any<CartLineSpec?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(c => Task.FromResult(CartOk(c.Arg<CartLineSpec?>())));
            Notifier.SendAsync(Arg.Any<Gift>(), Arg.Any<CancellationToken>()).Returns(true);
            Svc = new GiftService(Gifts, Cart, Pricing, Locations, Notifier, Time);
        }

        public CartResult CartOk(CartLineSpec? s)
        {
            var line = new CartLineView(LineId, s!.PackageId!.Value, "Fall Cozy Home", "Fall", 2026, s.Scope!, ["INTERIOR", "EXTERIOR"], s.TierId, "SIGNATURE", s.Rooms,
                (s.RoomTypes ?? []).Select(id => new CartNamed(id, "Living room")).ToList(), [], [], null, null, s.RecipientName, 99000, true, null, null, null);
            return new CartResult(CartOutcome.Ok, new CartView("home", [new CartGroupView("recipient:x", "RECIPIENT", "Gift for: x", 99000, [line])],
                1, 0, 99000, [], 0, 20m, 0, false, 99000), LineId);
        }

        public GiftSpec Spec(string? email = "sam@example.com", DateOnly? send = null, bool? terms = true, string? message = "Enjoy!") => new(
            new CartLineSpec(Package, "BOTH", Tier, 3, [Living, Living, Living], [], [], null, null),
            email, "Sam Park", message, send ?? Today.AddDays(10), terms);
    }

    // ---- AC-062 ----
    [Fact]
    public async Task Create_WhenValid_ShouldStoreGiftWithPackageSelectionAndPutItInTheCart()
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(f.Account, f.Spec());

        r.Outcome.Should().Be(GiftOutcome.Ok);
        var g = f.Gifts.Items.Should().ContainSingle().Subject;
        g.AccountId.Should().Be(f.Account);
        g.PackageId.Should().Be(f.Package);
        g.Scope.Should().Be("BOTH");
        g.TierId.Should().Be(f.Tier);
        g.Rooms.Should().Be(3);
        g.RoomTypes.Should().HaveCount(3);
        g.RecipientEmail.Should().Be("sam@example.com");
        g.Message.Should().Be("Enjoy!");
        g.SendDate.Should().Be(Today.AddDays(10));
        g.CartLineId.Should().Be(f.LineId);
        g.Status.Should().Be(GiftStatus.PendingPayment);
        g.Token.Should().NotBeNullOrWhiteSpace();
        await f.Cart.Received(1).AddAsync(f.Account, Arg.Is<CartLineSpec?>(s => s!.HomeId == null && s.RecipientName == "Sam Park"), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_WhenSendDateIsToday_ShouldBeAccepted()
    {
        var f = new Fixture();
        (await f.Svc.CreateAsync(f.Account, f.Spec(send: Today))).Outcome.Should().Be(GiftOutcome.Ok);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    public async Task Create_WhenRecipientEmailInvalid_ShouldBeInvalidAndNotStored(string? email)
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(f.Account, f.Spec(email));

        r.Outcome.Should().Be(GiftOutcome.Invalid);
        r.Errors.Should().ContainKey("recipientEmail");
        f.Gifts.Items.Should().BeEmpty();
        await f.Cart.DidNotReceiveWithAnyArgs().AddAsync(default, default, default, default);
    }

    [Fact]
    public async Task Create_WhenSendDateMissingPastOrTooFar_ShouldBeInvalid()
    {
        var f = new Fixture();
        var none = f.Spec() with { SendDate = null };

        (await f.Svc.CreateAsync(f.Account, none)).Errors.Should().ContainKey("sendDate");
        (await f.Svc.CreateAsync(f.Account, f.Spec(send: Today.AddDays(-1)))).Errors.Should().ContainKey("sendDate");
        (await f.Svc.CreateAsync(f.Account, f.Spec(send: Today.AddDays(366)))).Errors.Should().ContainKey("sendDate");
        f.Gifts.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WhenMessageTooLong_ShouldBeInvalid()
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(f.Account, f.Spec(message: new string('x', 501)));

        r.Errors.Should().ContainKey("message");
    }

    [Fact]
    public async Task Create_WhenCartRejectsSelection_ShouldPassTheRejectionThroughAndStoreNothing()
    {
        var f = new Fixture();
        f.Cart.AddAsync(f.Account, Arg.Any<CartLineSpec?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new CartResult(CartOutcome.Rejected, Code: "PACKAGE_OUT_OF_WINDOW", Message: "Booking closed."));

        var r = await f.Svc.CreateAsync(f.Account, f.Spec());

        r.Outcome.Should().Be(GiftOutcome.Rejected);
        r.Code.Should().Be("PACKAGE_OUT_OF_WINDOW");
        f.Gifts.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WhenCartFindsFieldErrors_ShouldBeInvalid()
    {
        var f = new Fixture();
        f.Cart.AddAsync(f.Account, Arg.Any<CartLineSpec?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new CartResult(CartOutcome.Invalid, Errors: new Dictionary<string, string> { ["rooms"] = "Bad rooms." }));

        var r = await f.Svc.CreateAsync(f.Account, f.Spec());

        r.Outcome.Should().Be(GiftOutcome.Invalid);
        r.Errors.Should().ContainKey("rooms");
    }

    [Fact]
    public async Task Create_WhenNoSelectionOrBody_ShouldBeInvalid()
    {
        var f = new Fixture();

        (await f.Svc.CreateAsync(f.Account, null)).Outcome.Should().Be(GiftOutcome.Invalid);
        (await f.Svc.CreateAsync(f.Account, f.Spec() with { Selection = null })).Errors.Should().ContainKey("packageId");
    }

    [Fact]
    public async Task Create_WhenStoringFails_ShouldRemoveTheCartLine()
    {
        var f = new Fixture();
        var repo = Substitute.For<IGiftRepository>();
        repo.AddAsync(Arg.Any<Gift>(), Arg.Any<CancellationToken>()).Returns<Task>(_ => throw new InvalidOperationException("db down"));
        var svc = new GiftService(repo, f.Cart, f.Pricing, f.Locations, f.Notifier, f.Time);

        var act = () => svc.CreateAsync(f.Account, f.Spec());

        await act.Should().ThrowAsync<InvalidOperationException>();
        await f.Cart.Received(1).RemoveAsync(f.Account, f.LineId, null, Arg.Any<CancellationToken>());
    }

    // ---- AC-063 ----
    [Fact]
    public async Task Create_WhenTermsNotAccepted_ShouldBeInvalidAndNotStored()
    {
        var f = new Fixture();

        (await f.Svc.CreateAsync(f.Account, f.Spec(terms: false))).Errors.Should().ContainKey("termsAccepted");
        (await f.Svc.CreateAsync(f.Account, f.Spec(terms: null))).Errors.Should().ContainKey("termsAccepted");
        f.Gifts.Items.Should().BeEmpty();
        await f.Cart.DidNotReceiveWithAnyArgs().AddAsync(default, default, default, default);
    }

    [Fact]
    public async Task Create_WhenTermsAccepted_ShouldRecordTheVersionAndTime()
    {
        var f = new Fixture();

        await f.Svc.CreateAsync(f.Account, f.Spec());

        var g = f.Gifts.Items.Single();
        g.TermsAccepted.Should().BeTrue();
        g.TermsVersion.Should().Be(3);
        g.TermsAcceptedUtc.Should().Be(Now);
    }

    [Fact]
    public async Task GetTerms_ShouldShowNonRefundableTermAdminTermsAndServiceAreaRestrictions()
    {
        var f = new Fixture();

        var t = await f.Svc.GetTermsAsync();

        t.NonRefundable.Should().Contain("non-refundable once sent");
        t.Terms.Should().Be("Gift terms from admin.");
        t.Version.Should().Be(3);
        t.Restrictions.Should().Contain(r => r.Contains("service area"));
        t.Restrictions.Should().Contain(r => r.Contains("Plano"));
        t.ServiceAreas.Should().ContainSingle().Which.PostalCodes.Should().Contain("75074");
        t.EarliestSendDate.Should().Be(Today);
    }

    // ---- send on the send date (AC-062) ----
    [Fact]
    public async Task SendDue_ShouldSendOnlyPaidGiftsWhoseSendDateHasCome()
    {
        var f = new Fixture();
        await f.Svc.CreateAsync(f.Account, f.Spec(send: Today));
        var dueLine = f.LineId;
        var unpaid = f.Gifts.Items.Single();
        // A second, paid gift with a future date.
        var future = Gift.Create(f.Account, Guid.NewGuid(), "x@example.com", null, null, Today.AddDays(5), f.Package, "P", "Fall", 2026, "BOTH", null, null, [], [], [], 1, Now);
        future.MarkPaid(Now);
        f.Gifts.Items.Add(future);

        (await f.Svc.SendDueAsync()).Should().Be(0);   // due gift is still unpaid
        (await f.Svc.MarkPaidAsync(f.Account, dueLine)).Should().BeTrue();
        (await f.Svc.SendDueAsync()).Should().Be(1);

        unpaid.Status.Should().Be(GiftStatus.Sent);
        unpaid.SentUtc.Should().Be(Now);
        future.Status.Should().Be(GiftStatus.Scheduled);
        await f.Notifier.Received(1).SendAsync(unpaid, Arg.Any<CancellationToken>());
        (await f.Svc.SendDueAsync()).Should().Be(0);   // not sent twice
    }

    [Fact]
    public async Task SendDue_WhenDeliveryFails_ShouldKeepTheGiftScheduledForTheNextRun()
    {
        var f = new Fixture();
        await f.Svc.CreateAsync(f.Account, f.Spec(send: Today));
        await f.Svc.MarkPaidAsync(f.Account, f.LineId);
        f.Notifier.SendAsync(Arg.Any<Gift>(), Arg.Any<CancellationToken>()).Returns(false);

        (await f.Svc.SendDueAsync()).Should().Be(0);

        f.Gifts.Items.Single().Status.Should().Be(GiftStatus.Scheduled);
    }

    [Fact]
    public async Task MarkPaid_WhenLineIsNotAGift_ShouldReturnFalse()
    {
        var f = new Fixture();
        (await f.Svc.MarkPaidAsync(f.Account, Guid.NewGuid())).Should().BeFalse();
    }
}
