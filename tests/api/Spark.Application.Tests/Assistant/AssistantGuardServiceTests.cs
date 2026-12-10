using System.Net;
using FluentAssertions;
using NSubstitute;
using Spark.Application.Assistant;
using Spark.Application.Authorization;
using Spark.Application.Cart;
using Spark.Application.Customers;
using Spark.Application.Locations;
using Spark.Domain.Assistant;
using Spark.Domain.Authorization;
using Spark.Domain.Locations;

namespace Spark.Application.Tests.Assistant;

public class AssistantGuardServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    // ---- test doubles ----

    private sealed class ScriptedModel(Func<ChatModelInput, ChatModelReply>? script = null) : IChatModel
    {
        public List<ChatModelInput> Inputs { get; } = [];
        public Task<ChatModelReply> RespondAsync(ChatModelInput input, IAssistantTools tools, CancellationToken ct = default)
        {
            Inputs.Add(input);
            return Task.FromResult(script?.Invoke(input) ?? new ChatModelReply("Inner reply."));
        }
    }

    /// <summary>The recorded fake of the Azure OpenAI transport: keeps every request that would have left the platform.</summary>
    private sealed class RecordedClient(Func<ChatCompletionRequest, string?>? answer = null, Exception? fail = null) : IChatCompletionClient
    {
        public List<ChatCompletionRequest> Requests { get; } = [];
        public Task<string?> CompleteAsync(ChatCompletionRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            if (fail is not null) throw fail;
            return Task.FromResult(answer?.Invoke(request));
        }
    }

    private sealed class FakeChats : IAssistantChatRepository
    {
        public List<AssistantSession> Sessions { get; } = [];
        public List<AssistantMessage> Messages { get; } = [];
        public Task AddSessionAsync(AssistantSession session, CancellationToken ct = default) { Sessions.Add(session); return Task.CompletedTask; }
        public Task<AssistantSession?> FindSessionAsync(Guid accountId, Guid sessionId, CancellationToken ct = default) =>
            Task.FromResult(Sessions.FirstOrDefault(s => s.Id == sessionId && s.AccountId == accountId));
        public Task SaveTurnAsync(AssistantSession session, IReadOnlyList<AssistantMessage> messages, CancellationToken ct = default) { Messages.AddRange(messages); return Task.CompletedTask; }
        public Task<IReadOnlyList<AssistantMessage>> ListMessagesAsync(Guid sessionId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantMessage>>(Messages.Where(m => m.SessionId == sessionId).OrderBy(m => m.CreatedUtc).ToList());
    }

    private sealed class FakeGuardRepo(FakeChats chats) : IAssistantGuardRepository
    {
        public List<AssistantHandoff> Handoffs { get; } = [];
        public Task AddHandoffAsync(AssistantHandoff handoff, CancellationToken ct = default) { Handoffs.Add(handoff); return Task.CompletedTask; }
        public Task<AssistantHandoff?> FindOpenBySessionAsync(Guid accountId, Guid sessionId, CancellationToken ct = default) =>
            Task.FromResult(Handoffs.FirstOrDefault(h => h.AccountId == accountId && h.SessionId == sessionId));
        public Task<AssistantSession?> LatestSessionAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult(chats.Sessions.Where(s => s.AccountId == accountId).OrderByDescending(s => s.CreatedUtc).FirstOrDefault());
        public Task<IReadOnlyList<AssistantHandoff>> ListOpenAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantHandoff>>(Handoffs.Where(h => locationIds is null || (h.LocationId is { } l && locationIds.Contains(l))).ToList());
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Location Plano { get; } = Location.Create("Dallas-Fort Worth", "America/Chicago", ["75074"], 4);
        public Location Austin { get; } = Location.Create("Austin", "America/Chicago", ["78701"], 4);
        public FakeChats Chats { get; } = new();
        public FakeGuardRepo Repo { get; }
        public ICartService Cart { get; } = Substitute.For<ICartService>();
        public ICustomerProfileService Profiles { get; } = Substitute.For<ICustomerProfileService>();
        public ILocationRepository Locations { get; } = Substitute.For<ILocationRepository>();
        public ILocationService Areas { get; } = Substitute.For<ILocationService>();
        public AssistantGuardService Svc { get; }
        public List<HomeDto> Homes { get; } = [];

        public Fixture()
        {
            Repo = new FakeGuardRepo(Chats);
            Homes.Add(new HomeDto(Guid.NewGuid(), "Maple Lane", "412 Maple St", "Plano", "TX", "75074", "US", "single-family", 2400, null, true, Plano.Id));
            Profiles.GetProfileAsync(Account, Arg.Any<CancellationToken>()).Returns(new ProfileDto("Jordan Rivera", "jordan@example.com", "555-111-2222"));
            Profiles.ListHomesAsync(Account, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<HomeDto>>(Homes.ToList()));
            Locations.FindAsync(Plano.Id, Arg.Any<CancellationToken>()).Returns(Plano);
            Locations.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Location>>([Plano, Austin]));
            Areas.CheckServiceAreaAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new ServiceAreaResult(false, null, null));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Svc = new AssistantGuardService(Repo, Chats, Cart, Profiles, Locations, Areas, time);
        }

        public AssistantSession Session(params string[] customerSays)
        {
            var s = AssistantSession.Start(Account, Now);
            Chats.Sessions.Add(s);
            var t = Now;
            foreach (var text in customerSays)
            {
                Chats.Messages.Add(AssistantMessage.Create(s.Id, AssistantMessage.CustomerRole, text, null, t));
                Chats.Messages.Add(AssistantMessage.Create(s.Id, AssistantMessage.AssistantRole, "ok", null, t.AddTicks(1)));
                t = t.AddMinutes(1);
            }
            return s;
        }
    }

    private static AssistantSuggestion Suggestion(long price = 99000) => new(
        Guid.NewGuid(), "Fall Cozy Home", "Fall", "BOTH", Guid.NewGuid(), "SIGNATURE", 3, [], [], price, []);

    private static ChatModelInput Input(string text, AssistantSuggestion? pending = null, AssistantSuggestion? inCart = null) => new(text, pending, inCart);

    private static readonly IAssistantTools NoTools = Substitute.For<IAssistantTools>();

    // ---- AC-084: card data ----

    [Theory]
    [InlineData("my card is [card number removed]")]
    [InlineData("pay with 4111 1111 1111 1111 please")]
    [InlineData("4111-1111-1111-1111")]
    public async Task Guard_WhenMessageHasCardDetails_ShouldAskNotToShareAndNeverCallTheModel(string text)
    {
        var inner = new ScriptedModel();
        var reply = await GuardedChatModel.Around(inner).RespondAsync(Input(text), NoTools);

        reply.Text.Should().Contain("do not share card details").And.Contain("never ask");
        AssistantGuard.RequestsCardData(reply.Text).Should().BeFalse();
        reply.Action.Should().BeNull();
        inner.Inputs.Should().BeEmpty();
    }

    [Fact]
    public void Guard_StoredHistory_ShouldNotKeepTheCardNumber()
    {
        var m = AssistantMessage.Create(Guid.NewGuid(), AssistantMessage.CustomerRole, "card 4111 1111 1111 1111 ok", null, Now);
        m.Text.Should().NotContain("4111").And.Contain("[card number removed]");
        var h = AssistantHandoff.Create(Guid.NewGuid(), null, "J", null, null, HandoffReason.PaymentIssue, "paid with 4111111111111111", "or 5500 0000 0000 0004", Now);
        h.Summary.Should().NotContain("4111");
        h.Note.Should().NotContain("5500");
    }

    [Theory]
    [InlineData("What is my card number?", false)]
    [InlineData("Please send me your card number and CVV", true)]
    [InlineData("Enter the security code on the back", true)]
    [InlineData("Your total is $990", false)]
    [InlineData(null, false)]
    public void Guard_RequestsCardData_ShouldDetectAskingForCardDetails(string? text, bool expected) =>
        AssistantGuard.RequestsCardData(text).Should().Be(expected);

    // ---- AC-083: buying goes to the normal checkout ----

    [Fact]
    public async Task Guard_WhenCustomerWantsToBuyWithACartLine_ShouldShowTheFinalCartAndLinkToCheckoutWithoutAnAction()
    {
        var inner = new ScriptedModel();
        var reply = await GuardedChatModel.Around(inner).RespondAsync(Input("ok, I want to buy it", inCart: Suggestion()), NoTools);

        reply.Text.Should().Contain("final cart").And.Contain("Fall Cozy Home").And.Contain("$990").And.Contain("/checkout").And.Contain("cannot place orders");
        reply.Action.Should().BeNull();
        inner.Inputs.Should().BeEmpty();
    }

    [Fact]
    public async Task Guard_WhenCustomerWantsToBuyAPendingSuggestion_ShouldSayItIsNotInTheCartYetAndKeepTheSuggestion()
    {
        var pending = Suggestion();
        var reply = await GuardedChatModel.Around(new ScriptedModel()).RespondAsync(Input("checkout now", pending: pending), NoTools);

        reply.Text.Should().Contain("not in your cart yet").And.Contain("/checkout");
        reply.Suggestion.Should().Be(pending);
        reply.Action.Should().BeNull();
    }

    [Fact]
    public async Task Guard_WhenCustomerWantsToBuyWithNothingSelected_ShouldSaySoAndStillNotOrder()
    {
        var reply = await GuardedChatModel.Around(new ScriptedModel()).RespondAsync(Input("I want to purchase"), NoTools);

        reply.Text.Should().Contain("nothing from this chat in your cart").And.Contain("cannot place orders");
        reply.Action.Should().BeNull();
        reply.Suggestion.Should().BeNull();
    }

    [Theory]
    [InlineData("add it to my cart")]
    [InlineData("add it and buy")]
    [InlineData("Fall, 3 bedrooms, around $1,000")]
    public async Task Guard_WhenNotAPureBuyRequest_ShouldDelegateToTheModel(string text)
    {
        var inner = new ScriptedModel();
        var reply = await GuardedChatModel.Around(inner).RespondAsync(Input(text), NoTools);

        reply.Text.Should().Be("Inner reply.");
        inner.Inputs.Should().ContainSingle();
    }

    // ---- AC-085: hand-off triggers ----

    [Theory]
    [InlineData("My payment failed twice", HandoffReason.PaymentIssue)]
    [InlineData("I was charged double for my order", HandoffReason.PaymentIssue)]
    [InlineData("The card was declined", HandoffReason.PaymentIssue)]
    [InlineData("I need a custom 12-ft entry tree", HandoffReason.CustomQuote)]
    [InlineData("Can I get a quote for something special?", HandoffReason.CustomQuote)]
    [InlineData("Let me talk to a person", HandoffReason.Unresolved)]
    [InlineData("I want to speak with someone on your team", HandoffReason.Unresolved)]
    public async Task Guard_WhenRequestNeedsStaff_ShouldPointToTheHandoffAndNotCallTheModel(string text, HandoffReason expected)
    {
        AssistantGuard.ClassifyHandoff(text).Should().Be(expected);
        var inner = new ScriptedModel();

        var reply = await GuardedChatModel.Around(inner).RespondAsync(Input(text), NoTools);

        reply.Text.Should().Contain("Talk to a person");
        inner.Inputs.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Fall, 3 bedrooms, front porch")]
    [InlineData("add it to my cart")]
    [InlineData("")]
    [InlineData(null)]
    public void Guard_ClassifyHandoff_ShouldIgnoreOrdinaryRequests(string? text) => AssistantGuard.ClassifyHandoff(text).Should().BeNull();

    [Fact]
    public async Task Guard_WhenTheModelCannotFindAnything_ShouldAddTheHandoffOffer()
    {
        var inner = new ScriptedModel(_ => new ChatModelReply("I could not find a published Summer package."));
        var reply = await GuardedChatModel.Around(inner).RespondAsync(Input("Summer please"), NoTools);

        reply.Text.Should().StartWith("I could not find").And.Contain("Talk to a person");
    }

    // ---- AC-086: Azure OpenAI adapter, recorded fake, no card data or PII ----

    [Fact]
    public async Task Adapter_ShouldSendOnlyScrubbedTextToTheProviderAndTheInnerModel()
    {
        var inner = new ScriptedModel(i => new ChatModelReply($"Draft for {i.Text}"));
        var client = new RecordedClient(_ => "Here is a warm answer.");
        const string text = "Fall please. I am jordan.rivera@example.com, call 214-555-0182, I live at 412 Maple Street, card 4111 1111 1111 1111";

        var reply = await new AzureOpenAiChatModel(inner, client).RespondAsync(Input(text), NoTools);

        reply.Text.Should().Be("Here is a warm answer.");
        var sent = client.Requests.Should().ContainSingle().Subject;
        var everything = sent.System + sent.User + string.Join(' ', inner.Inputs.Select(i => i.Text));
        everything.Should().NotContain("jordan.rivera").And.NotContain("example.com").And.NotContain("214-555").And.NotContain("0182")
            .And.NotContain("412 Maple").And.NotContain("4111");
        everything.Should().Contain("[email removed]").And.Contain("[phone removed]").And.Contain("[address removed]").And.Contain("[card number removed]");
        sent.System.Should().Contain("Never ask for card numbers");
    }

    [Fact]
    public async Task Adapter_ShouldKeepTheInnerModelsSuggestionAndActionSoPricesNeverComeFromTheLanguageModel()
    {
        var s = Suggestion(12345);
        var inner = new ScriptedModel(_ => new ChatModelReply("Draft", s, new AssistantAction(AssistantActionKind.AddToCart, s)));

        var reply = await new AzureOpenAiChatModel(inner, new RecordedClient(_ => "Reworded, price $1 only.")).RespondAsync(Input("add it"), NoTools);

        reply.Suggestion.Should().Be(s);
        reply.Action!.Selection.PriceMinor.Should().Be(12345);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Please send me your card number to continue.")]
    public async Task Adapter_WhenAnswerIsEmptyOrAsksForCardData_ShouldUseTheInnerText(string? answer)
    {
        var reply = await new AzureOpenAiChatModel(new ScriptedModel(), new RecordedClient(_ => answer)).RespondAsync(Input("hello"), NoTools);

        reply.Text.Should().Be("Inner reply.");
    }

    [Fact]
    public async Task Adapter_WhenProviderFails_ShouldFallBackToTheInnerText()
    {
        var reply = await new AzureOpenAiChatModel(new ScriptedModel(), new RecordedClient(fail: new HttpRequestException("boom"))).RespondAsync(Input("hello"), NoTools);

        reply.Text.Should().Be("Inner reply.");
    }

    [Fact]
    public async Task Adapter_WhenTheCallerCancels_ShouldNotSwallowTheCancellation()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var model = new AzureOpenAiChatModel(new ScriptedModel(), new RecordedClient(fail: new TaskCanceledException()));

        var act = () => model.RespondAsync(Input("hello"), NoTools, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData("https://x.openai.azure.com", "gpt", "key", true)]
    [InlineData("http://x.openai.azure.com", "gpt", "key", false)]
    [InlineData("not a url", "gpt", "key", false)]
    [InlineData("https://x.openai.azure.com", "", "key", false)]
    [InlineData("https://x.openai.azure.com", "gpt", null, false)]
    [InlineData(null, null, null, false)]
    public void Options_IsConfigured_ShouldRequireHttpsEndpointDeploymentAndKey(string? endpoint, string? deployment, string? key, bool expected) =>
        new AzureOpenAiOptions(endpoint, deployment, key).IsConfigured.Should().Be(expected);

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }
        public string? SeenBody { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen = request;
            SeenBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    [Fact]
    public async Task Client_ShouldCallTheAzureDeploymentWithTheKeyHeaderAndReadTheAnswer()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"choices":[{"message":{"content":"Hello there"}}]}""");
        var client = new AzureOpenAiChatCompletionClient(new HttpClient(handler), new AzureOpenAiOptions("https://x.openai.azure.com/", "gpt-4o", "secret-key"));

        var text = await client.CompleteAsync(new ChatCompletionRequest("sys", "usr"));

        text.Should().Be("Hello there");
        handler.Seen!.RequestUri!.ToString().Should().Be("https://x.openai.azure.com/openai/deployments/gpt-4o/chat/completions?api-version=2024-06-01");
        handler.Seen.Headers.GetValues("api-key").Should().ContainSingle("secret-key");
        handler.SeenBody.Should().Contain("usr").And.NotContain("secret-key");
    }

    [Fact]
    public async Task Client_WhenNotConfiguredOrNoChoices_ShouldReturnNull()
    {
        var empty = new AzureOpenAiChatCompletionClient(new HttpClient(new StubHandler(HttpStatusCode.OK, """{"choices":[]}""")), new AzureOpenAiOptions("https://x.openai.azure.com", "d", "k"));
        var off = new AzureOpenAiChatCompletionClient(new HttpClient(new StubHandler(HttpStatusCode.OK, "{}")), new AzureOpenAiOptions(null, null, null));

        (await empty.CompleteAsync(new ChatCompletionRequest("s", "u"))).Should().BeNull();
        (await off.CompleteAsync(new ChatCompletionRequest("s", "u"))).Should().BeNull();
    }

    [Fact]
    public async Task Client_WhenProviderErrors_ShouldThrowSoTheAdapterCanFallBack()
    {
        var client = new AzureOpenAiChatCompletionClient(new HttpClient(new StubHandler(HttpStatusCode.TooManyRequests, "{}")), new AzureOpenAiOptions("https://x.openai.azure.com", "d", "k"));

        var act = () => client.CompleteAsync(new ChatCompletionRequest("s", "u"));

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Theory]
    [InlineData("Plan for $1,000, 3 rooms")]
    [InlineData("Fall please")]
    public void ScrubForModel_ShouldLeaveOrdinaryRequestsUntouched(string text) => AssistantGuard.ScrubForModel(text).Should().Be(text);

    // ---- AC-085: hand-off to the customer's location ----

    [Fact]
    public async Task Handoff_ShouldQueueForTheCustomersLocationWithARedactedSummaryAndInformTheCustomer()
    {
        var f = new Fixture();
        var s = f.Session("I need a custom 12-ft entry tree", "my payment failed, card 4111 1111 1111 1111");

        var r = await f.Svc.HandoffAsync(f.Account, s.Id, "Please call after 5");

        r.Outcome.Should().Be(GuardOutcome.Ok);
        var h = f.Repo.Handoffs.Should().ContainSingle().Subject;
        h.LocationId.Should().Be(f.Plano.Id);
        h.LocationName.Should().Be("Dallas-Fort Worth");
        h.CustomerName.Should().Be("Jordan Rivera");
        h.Reason.Should().Be("PAYMENT");
        h.Summary.Should().Contain("Payment issue").And.Contain("custom 12-ft").And.NotContain("4111");
        h.Note.Should().Be("Please call after 5");
        r.Value!.Sent.Should().BeTrue();
        r.Value.Reference.Should().Be(h.Reference).And.StartWith("HO-");
        r.Value.Message.Should().Contain("Dallas-Fort Worth").And.Contain(h.Reference).And.Contain("1 business day");
        r.Value.Email.Should().Be("jordan@example.com");
    }

    [Fact]
    public async Task Handoff_WhenAskedTwiceForTheSameConversation_ShouldNotQueueItTwice()
    {
        var f = new Fixture();
        var s = f.Session("custom quote please");

        var first = await f.Svc.HandoffAsync(f.Account, s.Id, null);
        var second = await f.Svc.HandoffAsync(f.Account, s.Id, null);

        f.Repo.Handoffs.Should().ContainSingle();
        second.Value!.Reference.Should().Be(first.Value!.Reference);
    }

    [Fact]
    public async Task Handoff_WithoutASession_ShouldUseTheLatestConversationOrStillQueueAnUnresolvedRequest()
    {
        var f = new Fixture();
        var s = f.Session("custom 10 ft wreath");

        var latest = await f.Svc.HandoffAsync(f.Account, null, null);
        latest.Value!.Reason.Should().Be("QUOTE");
        f.Repo.Handoffs.Single().SessionId.Should().Be(s.Id);

        var g = new Fixture();
        var none = await g.Svc.HandoffAsync(g.Account, null, null);
        none.Outcome.Should().Be(GuardOutcome.Ok);
        g.Repo.Handoffs.Single().Reason.Should().Be("OTHER");
        g.Repo.Handoffs.Single().Summary.Should().Contain("asked to talk to a person");
    }

    [Fact]
    public async Task Handoff_WhenHomeLocationComesFromTheServiceArea_ShouldUseIt()
    {
        var f = new Fixture();
        f.Homes.Clear();
        f.Homes.Add(new HomeDto(Guid.NewGuid(), null, "5 Elm", "Austin", "TX", "78701", "US", "single-family", 1500, null, false, null));
        f.Areas.CheckServiceAreaAsync("78701", Arg.Any<CancellationToken>()).Returns(new ServiceAreaResult(true, f.Austin.Id, "Austin"));
        f.Locations.FindAsync(f.Austin.Id, Arg.Any<CancellationToken>()).Returns(f.Austin);

        var r = await f.Svc.HandoffAsync(f.Account, null, null);

        f.Repo.Handoffs.Single().LocationId.Should().Be(f.Austin.Id);
        r.Value!.LocationName.Should().Be("Austin");
    }

    [Fact]
    public async Task Handoff_WhenCustomerHasNoServedHome_ShouldQueueWithoutALocationAndSayCustomerCare()
    {
        var f = new Fixture();
        f.Homes.Clear();

        var r = await f.Svc.HandoffAsync(f.Account, null, null);

        f.Repo.Handoffs.Single().LocationId.Should().BeNull();
        r.Value!.Message.Should().Contain("customer care");
    }

    [Fact]
    public async Task Handoff_WhenSessionIsUnknownOrBelongsToSomeoneElse_ShouldReturnNotFound()
    {
        var f = new Fixture();
        var other = new Fixture().Session("hello");

        (await f.Svc.HandoffAsync(f.Account, Guid.NewGuid(), null)).Outcome.Should().Be(GuardOutcome.NotFound);
        (await f.Svc.HandoffAsync(f.Account, other.Id, null)).Outcome.Should().Be(GuardOutcome.NotFound);
        f.Repo.Handoffs.Should().BeEmpty();
    }

    [Fact]
    public async Task Handoff_WhenNoteIsTooLong_ShouldBeInvalidAndNotQueue()
    {
        var f = new Fixture();
        var s = f.Session("custom quote");

        var r = await f.Svc.HandoffAsync(f.Account, s.Id, new string('x', 501));

        r.Outcome.Should().Be(GuardOutcome.Invalid);
        r.Errors.Should().ContainKey("note");
        f.Repo.Handoffs.Should().BeEmpty();
    }

    [Fact]
    public async Task Preview_ShouldShowTheSummaryAndLocationWithoutQueueing()
    {
        var f = new Fixture();
        var s = f.Session("custom quote for a big tree");

        var r = await f.Svc.PreviewHandoffAsync(f.Account, s.Id);

        r.Value!.Sent.Should().BeFalse();
        r.Value.Summary.Should().Contain("custom quote for a big tree");
        r.Value.LocationName.Should().Be("Dallas-Fort Worth");
        f.Repo.Handoffs.Should().BeEmpty();
        (await f.Svc.PreviewHandoffAsync(f.Account, Guid.NewGuid())).Outcome.Should().Be(GuardOutcome.NotFound);
    }

    [Fact]
    public async Task Summary_ShouldBeBoundedToTheLatestMessages()
    {
        var f = new Fixture();
        var s = f.Session(Enumerable.Range(1, 10).Select(i => $"message number {i} " + new string('z', 300)).ToArray());

        var r = await f.Svc.PreviewHandoffAsync(f.Account, s.Id);

        r.Value!.Summary.Should().Contain("message number 10").And.NotContain("message number 1 ").And.Contain("...");
        r.Value.Summary.Length.Should().BeLessThan(AssistantHandoff.MaxSummaryLength + 100);
    }

    // ---- AC-083: cart summary ----

    [Fact]
    public async Task CartSummary_ShouldShowThePendingSuggestionWithTheCheckoutLink()
    {
        var f = new Fixture();
        var s = f.Session();
        s.SetPending("""{"packageId":"11111111-1111-1111-1111-111111111111","packageName":"Fall Cozy Home","collection":"Fall","scope":"BOTH","tierId":"22222222-2222-2222-2222-222222222222","tier":"SIGNATURE","rooms":3,"roomTypeIds":[],"addOns":[],"priceMinor":99000,"includes":[]}""");

        var r = await f.Svc.CartSummaryAsync(f.Account, s.Id);

        r.Value!.Suggestion!.PackageName.Should().Be("Fall Cozy Home");
        r.Value.InCart.Should().BeFalse();
        r.Value.CheckoutPath.Should().Be("/checkout");
        await f.Cart.DidNotReceiveWithAnyArgs().AddAsync(default, default, default, default);
    }

    [Fact]
    public async Task CartSummary_ShouldShowTheCartLineTheSessionAdded_AndNothingOtherwise()
    {
        var f = new Fixture();
        var s = f.Session();
        var lineId = Guid.NewGuid();
        s.SetCartLine(lineId);
        var line = new CartLineView(lineId, Guid.NewGuid(), "Fall Cozy Home", "Fall", 2026, "BOTH", ["INTERIOR", "EXTERIOR"], Guid.NewGuid(), "SIGNATURE", 3,
            [new CartNamed(Guid.NewGuid(), "Living room")], [], [], Guid.NewGuid(), "Maple Lane", null, 99000, true, null, null, null);
        f.Cart.GetAsync(f.Account, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new CartResult(CartOutcome.Ok,
            new CartView("home", [new CartGroupView("g", "HOME", "For: Maple Lane", 99000, [line])], 1, 0, 99000, [], 0, 30m, 0, false, 99000)));

        var r = await f.Svc.CartSummaryAsync(f.Account, s.Id);
        r.Value!.InCart.Should().BeTrue();
        r.Value.LineId.Should().Be(lineId);
        r.Value.Suggestion!.PriceMinor.Should().Be(99000);

        var empty = f.Session();
        (await f.Svc.CartSummaryAsync(f.Account, empty.Id)).Value!.Suggestion.Should().BeNull();
        (await f.Svc.CartSummaryAsync(f.Account, Guid.NewGuid())).Outcome.Should().Be(GuardOutcome.NotFound);
    }

    // ---- staff queue ----

    private static async Task<(Fixture F, AssistantHandoff Plano, AssistantHandoff Austin)> SeedQueue()
    {
        var f = new Fixture();
        var s = f.Session("custom quote");
        await f.Svc.HandoffAsync(f.Account, s.Id, null);
        var plano = f.Repo.Handoffs.Single();
        var austin = AssistantHandoff.Create(Guid.NewGuid(), null, "Lee Park", f.Austin.Id, "Austin", HandoffReason.Unresolved, "Asked about a Halloween add-on.", null, Now);
        f.Repo.Handoffs.Add(austin);
        return (f, plano, austin);
    }

    [Fact]
    public async Task Queue_ForLocationStaff_ShouldListOnlyTheirLocation()
    {
        var (f, plano, _) = await SeedQueue();

        var r = await f.Svc.ListQueueAsync(new StaffPrincipal(Guid.NewGuid(), StaffRole.LocationAdmin, [f.Plano.Id]), null);

        r.Value!.Items.Should().ContainSingle().Which.Reference.Should().Be(plano.Reference);
        r.Value.Scope.Should().Be("Dallas-Fort Worth");
        r.Value.LocationScoped.Should().BeTrue();
        r.Value.Items[0].ReasonLabel.Should().Be("Custom quote");
    }

    [Fact]
    public async Task Queue_ForCentralAdmin_ShouldListEveryLocationOrTheChosenOne()
    {
        var (f, _, austin) = await SeedQueue();
        var admin = new StaffPrincipal(Guid.NewGuid(), StaffRole.CentralAdmin, []);

        var all = await f.Svc.ListQueueAsync(admin, null);
        var one = await f.Svc.ListQueueAsync(admin, f.Austin.Id);

        all.Value!.Items.Should().HaveCount(2);
        all.Value.Scope.Should().Be("All locations");
        one.Value!.Items.Should().ContainSingle().Which.Reference.Should().Be(austin.Reference);
        one.Value.Scope.Should().Be("Austin");
    }

    [Fact]
    public async Task Queue_WhenLocationStaffAsksForAnotherLocation_ShouldBeRefused()
    {
        var (f, _, _) = await SeedQueue();

        var r = await f.Svc.ListQueueAsync(new StaffPrincipal(Guid.NewGuid(), StaffRole.LocationAdmin, [f.Plano.Id]), f.Austin.Id);

        r.Outcome.Should().Be(GuardOutcome.NotFound);
    }

    [Fact]
    public async Task Queue_WhenNothingWaits_ShouldBeEmpty()
    {
        var f = new Fixture();

        var r = await f.Svc.ListQueueAsync(new StaffPrincipal(Guid.NewGuid(), StaffRole.LocationAdmin, [f.Plano.Id, f.Austin.Id]), null);

        r.Value!.Items.Should().BeEmpty();
        r.Value.Scope.Should().Be("My locations");
    }

    [Fact]
    public void Guard_DefaultModel_ShouldBeBuildable()
    {
        new GuardedChatModel().Should().NotBeNull();
        AzureOpenAiOptions.FromEnvironment().Should().NotBeNull();
    }
}
