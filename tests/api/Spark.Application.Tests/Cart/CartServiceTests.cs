using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminCatalog;
using Spark.Application.Cart;
using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Packages;
using Spark.Application.Pricing;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Cart;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Pricing;

namespace Spark.Application.Tests.Cart;

public class CartServiceTests
{
    // 2026-10-01: Fall 2026 and Spring 2027 are open; Christmas 2026 opens 2026-11-15.
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeCart : ICartRepository
    {
        public List<CartLine> Items { get; } = [];
        public Task<IReadOnlyList<CartLine>> ListAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CartLine>>(Items.Where(l => l.AccountId == accountId).ToList());
        public Task<CartLine?> FindAsync(Guid accountId, Guid lineId, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(l => l.Id == lineId && l.AccountId == accountId));
        public Task AddAsync(CartLine line, CancellationToken ct = default) { Items.Add(line); return Task.CompletedTask; }
        public Task SaveAsync(CartLine line, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(CartLine line, CancellationToken ct = default) { Items.Remove(line); return Task.CompletedTask; }
    }

    /// <summary>Prices every package at a fixed amount; packages in <see cref="Broken"/> are rejected.</summary>
    private sealed class FakeQuotes : IQuoteCalculatorService
    {
        public Dictionary<Guid, long> Prices { get; } = [];
        public HashSet<Guid> Broken { get; } = [];

        public Task<QuoteResult> QuoteAsync(Guid accountId, QuoteRequest? request, CancellationToken ct = default)
        {
            var lines = new List<QuoteLine>();
            foreach (var (r, i) in request!.Lines!.Select((r, i) => (r, i)))
            {
                if (r.Rooms is < 0) return Task.FromResult(new QuoteResult(QuoteOutcome.Invalid, Errors: new Dictionary<string, string> { [$"lines[{i}].rooms"] = "Bad rooms." }));
                if (Broken.Contains(r.PackageId!.Value)) return Task.FromResult(new QuoteResult(QuoteOutcome.Rejected, Code: "ROOMS_ABOVE_MAX", Message: "Too many rooms."));
                var price = Prices.GetValueOrDefault(r.PackageId!.Value, 100000);
                lines.Add(new QuoteLine($"L{i + 1}", r.PackageId.Value, "Pkg", r.TierId ?? Guid.Empty, "SIGNATURE", null, null, [], price));
            }
            return Task.FromResult(new QuoteResult(QuoteOutcome.Ok, Lines: lines));
        }

        public Task<QuoteResult?> GetAsync(Guid accountId, string? quoteId, CancellationToken ct = default) => Task.FromResult<QuoteResult?>(null);
    }

    private sealed class FakeRules : IDiscountRuleRepository
    {
        public List<DiscountRule> Rules { get; } = [];
        public Task<IReadOnlyList<DiscountRule>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DiscountRule>>(Rules);
        public Task<DiscountRule?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult<DiscountRule?>(null);
        public Task AddAsync(DiscountRule rule, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveAsync(DiscountRule rule, CancellationToken ct = default) => Task.CompletedTask;
        public Task<DiscountCap> GetCapAsync(CancellationToken ct = default) => Task.FromResult(DiscountCap.Default());
        public Task SaveCapAsync(DiscountCap cap, CancellationToken ct = default) => Task.CompletedTask;
        public Task<int> PriorOrderCountAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(1);
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Home1 { get; } = Guid.NewGuid();
        public Guid Home2 { get; } = Guid.NewGuid();
        public Guid Tier { get; } = Guid.NewGuid();
        public Guid Living { get; } = Guid.NewGuid();
        public FakeCart Cart { get; } = new();
        public FakeQuotes Quotes { get; } = new();
        public FakeRules Rules { get; } = new();
        public Season Fall2026 { get; } = Season.Create("Fall", 2026, new(2026, 8, 1), new(2026, 11, 1), new(2026, 9, 1), new(2026, 11, 15));
        public Season Spring2027 { get; } = Season.Create("Spring", 2027, new(2026, 9, 15), new(2027, 2, 1), new(2027, 3, 1), new(2027, 5, 1));
        public Season Christmas2026 { get; } = Season.Create("Christmas", 2026, new(2026, 11, 15), new(2026, 12, 15), new(2026, 12, 1), new(2026, 12, 31));
        public List<Season> Seasons { get; }
        public Dictionary<Guid, Package> Packages { get; } = [];
        public CartService Svc { get; }

        public Fixture()
        {
            Seasons = [Fall2026, Spring2027, Christmas2026];
            var seasonRepo = Substitute.For<ISeasonRepository>();
            seasonRepo.ListAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<Season>>(Seasons.ToList()));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            var profiles = Substitute.For<ICustomerProfileService>();
            profiles.GetHomeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c =>
            {
                var id = c.ArgAt<Guid>(1);
                return Task.FromResult(c.ArgAt<Guid>(0) == Account && (id == Home1 || id == Home2)
                    ? CustomerResult<HomeDto>.Ok(new HomeDto(id, id == Home1 ? "Maple Lane" : "Lake House", "1 Main", "Plano", "TX", "75074", "US", "single-family", 2000, null, false, null))
                    : CustomerResult<HomeDto>.NotFound());
            });
            var pkgs = Substitute.For<IPackageRepository>();
            pkgs.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c => Task.FromResult(Packages.GetValueOrDefault(c.ArgAt<Guid>(0))));
            var tiers = Substitute.For<ITierRepository>();
            tiers.ListTiersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>([]));
            tiers.ListRoomTypesAsync(Arg.Any<AreaKind>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([]));
            var items = Substitute.For<ICatalogItemRepository>();
            Svc = new CartService(Cart, profiles, new SeasonService(seasonRepo, time), pkgs, Quotes, Rules, tiers, items, time);
        }

        public Package Pkg(string name, string collection, Season? window, long price = 100000)
        {
            var p = Package.Create(name, collection, 3, 8, window?.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
            p.Publish();
            Packages[p.Id] = p;
            Quotes.Prices[p.Id] = price;
            return p;
        }

        public CartLineSpec Spec(Package p, Guid? home = null, string? recipient = null, string scope = "BOTH") =>
            new(p.Id, scope, Tier, 3, [Living, Living, Living], [], [], home, recipient);
    }

    // ---- AC-057 ----
    [Fact]
    public async Task Add_WhenDifferentHomesSeasonsYearsAndRecipients_ShouldKeepAllInTheSameCart()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027);

        (await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home1))).Outcome.Should().Be(CartOutcome.Ok);
        (await f.Svc.AddAsync(f.Account, f.Spec(spring, f.Home2))).Outcome.Should().Be(CartOutcome.Ok);
        var r = await f.Svc.AddAsync(f.Account, f.Spec(fall, null, "Jordan Lee"));

        r.Outcome.Should().Be(CartOutcome.Ok);
        var all = r.Cart!.Groups.SelectMany(g => g.Lines).ToList();
        all.Should().HaveCount(3);
        all.Select(l => (l.Season, l.Year)).Should().BeEquivalentTo([("Fall", 2026), ("Spring", 2027), ("Fall", 2026)]);
        all.Select(l => l.HomeLabel).Should().Contain(["Maple Lane", "Lake House"]);
        f.Cart.Items.Should().HaveCount(3);
    }

    [Fact]
    public async Task Add_WhenNeitherHomeNorRecipient_ShouldBeInvalid()
    {
        var f = new Fixture();
        var r = await f.Svc.AddAsync(f.Account, f.Spec(f.Pkg("Fall Cozy", "Fall", f.Fall2026)));

        r.Outcome.Should().Be(CartOutcome.Invalid);
        r.Errors.Should().ContainKey("homeId");
    }

    [Fact]
    public async Task Add_WhenHomeBelongsToAnotherCustomer_ShouldBeNotFound()
    {
        var f = new Fixture();
        var r = await f.Svc.AddAsync(Guid.NewGuid(), f.Spec(f.Pkg("Fall Cozy", "Fall", f.Fall2026), f.Home1));

        r.Outcome.Should().Be(CartOutcome.NotFound);
        r.Code.Should().Be("HOME_NOT_FOUND");
    }

    [Fact]
    public async Task Add_WhenConfigurationInvalid_ShouldReturnFieldErrorWithoutLinePrefix()
    {
        var f = new Fixture();
        var spec = f.Spec(f.Pkg("Fall Cozy", "Fall", f.Fall2026), f.Home1) with { Rooms = -1 };

        var r = await f.Svc.AddAsync(f.Account, spec);

        r.Outcome.Should().Be(CartOutcome.Invalid);
        r.Errors.Should().ContainKey("rooms");
        f.Cart.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Add_WhenPackageRejectedByPricing_ShouldBeRejectedAndNotStored()
    {
        var f = new Fixture();
        var p = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        f.Quotes.Broken.Add(p.Id);

        var r = await f.Svc.AddAsync(f.Account, f.Spec(p, f.Home1));

        r.Outcome.Should().Be(CartOutcome.Rejected);
        r.Code.Should().Be("ROOMS_ABOVE_MAX");
        f.Cart.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Add_WhenWindowNotOpenYet_ShouldBeRejected()
    {
        var f = new Fixture();
        var r = await f.Svc.AddAsync(f.Account, f.Spec(f.Pkg("Xmas", "Christmas", f.Christmas2026), f.Home1));

        r.Outcome.Should().Be(CartOutcome.Rejected);
        r.Code.Should().Be(CartService.OutOfWindow);
    }

    [Fact]
    public async Task Add_WhenCartFull_ShouldBeRejected()
    {
        var f = new Fixture();
        var p = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        for (var i = 0; i < CartLine.MaxLinesPerCart; i++) (await f.Svc.AddAsync(f.Account, f.Spec(p, f.Home1))).Outcome.Should().Be(CartOutcome.Ok);

        var r = await f.Svc.AddAsync(f.Account, f.Spec(p, f.Home1));

        r.Outcome.Should().Be(CartOutcome.Rejected);
        r.Code.Should().Be("CART_FULL");
    }

    // ---- AC-058 ----
    [Fact]
    public async Task Get_WhenGroupedByHome_ShouldGroupWithSubtotalsAndPutGiftsUnderTheirRecipient()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026, 100000);
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027, 50000);
        await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home1));
        await f.Svc.AddAsync(f.Account, f.Spec(spring, f.Home1));
        await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home2));
        await f.Svc.AddAsync(f.Account, f.Spec(spring, null, "Jordan Lee"));

        var cart = (await f.Svc.GetAsync(f.Account, "home")).Cart!;

        cart.GroupBy.Should().Be("home");
        cart.Groups.Select(g => (g.Label, g.SubtotalMinor)).Should().BeEquivalentTo(
            [("For: Maple Lane", 150000L), ("For: Lake House", 100000L), ("Gift for: Jordan Lee", 50000L)]);
    }

    [Fact]
    public async Task Get_WhenGroupedByRecipient_ShouldGroupGiftsByRecipientAndOwnLinesUnderMe()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026, 100000);
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027, 50000);
        await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home1));
        await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home2));
        await f.Svc.AddAsync(f.Account, f.Spec(spring, null, "Jordan Lee"));
        await f.Svc.AddAsync(f.Account, f.Spec(fall, null, "jordan lee"));

        var cart = (await f.Svc.GetAsync(f.Account, "recipient")).Cart!;

        cart.Groups.Select(g => (g.Kind, g.Label, g.SubtotalMinor, g.Lines.Count)).Should().BeEquivalentTo(
            [("SELF", "For: me", 200000L, 2), ("RECIPIENT", "Gift for: Jordan Lee", 150000L, 2)]);
    }

    [Fact]
    public async Task Get_WhenGroupByUnknown_ShouldBeInvalid()
    {
        var f = new Fixture();
        (await f.Svc.GetAsync(f.Account, "color")).Outcome.Should().Be(CartOutcome.Invalid);
    }

    // ---- AC-059 ----
    [Fact]
    public async Task AddEditRemove_ShouldUpdateTotalsAndDiscountsImmediately()
    {
        var f = new Fixture();
        f.Rules.Rules.Add(DiscountRule.Create("Multi-home", DiscountType.MultiHome, 10m, 2, new(2026, 1, 1), new(2026, 12, 31), 1));
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026, 100000);
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027, 60000);

        var one = await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home1));
        one.Cart!.SubtotalMinor.Should().Be(100000);
        one.Cart.Discounts.Should().BeEmpty();
        one.Cart.TotalDueMinor.Should().Be(100000);

        var two = await f.Svc.AddAsync(f.Account, f.Spec(spring, f.Home2));
        two.Cart!.SubtotalMinor.Should().Be(160000);
        two.Cart.Discounts.Should().ContainSingle(d => d.Name == "Multi-home" && d.Savings == 16000);
        two.Cart.TotalDueMinor.Should().Be(144000);

        f.Quotes.Prices[spring.Id] = 80000;
        var edited = await f.Svc.UpdateAsync(f.Account, two.LineId!.Value, f.Spec(spring, f.Home2, scope: "INTERIOR"));
        edited.Outcome.Should().Be(CartOutcome.Ok);
        edited.Cart!.TotalDueMinor.Should().Be(162000);
        edited.Cart.Groups.SelectMany(g => g.Lines).Single(l => l.Id == two.LineId).Scope.Should().Be("INTERIOR");

        var removed = await f.Svc.RemoveAsync(f.Account, two.LineId.Value);
        removed.Cart!.SubtotalMinor.Should().Be(100000);
        removed.Cart.Discounts.Should().BeEmpty();
        removed.Cart.TotalDueMinor.Should().Be(100000);
    }

    [Fact]
    public async Task UpdateAndRemove_WhenLineBelongsToAnotherAccount_ShouldBeNotFound()
    {
        var f = new Fixture();
        var added = await f.Svc.AddAsync(f.Account, f.Spec(f.Pkg("Fall Cozy", "Fall", f.Fall2026), f.Home1));

        (await f.Svc.UpdateAsync(Guid.NewGuid(), added.LineId!.Value, f.Spec(f.Packages.Values.First(), f.Home1))).Outcome.Should().Be(CartOutcome.NotFound);
        (await f.Svc.RemoveAsync(Guid.NewGuid(), added.LineId.Value)).Outcome.Should().Be(CartOutcome.NotFound);
        f.Cart.Items.Should().HaveCount(1);
    }

    // ---- AC-060 ----
    [Fact]
    public async Task Get_ShouldShowEveryConfiguredValueOfTheLine()
    {
        var f = new Fixture();
        var addOn = Guid.NewGuid();
        var spec = f.Spec(f.Pkg("Fall Cozy", "Fall", f.Fall2026), f.Home1) with { AddOns = [new QuoteAddOnRequest(addOn, 2)], Areas = [Guid.NewGuid()] };

        await f.Svc.AddAsync(f.Account, spec);
        var line = (await f.Svc.GetAsync(f.Account, null)).Cart!.Groups.Single().Lines.Single();

        line.PackageName.Should().Be("Fall Cozy");
        (line.Season, line.Year).Should().Be(("Fall", 2026));
        line.Parts.Should().Equal("INTERIOR", "EXTERIOR");
        line.Tier.Should().Be("SIGNATURE");
        line.TierId.Should().Be(f.Tier);
        line.Rooms.Should().Be(3);
        line.RoomTypes.Should().HaveCount(3);
        line.Areas.Should().HaveCount(1);
        line.AddOns.Should().ContainSingle(a => a.AddOnId == addOn && a.Qty == 2);
        line.HomeId.Should().Be(f.Home1);
        line.Available.Should().BeTrue();
    }

    // ---- AC-061 ----
    [Fact]
    public async Task Get_WhenPackageRetiredAfterAdd_ShouldFlagLineUnavailableAndExcludeItFromTotals()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026, 100000);
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027, 60000);
        await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home1));
        await f.Svc.AddAsync(f.Account, f.Spec(spring, f.Home1));
        spring.Retire();

        var cart = (await f.Svc.GetAsync(f.Account, "home")).Cart!;

        var gone = cart.Groups.SelectMany(g => g.Lines).Single(l => l.PackageName == "Spring Blossom");
        gone.Available.Should().BeFalse();
        gone.UnavailableCode.Should().Be(CartService.NotAvailable);
        gone.ReplacementHint.Should().Contain("Remove").And.Contain("Spring");
        gone.PriceMinor.Should().Be(0);
        cart.UnavailableCount.Should().Be(1);
        cart.SubtotalMinor.Should().Be(100000);
        cart.TotalDueMinor.Should().Be(100000);
        cart.Groups.Single().SubtotalMinor.Should().Be(100000);
    }

    [Fact]
    public async Task Get_WhenWindowClosedAfterAdd_ShouldFlagLineUnavailable()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home1));
        var closed = Season.Create("Fall", 2025, new(2025, 8, 1), new(2025, 11, 1), new(2025, 9, 1), new(2025, 11, 15));
        f.Seasons.Add(closed);
        var late = Package.Create("Fall Cozy", "Fall", 3, 8, closed.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
        late.Publish();
        f.Packages[fall.Id] = late;

        var cart = (await f.Svc.GetAsync(f.Account, null)).Cart!;

        cart.Groups.Single().Lines.Single().UnavailableCode.Should().Be(CartService.OutOfWindow);
        cart.TotalDueMinor.Should().Be(0);
    }

    [Fact]
    public async Task Get_WhenALineNoLongerPrices_ShouldFlagOnlyThatLineAndKeepTheRest()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026, 100000);
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027, 60000);
        await f.Svc.AddAsync(f.Account, f.Spec(fall, f.Home1));
        await f.Svc.AddAsync(f.Account, f.Spec(spring, f.Home1));
        f.Quotes.Broken.Add(spring.Id);

        var cart = (await f.Svc.GetAsync(f.Account, null)).Cart!;

        cart.Groups.SelectMany(g => g.Lines).Single(l => !l.Available).PackageName.Should().Be("Spring Blossom");
        cart.TotalDueMinor.Should().Be(100000);
    }

    [Fact]
    public async Task Get_WhenCartEmpty_ShouldReturnNoGroupsAndZeroTotals()
    {
        var f = new Fixture();
        var cart = (await f.Svc.GetAsync(f.Account, null)).Cart!;

        cart.Groups.Should().BeEmpty();
        cart.LineCount.Should().Be(0);
        cart.TotalDueMinor.Should().Be(0);
    }
}
