using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminCatalog;
using Spark.Application.Assistant;
using Spark.Application.Cart;
using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Packages;
using Spark.Application.Pricing;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Assistant;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Pricing;

namespace Spark.Application.Tests.Assistant;

public class AssistantChatServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeRepo : IAssistantChatRepository
    {
        public List<AssistantSession> Sessions { get; } = [];
        public List<AssistantMessage> Messages { get; } = [];
        public Task AddSessionAsync(AssistantSession session, CancellationToken ct = default) { Sessions.Add(session); return Task.CompletedTask; }
        public Task<AssistantSession?> FindSessionAsync(Guid accountId, Guid sessionId, CancellationToken ct = default) =>
            Task.FromResult(Sessions.FirstOrDefault(s => s.Id == sessionId && s.AccountId == accountId));
        public Task SaveTurnAsync(AssistantSession session, IReadOnlyList<AssistantMessage> messages, CancellationToken ct = default) { Messages.AddRange(messages); return Task.CompletedTask; }
        public Task<IReadOnlyList<AssistantMessage>> ListMessagesAsync(Guid sessionId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantMessage>>(Messages.Where(m => m.SessionId == sessionId).ToList());
    }

    private sealed class ScriptedModel : IChatModel
    {
        public Func<ChatModelInput, IAssistantTools, ChatModelReply> Script { get; set; } = (_, _) => new ChatModelReply("Hello.");
        public List<ChatModelInput> Inputs { get; } = [];
        public Task<ChatModelReply> RespondAsync(ChatModelInput input, IAssistantTools tools, CancellationToken ct = default)
        {
            Inputs.Add(input);
            return Task.FromResult(Script(input, tools));
        }
    }

    /// <summary>The pricing engine stand-in: records the lines it is asked to price and answers with a fixed subtotal.</summary>
    private sealed class FakeQuotes : IQuoteCalculatorService
    {
        public long Subtotal { get; set; } = 99000;
        public List<QuoteLineRequest> Requests { get; } = [];
        public Task<QuoteResult> QuoteAsync(Guid accountId, QuoteRequest? request, CancellationToken ct = default)
        {
            var r = request!.Lines![0];
            Requests.Add(r);
            var interior = r.Scope == "EXTERIOR" ? null : new QuoteInterior(56000, r.Rooms ?? 3, 3, 0, 13000, 0, 56000);
            var line = new QuoteLine("L1", r.PackageId!.Value, "Fall Cozy Home", r.TierId ?? Guid.Empty, "SIGNATURE", interior, null, [], Subtotal);
            return Task.FromResult(new QuoteResult(QuoteOutcome.Ok, Lines: [line]));
        }
        public Task<QuoteResult?> GetAsync(Guid accountId, string? quoteId, CancellationToken ct = default) => Task.FromResult<QuoteResult?>(null);
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Home { get; } = Guid.NewGuid();
        public Guid Tier { get; } = Guid.NewGuid();
        public Guid Living { get; } = Guid.NewGuid();
        public FakeRepo Repo { get; } = new();
        public ScriptedModel Model { get; } = new();
        public FakeQuotes Quotes { get; } = new();
        public ICartService Cart { get; } = Substitute.For<ICartService>();
        public ICustomerProfileService Profiles { get; } = Substitute.For<ICustomerProfileService>();
        public List<HomeDto> Homes { get; } = [];
        public Package Package { get; }
        public AssistantChatService Svc { get; }
        public Guid LineId { get; } = Guid.NewGuid();
        public CartLineView? CartLine { get; set; }

        public Fixture()
        {
            var fall = Season.Create("Fall", 2026, new(2026, 8, 1), new(2026, 11, 1), new(2026, 9, 1), new(2026, 11, 15));
            Package = Package.Create("Fall Cozy Home", "Fall", 3, 5, fall.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
            Package.ReplacePart(PackagePartKind.Interior, [new(Living, false, null, []), new(Guid.NewGuid(), false, null, []), new(Guid.NewGuid(), false, null, [])]);
            Package.ReplacePart(PackagePartKind.Exterior, [new(Guid.NewGuid(), false, null, [])]);
            var past = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            Package.SetPrices([new(PackagePartKind.Interior, Tier, 56000, 13000, past), new(PackagePartKind.Exterior, Tier, 43000, null, past)], past);
            Package.Publish();
            Homes.Add(new HomeDto(Home, "Maple Lane", "1 Main", "Plano", "TX", "75074", "US", "single-family", 2000, null, false, null));

            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            var seasonRepo = Substitute.For<ISeasonRepository>();
            seasonRepo.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Season>>([fall]));
            var pkgs = Substitute.For<IPackageRepository>();
            pkgs.FindAsync(Package.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Package?>(Package));
            pkgs.ListPublishedAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Package>>([Package]));
            var rules = Substitute.For<IDiscountRuleRepository>();
            rules.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DiscountRule>>([]));
            rules.PriorOrderCountAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(0));
            var tiers = Substitute.For<ITierRepository>();
            tiers.ListTiersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>([]));
            tiers.ListRoomTypesAsync(Arg.Any<AreaKind>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([]));
            tiers.AddOnsAllowedForPackageAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<AddOn>>([]));
            var items = Substitute.For<ICatalogItemRepository>();
            Profiles.ListHomesAsync(Account, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<HomeDto>>(Homes.ToList()));

            Cart.AddAsync(Arg.Any<Guid>(), Arg.Any<CartLineSpec?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult(new CartResult(CartOutcome.Ok, EmptyCart(), LineId)));
            Cart.UpdateAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CartLineSpec?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult(new CartResult(CartOutcome.Ok, EmptyCart(), LineId)));
            Cart.GetAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult(new CartResult(CartOutcome.Ok, CartWithLine())));

            Svc = new AssistantChatService(Repo, Model, Cart, Profiles, new SeasonService(seasonRepo, time), pkgs, Quotes, rules, tiers, items, time);
        }

        private static CartView EmptyCart() => new("home", [], 0, 0, 0, [], 0, 30m, 0, false, 0);

        private CartView CartWithLine()
        {
            var l = CartLine ?? new CartLineView(LineId, Package.Id, Package.Name, "Fall", 2026, "BOTH", ["INTERIOR", "EXTERIOR"], Tier, "SIGNATURE", 3,
                [new CartNamed(Living, "Living room"), new CartNamed(Living, "Living room"), new CartNamed(Living, "Living room")], [], [], Home, "Maple Lane", null,
                99000, true, null, null, null);
            return new CartView("home", [new CartGroupView($"home:{Home}", "HOME", "For: Maple Lane", 99000, [l])], 1, 0, 99000, [], 0, 30m, 0, false, 99000);
        }

        public async Task<Guid> Start() => (await Svc.StartAsync(Account)).SessionId!.Value;

        public AssistantSuggestion Selection(string scope = "BOTH", int? rooms = 3, long price = 1) => new(
            Package.Id, Package.Name, "Fall", scope, Tier, "SIGNATURE", rooms, [Living, Living, Living], [], price, []);
    }

    [Fact]
    public async Task Start_ShouldOpenASessionWithTheGreeting()
    {
        var f = new Fixture();

        var res = await f.Svc.StartAsync(f.Account);

        res.Outcome.Should().Be(AssistantOutcome.Ok);
        res.Greeting.Should().Be(AssistantChatService.Greeting);
        f.Repo.Sessions.Should().ContainSingle(s => s.AccountId == f.Account);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Send_WhenTextIsEmpty_ShouldReturnInvalid(string? text)
    {
        var f = new Fixture();
        var id = await f.Start();

        var res = await f.Svc.SendAsync(f.Account, id, text);

        res.Outcome.Should().Be(AssistantOutcome.Invalid);
        res.Errors.Should().ContainKey("text");
        f.Model.Inputs.Should().BeEmpty();
    }

    [Fact]
    public async Task Send_WhenSessionBelongsToAnotherAccount_ShouldReturnNotFound()
    {
        var f = new Fixture();
        var id = await f.Start();

        var res = await f.Svc.SendAsync(Guid.NewGuid(), id, "hello");

        res.Outcome.Should().Be(AssistantOutcome.NotFound);
    }

    // AC-080, AC-081
    [Fact]
    public async Task Send_WhenModelSuggests_ShouldNotChangeTheCart_AndRememberTheSuggestion()
    {
        var f = new Fixture();
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Try Fall Cozy Home.", f.Selection());

        var res = await f.Svc.SendAsync(f.Account, id, "Fall, 3 bedrooms, around $1,000");

        res.Reply!.Suggestion.Should().NotBeNull();
        res.Reply.CartChanged.Should().BeFalse();
        await f.Cart.DidNotReceiveWithAnyArgs().AddAsync(default, default, default, default);
        await f.Cart.DidNotReceiveWithAnyArgs().UpdateAsync(default, default, default, default, default);
        f.Repo.Sessions[0].PendingSuggestionJson.Should().NotBeNull();
        f.Repo.Messages.Should().HaveCount(2);
    }

    // AC-081, AC-082
    [Fact]
    public async Task Send_WhenModelDirectsAdd_ShouldPriceWithTheEngineAndAddThroughTheCartForTheHome()
    {
        var f = new Fixture();
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Adding it.", null, new AssistantAction(AssistantActionKind.AddToCart, f.Selection(price: 1)));

        var res = await f.Svc.SendAsync(f.Account, id, "add it to my cart");

        res.Reply!.CartChanged.Should().BeTrue();
        res.Reply.LineId.Should().Be(f.LineId);
        res.Reply.CheckoutPath.Should().Be("/checkout");
        res.Reply.Text.Should().Contain("$990").And.NotContain("$0.01");
        f.Quotes.Requests.Should().NotBeEmpty();
        await f.Cart.Received(1).AddAsync(f.Account,
            Arg.Is<CartLineSpec>(s => s.HomeId == f.Home && s.PackageId == f.Package.Id && s.Scope == "BOTH" && s.Rooms == 3 && s.RoomTypes!.Count == 3),
            Arg.Any<string?>(), Arg.Any<CancellationToken>());
        f.Repo.Sessions[0].CartLineId.Should().Be(f.LineId);
        f.Repo.Sessions[0].PendingSuggestionJson.Should().BeNull();
    }

    // AC-082
    [Fact]
    public async Task Send_WhenModelProposesAnInventedPrice_ShouldUseTheEnginePriceAndCompleteRoomTypes()
    {
        var f = new Fixture();
        var id = await f.Start();
        f.Quotes.Subtotal = 123400;
        var odd = f.Selection(rooms: 4) with { RoomTypeIds = [] };
        f.Model.Script = (_, _) => new ChatModelReply("Adding it.", null, new AssistantAction(AssistantActionKind.AddToCart, odd));

        var res = await f.Svc.SendAsync(f.Account, id, "add it");

        res.Reply!.Text.Should().Contain("$1,234");
        f.Quotes.Requests[0].Rooms.Should().Be(4);
        f.Quotes.Requests[0].RoomTypes.Should().HaveCount(4);
    }

    [Fact]
    public async Task Send_WhenSeveralHomesAndNoneNamed_ShouldAskWhichHomeAndNotAdd()
    {
        var f = new Fixture();
        f.Homes.Add(new HomeDto(Guid.NewGuid(), "Lake House", "2 Lake", "Plano", "TX", "75074", "US", "single-family", 2000, null, false, null));
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Adding it.", null, new AssistantAction(AssistantActionKind.AddToCart, f.Selection()));

        var res = await f.Svc.SendAsync(f.Account, id, "add it");

        res.Reply!.CartChanged.Should().BeFalse();
        res.Reply.Text.Should().Contain("Which home").And.Contain("Lake House");
        await f.Cart.DidNotReceiveWithAnyArgs().AddAsync(default, default, default, default);
    }

    [Fact]
    public async Task Send_WhenSeveralHomesAndOneNamed_ShouldAddForThatHome()
    {
        var f = new Fixture();
        var lake = Guid.NewGuid();
        f.Homes.Add(new HomeDto(lake, "Lake House", "2 Lake", "Plano", "TX", "75074", "US", "single-family", 2000, null, false, null));
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Adding it.", null, new AssistantAction(AssistantActionKind.AddToCart, f.Selection()));

        await f.Svc.SendAsync(f.Account, id, "add it for the Lake House");

        await f.Cart.Received(1).AddAsync(f.Account, Arg.Is<CartLineSpec>(s => s.HomeId == lake), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Send_WhenCustomerHasNoHome_ShouldAskToAddOneAndNotAdd()
    {
        var f = new Fixture();
        f.Homes.Clear();
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Adding it.", null, new AssistantAction(AssistantActionKind.AddToCart, f.Selection()));

        var res = await f.Svc.SendAsync(f.Account, id, "add it");

        res.Reply!.CartChanged.Should().BeFalse();
        res.Reply.Text.Should().Contain("Add a home");
        await f.Cart.DidNotReceiveWithAnyArgs().AddAsync(default, default, default, default);
    }

    [Fact]
    public async Task Send_WhenCartRejectsTheLine_ShouldSayWhyAndLeaveTheCartAlone()
    {
        var f = new Fixture();
        f.Cart.AddAsync(Arg.Any<Guid>(), Arg.Any<CartLineSpec?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new CartResult(CartOutcome.Rejected, Code: "PACKAGE_OUT_OF_WINDOW", Message: "Booking is closed.")));
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Adding it.", null, new AssistantAction(AssistantActionKind.AddToCart, f.Selection()));

        var res = await f.Svc.SendAsync(f.Account, id, "add it");

        res.Reply!.CartChanged.Should().BeFalse();
        res.Reply.Text.Should().Contain("Booking is closed.").And.Contain("unchanged");
        f.Repo.Sessions[0].CartLineId.Should().BeNull();
    }

    // AC-081
    [Fact]
    public async Task Send_WhenModelDirectsAnEditAfterAnAdd_ShouldUpdateTheSameLineKeepingItsHome()
    {
        var f = new Fixture();
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Adding it.", null, new AssistantAction(AssistantActionKind.AddToCart, f.Selection()));
        await f.Svc.SendAsync(f.Account, id, "add it");
        f.Model.Script = (_, _) => new ChatModelReply("Changing it.", null, new AssistantAction(AssistantActionKind.EditCartLine, f.Selection(rooms: 4)));

        var res = await f.Svc.SendAsync(f.Account, id, "make it 4 rooms");

        res.Reply!.CartChanged.Should().BeTrue();
        f.Model.Inputs[^1].InCart.Should().NotBeNull();
        f.Model.Inputs[^1].InCart!.Rooms.Should().Be(3);
        await f.Cart.Received(1).UpdateAsync(f.Account, f.LineId,
            Arg.Is<CartLineSpec>(s => s.Rooms == 4 && s.HomeId == f.Home), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Send_WhenEditIsDirectedButNothingWasAdded_ShouldNotChangeTheCart()
    {
        var f = new Fixture();
        var id = await f.Start();
        f.Model.Script = (_, _) => new ChatModelReply("Changing it.", null, new AssistantAction(AssistantActionKind.EditCartLine, f.Selection(rooms: 4)));

        var res = await f.Svc.SendAsync(f.Account, id, "make it 4 rooms");

        res.Reply!.CartChanged.Should().BeFalse();
        await f.Cart.DidNotReceiveWithAnyArgs().UpdateAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task Send_WhenModelFails_ShouldReturnUnavailableAndStoreNothing()
    {
        var f = new Fixture();
        var id = await f.Start();
        f.Model.Script = (_, _) => throw new InvalidOperationException("model down");

        var res = await f.Svc.SendAsync(f.Account, id, "hello");

        res.Outcome.Should().Be(AssistantOutcome.Unavailable);
        f.Repo.Messages.Should().BeEmpty();
    }

    // AC-084
    [Fact]
    public async Task Send_WhenCustomerTypesACardNumber_ShouldRedactItBeforeTheModelAndInTheTranscript()
    {
        var f = new Fixture();
        var id = await f.Start();

        await f.Svc.SendAsync(f.Account, id, "my card is 4111 1111 1111 1111 please");

        f.Model.Inputs[0].Text.Should().NotContain("4111").And.Contain("[card number removed]");
        f.Repo.Messages.Should().OnlyContain(m => !m.Text.Contains("4111"));
    }
}

public class RuleBasedChatModelTests
{
    private static readonly Guid Essential = Guid.NewGuid();
    private static readonly Guid Signature = Guid.NewGuid();
    private static readonly Guid Premium = Guid.NewGuid();
    private static readonly Guid Wreath = Guid.NewGuid();
    private static readonly Guid PackageA = Guid.NewGuid();
    private static readonly Guid PackageB = Guid.NewGuid();

    private sealed class FakeTools : IAssistantTools
    {
        public List<AssistantSuggestion> Hits { get; } = [];
        public List<string> Offers { get; } = [];
        public AssistantQuery? LastQuery { get; private set; }

        public Task<IReadOnlyList<AssistantSuggestion>> SearchPackagesAsync(AssistantQuery query, CancellationToken ct = default)
        {
            LastQuery = query;
            return Task.FromResult<IReadOnlyList<AssistantSuggestion>>(Hits.OrderBy(h => h.PriceMinor).ToList());
        }

        public Task<AssistantSuggestion?> GetPackageAsync(Guid packageId, CancellationToken ct = default) =>
            Task.FromResult(Hits.FirstOrDefault(h => h.PackageId == packageId));

        public Task<AssistantPriced> PriceSelectionAsync(AssistantSuggestion s, CancellationToken ct = default)
        {
            var tierName = s.TierId == Premium ? "PREMIUM" : s.TierId == Essential ? "ESSENTIAL" : "SIGNATURE";
            var price = 90000 + (s.TierId == Premium ? 30000 : 0) + (s.Rooms ?? 0) * 1000 + s.AddOns.Sum(a => a.Qty * 2500);
            return Task.FromResult(new AssistantPriced(true, s with { Tier = tierName, PriceMinor = price }, null, null));
        }

        public Task<IReadOnlyList<AssistantNamed>> TiersAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantNamed>>([new(Essential, "Essential"), new(Signature, "Signature"), new(Premium, "Premium")]);

        public Task<IReadOnlyList<AssistantNamed>> AddOnsAsync(Guid packageId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantNamed>>([new(Wreath, "Extra wreath")]);

        public Task<IReadOnlyList<string>> OffersAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>(Offers);
    }

    private static AssistantSuggestion Hit(Guid id, string name, long price, int rooms = 3) =>
        new(id, name, "Fall", "BOTH", Signature, "SIGNATURE", rooms, [], [], price, ["Interior: 3 rooms included (Living room); items: 2 x Wreath", "Exterior: base areas (Porch)"]);

    private static FakeTools Tools()
    {
        var t = new FakeTools();
        t.Hits.Add(Hit(PackageA, "Fall Starter", 70000));
        t.Hits.Add(Hit(PackageB, "Fall Cozy Home", 99000));
        t.Offers.Add("Welcome: 10% off your first order");
        return t;
    }

    private static readonly RuleBasedChatModel Sut = new();

    // AC-080
    [Fact]
    public async Task Respond_WhenCustomerDescribesWants_ShouldRecommendFromTheCatalogWithContentsPriceAndOffers()
    {
        var tools = Tools();

        var r = await Sut.RespondAsync(new ChatModelInput("Fall, 3 bedrooms, front porch, around $1,000.", null, null), tools);

        tools.LastQuery!.Collection.Should().Be("Fall");
        tools.LastQuery.Scope.Should().Be("BOTH");
        tools.LastQuery.Rooms.Should().Be(3);
        tools.LastQuery.BudgetMinor.Should().Be(100000);
        r.Suggestion!.PackageName.Should().Be("Fall Cozy Home");
        r.Text.Should().Contain("$990").And.Contain("Interior: 3 rooms included").And.Contain("Welcome: 10% off your first order").And.Contain("Fall Starter ($700)");
        r.Action.Should().BeNull();
    }

    [Fact]
    public async Task Respond_WhenNothingIsInBudget_ShouldSayTheClosestOption()
    {
        var tools = Tools();

        var r = await Sut.RespondAsync(new ChatModelInput("Fall exterior and interior under $300", null, null), tools);

        r.Text.Should().Contain("Nothing fits $300").And.Contain("Fall Starter");
        r.Action.Should().BeNull();
    }

    [Fact]
    public async Task Respond_WhenNoPackageFits_ShouldSayNoneAndNeverInventOne()
    {
        var r = await Sut.RespondAsync(new ChatModelInput("Summer please", null, null), new FakeTools());

        r.Suggestion.Should().BeNull();
        r.Text.Should().Contain("could not find");
    }

    [Theory]
    [InlineData("Interior only for Spring", "INTERIOR")]
    [InlineData("just the porch, exterior only", "EXTERIOR")]
    public async Task Respond_WhenCustomerNamesOnePart_ShouldSearchThatPart(string text, string scope)
    {
        var tools = Tools();

        await Sut.RespondAsync(new ChatModelInput(text, null, null), tools);

        tools.LastQuery!.Scope.Should().Be(scope);
    }

    // AC-081
    [Fact]
    public async Task Respond_WhenCustomerSaysAddItAndASuggestionIsPending_ShouldDirectAnAdd()
    {
        var r = await Sut.RespondAsync(new ChatModelInput("Yes, add it to my cart", Hit(PackageB, "Fall Cozy Home", 99000), null), Tools());

        r.Action!.Kind.Should().Be(AssistantActionKind.AddToCart);
        r.Action.Selection.PackageId.Should().Be(PackageB);
    }

    [Fact]
    public async Task Respond_WhenCustomerSaysAddItButNothingWasSuggested_ShouldNotDirectAnything()
    {
        var r = await Sut.RespondAsync(new ChatModelInput("add it to my cart", null, null), Tools());

        r.Action.Should().BeNull();
        r.Text.Should().Contain("do not have a suggestion");
    }

    [Fact]
    public async Task Respond_WhenCustomerChangesTheTierOfAPendingSuggestion_ShouldRepriceWithoutTouchingTheCart()
    {
        var r = await Sut.RespondAsync(new ChatModelInput("make it Premium", Hit(PackageB, "Fall Cozy Home", 99000), null), Tools());

        r.Action.Should().BeNull();
        r.Suggestion!.TierId.Should().Be(Premium);
        r.Suggestion.PriceMinor.Should().Be(123000);
    }

    [Fact]
    public async Task Respond_WhenCustomerChangesRoomsAndAddOnsOfTheCartLine_ShouldDirectAnEdit()
    {
        var inCart = Hit(PackageB, "Fall Cozy Home", 99000);

        var r = await Sut.RespondAsync(new ChatModelInput("Change it to 4 rooms and add 2 extra wreaths", null, inCart), Tools());

        r.Action!.Kind.Should().Be(AssistantActionKind.EditCartLine);
        r.Action.Selection.Rooms.Should().Be(4);
        r.Action.Selection.AddOns.Should().ContainSingle(a => a.AddOnId == Wreath && a.Qty == 2);
    }

    [Fact]
    public async Task Respond_WhenCustomerDropsAnAddOnFromTheCartLine_ShouldDirectAnEditWithoutIt()
    {
        var inCart = Hit(PackageB, "Fall Cozy Home", 99000) with { AddOns = [new AssistantAddOn(Wreath, "Extra wreath", 2)] };

        var r = await Sut.RespondAsync(new ChatModelInput("remove the extra wreath", null, inCart), Tools());

        r.Action!.Selection.AddOns.Should().BeEmpty();
    }

    [Fact]
    public async Task Respond_WhenDirectiveChangesNothing_ShouldNotDirectAnEdit()
    {
        var inCart = Hit(PackageB, "Fall Cozy Home", 99000);

        var r = await Sut.RespondAsync(new ChatModelInput("keep the 3 rooms only as they are", null, inCart), Tools());

        r.Action.Should().BeNull();
    }
}
