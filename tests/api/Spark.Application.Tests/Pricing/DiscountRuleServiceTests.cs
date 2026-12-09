using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminCatalog;
using Spark.Application.Packages;
using Spark.Application.Plans;
using Spark.Application.Pricing;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;
using Spark.Domain.Pricing;

namespace Spark.Application.Tests.Pricing;

public class DiscountRuleServiceTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Account = Guid.NewGuid();

    private sealed class FakeTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeRules : IDiscountRuleRepository
    {
        public List<DiscountRule> Rules { get; } = [];
        public DiscountCap Cap { get; } = DiscountCap.Default();
        public int Prior { get; set; }
        public Task<IReadOnlyList<DiscountRule>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DiscountRule>>(Rules.ToList());
        public Task<DiscountRule?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Rules.FirstOrDefault(r => r.Id == id));
        public Task AddAsync(DiscountRule rule, CancellationToken ct = default) { Rules.Add(rule); return Task.CompletedTask; }
        public Task SaveAsync(DiscountRule rule, CancellationToken ct = default) => Task.CompletedTask;
        public Task<DiscountCap> GetCapAsync(CancellationToken ct = default) => Task.FromResult(Cap);
        public Task SaveCapAsync(DiscountCap cap, CancellationToken ct = default) => Task.CompletedTask;
        public Task<int> PriorOrderCountAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(Prior);
    }

    private static DiscountRule Rule(string name, DiscountType type, decimal pct, int priority, int? min = null, int fromDays = -10, int toDays = 10) =>
        DiscountRule.Create(name, type, pct, min, Today.AddDays(fromDays), Today.AddDays(toDays), priority);

    private static readonly DiscountContext All = new(Today, 0, 2, 2, 2);
    private static readonly IReadOnlyList<DiscountLine> Cart = [new("L1", 100000), new("L2", 50000)];

    // ---- engine ----

    [Fact]
    public void Apply_WhenSeveralEligible_ShouldStackAllAndShowEachByName()
    {
        var rules = new[]
        {
            Rule("First-time welcome", DiscountType.FirstTime, 5, 1),
            Rule("Multi-season", DiscountType.MultiSeason, 10, 2),
            Rule("Multi-year", DiscountType.MultiYear, 3, 3),
            Rule("Multi-home", DiscountType.MultiHome, 2, 4),
        };

        var r = DiscountEngine.Apply(Cart, rules, 30m, All);

        r.Subtotal.Should().Be(150000);
        r.Discounts.Select(d => d.Name).Should().Equal("First-time welcome", "Multi-season", "Multi-year", "Multi-home");
        r.Discounts.Select(d => d.Savings).Should().Equal(7500, 15000, 4500, 3000);
        r.TotalDiscount.Should().Be(30000);
        r.TotalDue.Should().Be(120000);
        r.CapApplied.Should().BeFalse();
        r.Discounts[0].AppliedTo.Should().Equal("L1", "L2");
    }

    [Fact]
    public void Apply_WhenRuleIneligibleOrExpiredOrInactive_ShouldSkipIt()
    {
        var expired = Rule("Old promo", DiscountType.Promo, 10, 1, toDays: -1);
        var future = Rule("Future promo", DiscountType.Promo, 10, 2, fromDays: 1);
        var inactive = Rule("Off promo", DiscountType.Promo, 10, 3);
        inactive.Update("Off promo", DiscountType.Promo, 10, null, Today.AddDays(-1), Today.AddDays(1), 3, false);
        var firstTime = Rule("First", DiscountType.FirstTime, 5, 4);
        var multiHome = Rule("Homes", DiscountType.MultiHome, 5, 5, min: 3);
        var live = Rule("Live promo", DiscountType.Promo, 4, 6, fromDays: 0, toDays: 0);

        var r = DiscountEngine.Apply(Cart, [expired, future, inactive, firstTime, multiHome, live], 30m, new DiscountContext(Today, 1, 2, 2, 2));

        r.Discounts.Select(d => d.Name).Should().Equal("Live promo");
        r.TotalDiscount.Should().Be(6000);
    }

    [Fact]
    public void Apply_WhenSumExceedsCap_ShouldCutLaterRulesInAscendingPriority()
    {
        // 150000 subtotal, cap 20% = 30000. Raw: 15000 + 12000 + 9000 = 36000.
        var rules = new[]
        {
            Rule("C third", DiscountType.Promo, 6, 30),
            Rule("A first", DiscountType.MultiSeason, 10, 10),
            Rule("B second", DiscountType.MultiYear, 8, 20),
        };

        var r = DiscountEngine.Apply(Cart, rules, 20m, All);

        r.CapMinor.Should().Be(30000);
        r.CapApplied.Should().BeTrue();
        r.Discounts.Select(d => (d.Name, d.Savings)).Should().Equal(("A first", 15000L), ("B second", 12000L), ("C third", 3000L));
        r.TotalDiscount.Should().Be(30000);
    }

    [Fact]
    public void Apply_WhenCapReached_ShouldListLaterRulesWithZeroSavings()
    {
        var rules = new[] { Rule("Big", DiscountType.Promo, 30, 1), Rule("Extra", DiscountType.MultiHome, 5, 2) };

        var r = DiscountEngine.Apply(Cart, rules, 30m, All);

        r.Discounts.Select(d => d.Savings).Should().Equal(45000, 0);
        r.CapApplied.Should().BeTrue();
        r.TotalDiscount.Should().Be(r.CapMinor);
    }

    [Fact]
    public void Apply_WhenCapRaised_ShouldApplyFullStack()
    {
        var rules = new[] { Rule("A", DiscountType.MultiSeason, 10, 1), Rule("B", DiscountType.MultiYear, 8, 2), Rule("C", DiscountType.Promo, 6, 3) };

        var capped = DiscountEngine.Apply(Cart, rules, 20m, All);
        var raised = DiscountEngine.Apply(Cart, rules, 40m, All);

        capped.CapApplied.Should().BeTrue();
        raised.CapApplied.Should().BeFalse();
        raised.TotalDiscount.Should().Be(36000);
    }

    [Fact]
    public void Apply_WhenSumEqualsCap_ShouldNotFlagCapApplied()
    {
        var r = DiscountEngine.Apply(Cart, [Rule("A", DiscountType.Promo, 20, 1)], 20m, All);

        r.CapApplied.Should().BeFalse();
        r.TotalDiscount.Should().Be(30000);
    }

    [Fact]
    public void Apply_ShouldRoundDownToWholeCentsAndHandleEmptyCart()
    {
        DiscountEngine.Apply([new("L1", 999)], [Rule("A", DiscountType.Promo, 10, 1)], 30m, All).TotalDiscount.Should().Be(99);
        var empty = DiscountEngine.Apply([], [Rule("A", DiscountType.Promo, 10, 1)], 30m, All);
        empty.Discounts.Should().BeEmpty();
        empty.CapApplied.Should().BeFalse();
    }

    [Fact]
    public void Apply_WhenSameCartPricedTwiceOrRulesShuffled_ShouldBeIdentical()
    {
        // AC-048: storefront and assistant call the same pure function, so order of storage must not matter.
        var rules = new[] { Rule("A", DiscountType.MultiSeason, 10, 1), Rule("B", DiscountType.MultiYear, 8, 1), Rule("C", DiscountType.Promo, 6, 2) };

        var a = DiscountEngine.Apply(Cart, rules, 20m, All);
        var b = DiscountEngine.Apply(Cart, rules.Reverse().ToArray(), 20m, All);

        b.Discounts.Select(d => (d.Name, d.Savings)).Should().Equal(a.Discounts.Select(d => (d.Name, d.Savings)));
        b.TotalDiscount.Should().Be(a.TotalDiscount);
        b.CapApplied.Should().Be(a.CapApplied);
    }

    // ---- rule administration ----

    private static (DiscountRuleService Svc, FakeRules Repo, IQuoteCalculatorService Quotes, IPlanLineRepository Lines) Build()
    {
        var repo = new FakeRules();
        var quotes = Substitute.For<IQuoteCalculatorService>();
        var lines = Substitute.For<IPlanLineRepository>();
        var svc = new DiscountRuleService(repo, quotes, Substitute.For<IPackageRepository>(), Substitute.For<ISeasonRepository>(), lines, new FakeTime());
        return (svc, repo, quotes, lines);
    }

    private static DiscountRuleInput Input(string name = "Multi-season", string type = "MULTI_SEASON", decimal value = 10m) =>
        new(name, type, value, null, Today, Today.AddDays(30), 5);

    [Fact]
    public async Task Create_WhenValid_ShouldStoreRuleWithDefaultThreshold()
    {
        var (svc, repo, _, _) = Build();

        var r = await svc.CreateAsync(Input());

        r.Outcome.Should().Be(DiscountOutcomeKind.Ok);
        repo.Rules.Should().ContainSingle().Which.MinCount.Should().Be(2);
        r.Rule!.Type.Should().Be(DiscountType.MultiSeason);
    }

    [Theory]
    [InlineData("", "PROMO", 10, "name")]
    [InlineData("X", "BOGUS", 10, "type")]
    [InlineData("X", "PROMO", 0, "value")]
    [InlineData("X", "PROMO", 101, "value")]
    [InlineData("X", "PROMO", 10.555, "value")]
    public async Task Create_WhenInvalid_ShouldReturnFieldErrorsAndStoreNothing(string name, string type, double value, string field)
    {
        var (svc, repo, _, _) = Build();

        var r = await svc.CreateAsync(Input(name, type, (decimal)value));

        r.Outcome.Should().Be(DiscountOutcomeKind.Invalid);
        r.Errors.Should().ContainKey(field);
        repo.Rules.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WhenWindowReversedOrNullInput_ShouldBeInvalid()
    {
        var (svc, _, _, _) = Build();

        (await svc.CreateAsync(Input() with { ValidTo = Today.AddDays(-1) })).Errors.Should().ContainKey("validTo");
        (await svc.CreateAsync(Input() with { Priority = -1 })).Errors.Should().ContainKey("priority");
        (await svc.CreateAsync(Input() with { MinCount = 0 })).Errors.Should().ContainKey("eligibility");
        (await svc.CreateAsync(null)).Outcome.Should().Be(DiscountOutcomeKind.Invalid);
    }

    [Fact]
    public async Task Update_ShouldChangeRuleAndBumpVersion_AndReportNotFound()
    {
        var (svc, repo, _, _) = Build();
        var id = (await svc.CreateAsync(Input())).Rule!.Id;

        var r = await svc.UpdateAsync(id, Input("Renamed", "PROMO", 12m) with { Active = false });

        r.Outcome.Should().Be(DiscountOutcomeKind.Ok);
        repo.Rules[0].Name.Should().Be("Renamed");
        repo.Rules[0].Active.Should().BeFalse();
        repo.Rules[0].Version.Should().Be(2);
        (await svc.UpdateAsync(Guid.NewGuid(), Input())).Outcome.Should().Be(DiscountOutcomeKind.NotFound);
        (await svc.UpdateAsync(id, Input("", "PROMO"))).Outcome.Should().Be(DiscountOutcomeKind.Invalid);
    }

    [Fact]
    public async Task List_ShouldOrderByPriority()
    {
        var (svc, _, _, _) = Build();
        await svc.CreateAsync(Input("B", "PROMO") with { Priority = 9 });
        await svc.CreateAsync(Input("A", "PROMO") with { Priority = 1 });

        (await svc.ListAsync()).Select(r => r.Name).Should().Equal("A", "B");
    }

    [Fact]
    public async Task Cap_ShouldDefaultTo30_AcceptValidValueAndRejectInvalid()
    {
        var (svc, _, _, _) = Build();

        (await svc.GetCapAsync()).Should().Be(30m);
        (await svc.SetCapAsync(45.5m)).MaxDiscountPct.Should().Be(45.5m);
        (await svc.GetCapAsync()).Should().Be(45.5m);
        foreach (decimal? bad in new decimal?[] { null, -1m, 100.5m, 10.123m })
            (await svc.SetCapAsync(bad)).Outcome.Should().Be(DiscountOutcomeKind.Invalid);
        (await svc.GetCapAsync()).Should().Be(45.5m);
    }

    // ---- summary ----

    private static QuoteResult StoredQuote()
    {
        var lines = new List<QuoteLine>
        {
            new("L1", Guid.NewGuid(), "Fall Cozy Home", Guid.NewGuid(), "SIGNATURE", null, null, [], 100000),
            new("L2", Guid.NewGuid(), "Winter Glow", Guid.NewGuid(), "SIGNATURE", null, null, [], 50000),
        };
        return new QuoteResult(QuoteOutcome.Ok, PackageQuote.Issue(Account, "pv_1", 150000, "[]", Now), lines);
    }

    [Fact]
    public async Task Summarize_WhenQuoteIdOrLinesGiven_ShouldReturnIdenticalDiscounts()
    {
        var (svc, repo, quotes, _) = Build();
        await svc.CreateAsync(Input("Promo", "PROMO", 10m));
        await svc.CreateAsync(Input("Multi-home", "MULTI_HOME", 5m) with { Priority = 6 });
        var stored = StoredQuote();
        quotes.GetAsync(Account, "q_1", Arg.Any<CancellationToken>()).Returns(stored);
        quotes.QuoteAsync(Account, Arg.Any<QuoteRequest>(), Arg.Any<CancellationToken>()).Returns(stored);

        var byId = await svc.SummarizeAsync(Account, new PricingSummaryRequest("q_1", null, null));
        var byLines = await svc.SummarizeAsync(Account, new PricingSummaryRequest(null, new QuoteRequest([]), null));

        byId.Outcome.Should().Be(SummaryOutcome.Ok);
        byId.Discounts!.Discounts.Select(d => d.Name).Should().Equal("Promo"); // one season/home only: multi-home not eligible
        byLines.Discounts!.TotalDiscount.Should().Be(byId.Discounts.TotalDiscount).And.Be(15000);
        byLines.Discounts.Discounts.Select(d => d.Savings).Should().Equal(byId.Discounts.Discounts.Select(d => d.Savings));
        repo.Rules.Should().HaveCount(2);
    }

    [Fact]
    public async Task Summarize_WhenPlanHasSeveralHomes_ShouldApplyMultiHomeAndFirstTime()
    {
        var (svc, repo, quotes, lines) = Build();
        await svc.CreateAsync(Input("Multi-home", "MULTI_HOME", 5m));
        await svc.CreateAsync(Input("Welcome", "FIRST_TIME", 4m) with { Priority = 6 });
        var stored = StoredQuote();
        quotes.GetAsync(Account, "q_1", Arg.Any<CancellationToken>()).Returns(stored);
        var plan = Guid.NewGuid();
        lines.ListAsync(Account, plan, Arg.Any<CancellationToken>()).Returns(
        [
            PlanLine.Create(plan, Account, Guid.NewGuid(), "Fall", 2026, stored.Lines![0].PackageId, "A", Now),
            PlanLine.Create(plan, Account, Guid.NewGuid(), "Christmas", 2026, stored.Lines![1].PackageId, "B", Now),
        ]);

        var r = await svc.SummarizeAsync(Account, new PricingSummaryRequest("q_1", null, plan));

        r.Discounts!.Discounts.Select(d => d.Name).Should().Equal("Multi-home", "Welcome");
        r.Discounts.TotalDue.Should().Be(150000 - 7500 - 6000);

        repo.Prior = 1; // not a first-time customer any more
        (await svc.SummarizeAsync(Account, new PricingSummaryRequest("q_1", null, plan))).Discounts!.Discounts.Select(d => d.Name).Should().Equal("Multi-home");
    }

    [Fact]
    public async Task Summarize_WhenNoPlan_ShouldDeriveSeasonsFromPackageWindows()
    {
        var repo = new FakeRules();
        var quotes = Substitute.For<IQuoteCalculatorService>();
        var packages = Substitute.For<IPackageRepository>();
        var seasons = Substitute.For<ISeasonRepository>();
        var svc = new DiscountRuleService(repo, quotes, packages, seasons, Substitute.For<IPlanLineRepository>(), new FakeTime());
        await svc.CreateAsync(Input("Multi-season", "MULTI_SEASON", 10m));
        await svc.CreateAsync(Input("Multi-year", "MULTI_YEAR", 5m) with { Priority = 6 });
        var stored = StoredQuote();
        quotes.GetAsync(Account, "q_1", Arg.Any<CancellationToken>()).Returns(stored);
        var fall = Season.Create("Fall", 2026, Today.AddDays(-10), Today.AddDays(30), Today.AddDays(31), Today.AddDays(60));
        var winter = Season.Create("Christmas", 2026, Today.AddDays(-10), Today.AddDays(30), Today.AddDays(31), Today.AddDays(60));
        var p1 = Package.Create("Fall Cozy Home", "Fall", 3, 5, fall.Id, "d", "https://cdn.example.com/p.jpg", "x");
        var p2 = Package.Create("Winter Glow", "Christmas", 3, 5, winter.Id, "d", "https://cdn.example.com/p.jpg", "x");
        packages.FindAsync(stored.Lines![0].PackageId, Arg.Any<CancellationToken>()).Returns(p1);
        packages.FindAsync(stored.Lines![1].PackageId, Arg.Any<CancellationToken>()).Returns(p2);
        seasons.FindAsync(fall.Id, Arg.Any<CancellationToken>()).Returns(fall);
        seasons.FindAsync(winter.Id, Arg.Any<CancellationToken>()).Returns(winter);

        var r = await svc.SummarizeAsync(Account, new PricingSummaryRequest("q_1", null, null));

        r.Discounts!.Discounts.Select(d => d.Name).Should().Equal("Multi-season"); // two seasons, same year
    }

    [Fact]
    public async Task Summarize_WhenInputBadOrQuoteMissingOrRejected_ShouldReportOutcome()
    {
        var (svc, _, quotes, _) = Build();
        quotes.GetAsync(Account, "q_none", Arg.Any<CancellationToken>()).Returns((QuoteResult?)null);
        quotes.GetAsync(Account, "q_old", Arg.Any<CancellationToken>()).Returns(new QuoteResult(QuoteOutcome.Rejected, Code: "QUOTE_EXPIRED", Message: "expired"));
        quotes.QuoteAsync(Account, Arg.Any<QuoteRequest>(), Arg.Any<CancellationToken>())
            .Returns(new QuoteResult(QuoteOutcome.Invalid, Errors: new Dictionary<string, string> { ["lines"] = "Add a line." }));

        (await svc.SummarizeAsync(Account, null)).Outcome.Should().Be(SummaryOutcome.Invalid);
        (await svc.SummarizeAsync(Account, new PricingSummaryRequest(null, null, null))).Outcome.Should().Be(SummaryOutcome.Invalid);
        (await svc.SummarizeAsync(Account, new PricingSummaryRequest("q_1", new QuoteRequest([]), null))).Outcome.Should().Be(SummaryOutcome.Invalid);
        (await svc.SummarizeAsync(Account, new PricingSummaryRequest("q_none", null, null))).Outcome.Should().Be(SummaryOutcome.NotFound);
        var expired = await svc.SummarizeAsync(Account, new PricingSummaryRequest("q_old", null, null));
        expired.Outcome.Should().Be(SummaryOutcome.Rejected);
        expired.Code.Should().Be("QUOTE_EXPIRED");
        (await svc.SummarizeAsync(Account, new PricingSummaryRequest(null, new QuoteRequest([]), null))).Errors.Should().ContainKey("lines");
    }
}
