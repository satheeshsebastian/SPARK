using FluentAssertions;
using NSubstitute;
using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Application.Pricing;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Pricing;

namespace Spark.Application.Tests.Pricing;

public class QuoteCalculatorServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeQuotes : IQuoteCalculatorRepository
    {
        public List<PackageQuote> Items { get; } = [];
        public Task AddAsync(PackageQuote quote, CancellationToken ct = default) { Items.Add(quote); return Task.CompletedTask; }
        public Task<PackageQuote?> FindAsync(Guid accountId, string quoteId, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(q => q.AccountId == accountId && q.Id == quoteId));
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public FakeQuotes Quotes { get; } = new();
        public Tier Essential { get; } = Tier.Create("ESSENTIAL", "Essential", null, null);
        public Tier Signature { get; } = Tier.Create("SIGNATURE", "Signature", null, null);
        public Tier Premium { get; } = Tier.Create("PREMIUM", "Premium", null, null);
        public Guid Living { get; } = Guid.NewGuid();
        public Guid Dining { get; } = Guid.NewGuid();
        public Guid Bedroom { get; } = Guid.NewGuid();
        public Guid Entry { get; } = Guid.NewGuid();
        public Guid Yard { get; } = Guid.NewGuid();
        public Package Package { get; }
        public AddOn Wreath { get; }
        public AddOn Retired { get; }
        public QuoteCalculatorService Svc { get; }
        public DateTimeOffset Clock { get; set; } = Now;

        public Fixture(bool publish = true)
        {
            Package = Package.Create("Fall Cozy Home", "Fall", 3, 5, null, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
            Package.ReplacePart(PackagePartKind.Interior, [new(Living, false, null, []), new(Dining, false, null, []), new(Bedroom, false, null, [])]);
            Package.ReplacePart(PackagePartKind.Exterior, [new(Entry, false, null, []), new(Yard, true, 7000, [])]);
            var past = Now.AddDays(-1);
            Package.SetPrices([
                new(PackagePartKind.Interior, Essential.Id, 39000, 9500, past), new(PackagePartKind.Exterior, Essential.Id, 29000, null, past),
                new(PackagePartKind.Interior, Signature.Id, 56000, 13000, past), new(PackagePartKind.Exterior, Signature.Id, 43000, null, past),
                new(PackagePartKind.Interior, Premium.Id, 78000, 18000, past), new(PackagePartKind.Exterior, Premium.Id, 62000, null, past)], past);
            if (publish) Package.Publish();

            var wreathItem = Guid.NewGuid();
            Wreath = AddOn.Create(wreathItem, 4500, 3, [Package.Id]);
            Retired = AddOn.Create(Guid.NewGuid(), 2500, 3, [Package.Id]);
            Retired.Update(2500, 3, [Package.Id], false);

            var pkgs = Substitute.For<IPackageRepository>();
            pkgs.FindAsync(Package.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Package?>(Package));
            var tiers = Substitute.For<ITierRepository>();
            tiers.ListTiersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>([Premium, Essential, Signature]));
            tiers.ListRoomTypesAsync(AreaKind.Exterior, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<RoomType>>([]));
            tiers.AddOnsAllowedForPackageAsync(Package.Id, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<AddOn>>([Wreath, Retired]));
            var items = Substitute.For<ICatalogItemRepository>();
            items.FindAsync(wreathItem, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<CatalogItem?>(CatalogItem.Create("WRE-1", "Extra wreath", "Door", "each", null, null, null)));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(_ => Clock);
            Svc = new QuoteCalculatorService(Quotes, pkgs, tiers, items, time);
        }

        public QuoteLineRequest Line(string? scope = "BOTH", Guid? tier = null, int? rooms = 3, Guid[]? roomTypes = null, Guid[]? areas = null,
            QuoteAddOnRequest[]? addOns = null) =>
            new(Package.Id, scope, tier ?? Signature.Id, rooms, roomTypes ?? Enumerable.Repeat(Living, rooms ?? 3).ToArray(), areas ?? [], addOns);

        public Task<QuoteResult> Quote(params QuoteLineRequest[] lines) => Svc.QuoteAsync(Account, new QuoteRequest(lines));
    }

    // ---- AC-043: formula, server-only, deterministic ----
    [Fact]
    public async Task Quote_WhenBothParts_ShouldPriceInteriorPlusExterior()
    {
        var f = new Fixture();

        var r = await f.Quote(f.Line());

        r.Outcome.Should().Be(QuoteOutcome.Ok);
        var line = r.Lines![0];
        line.Interior!.Total.Should().Be(56000);
        line.Exterior!.Total.Should().Be(43000);
        line.Subtotal.Should().Be(99000);
        r.Quote!.TotalDueMinor.Should().Be(99000);
        r.Quote.Currency.Should().Be("USD");
        f.Quotes.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Quote_WhenExtraRoomsOptionalAreaAndAddOn_ShouldFollowTheContractFormula()
    {
        var f = new Fixture();

        var r = await f.Quote(f.Line("BOTH", f.Premium.Id, 5, [f.Living, f.Dining, f.Bedroom, f.Bedroom, f.Living], [f.Yard], [new QuoteAddOnRequest(f.Wreath.Id, 2)]));

        var line = r.Lines![0];
        line.Interior!.ExtraRooms.Should().Be(2);
        line.Interior.ExtraRoomsTotal.Should().Be(36000);
        line.Interior.Total.Should().Be(78000 + 2 * 18000);
        line.Exterior!.Total.Should().Be(62000 + 7000);
        line.AddOns.Should().ContainSingle().Which.Should().Match<QuoteAddOn>(a => a.Qty == 2 && a.Total == 9000 && a.Name == "Extra wreath");
        line.Subtotal.Should().Be(114000 + 69000 + 9000);
    }

    [Fact]
    public async Task Quote_WhenSameSelectionRepeated_ShouldReturnTheSamePriceAndConfigVersion()
    {
        var f = new Fixture();
        var request = f.Line("BOTH", f.Essential.Id, 4, [f.Living, f.Dining, f.Bedroom, f.Dining], [f.Yard], [new QuoteAddOnRequest(f.Wreath.Id, 1)]);

        var a = await f.Quote(request);
        var b = await f.Quote(request);

        b.Lines![0].Should().BeEquivalentTo(a.Lines![0]);
        b.Quote!.SubtotalMinor.Should().Be(a.Quote!.SubtotalMinor);
        b.Quote.ConfigVersion.Should().Be(a.Quote.ConfigVersion).And.StartWith("pv_");
        b.Quote.Id.Should().NotBe(a.Quote.Id);
    }

    [Fact]
    public async Task Quote_WhenPackagePriceChanges_ShouldChangeTheConfigVersion()
    {
        var f = new Fixture();
        var before = await f.Quote(f.Line());

        f.Package.SetPrices([new(PackagePartKind.Interior, f.Signature.Id, 60000, 13000, Now.AddHours(-1))], Now.AddHours(-1));
        var after = await f.Quote(f.Line());

        after.Quote!.ConfigVersion.Should().NotBe(before.Quote!.ConfigVersion);
        after.Lines![0].Interior!.Total.Should().Be(60000);
    }

    // ---- AC-042: each change recalculates ----
    [Fact]
    public async Task Quote_WhenTierPartRoomsOrAddOnsChange_ShouldRecalculate()
    {
        var f = new Fixture();

        (await f.Quote(f.Line("INTERIOR", f.Essential.Id))).Lines![0].Subtotal.Should().Be(39000);
        (await f.Quote(f.Line("EXTERIOR", f.Essential.Id))).Lines![0].Subtotal.Should().Be(29000);
        (await f.Quote(f.Line("INTERIOR", f.Essential.Id, 4, [f.Living, f.Living, f.Living, f.Living]))).Lines![0].Subtotal.Should().Be(39000 + 9500);
        (await f.Quote(f.Line("EXTERIOR", f.Signature.Id, areas: [f.Yard]))).Lines![0].Subtotal.Should().Be(43000 + 7000);
        (await f.Quote(f.Line("EXTERIOR", f.Signature.Id, addOns: [new QuoteAddOnRequest(f.Wreath.Id, 3)]))).Lines![0].Subtotal.Should().Be(43000 + 13500);
    }

    [Fact]
    public async Task Quote_WhenNoTierGiven_ShouldUseTheMiddleTier()
    {
        var f = new Fixture();

        var r = await f.Svc.QuoteAsync(f.Account, new QuoteRequest([new QuoteLineRequest(f.Package.Id, "INTERIOR", null, null, [f.Living, f.Living, f.Living], null, null)]));

        r.Lines![0].Tier.Should().Be("SIGNATURE");
        r.Lines[0].Subtotal.Should().Be(56000);
    }

    // ---- AC-041: add-ons priced separately, max quantity ----
    [Fact]
    public async Task Quote_WhenAddOnAboveMax_ShouldBeRejected()
    {
        var f = new Fixture();

        var r = await f.Quote(f.Line(addOns: [new QuoteAddOnRequest(f.Wreath.Id, 4)]));

        r.Outcome.Should().Be(QuoteOutcome.Rejected);
        r.Code.Should().Be("ADDON_ABOVE_MAX");
        f.Quotes.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Quote_WhenAddOnNotAllowedOrRetired_ShouldBeRejected(bool retired)
    {
        var f = new Fixture();
        var id = retired ? f.Retired.Id : Guid.NewGuid();

        var r = await f.Quote(f.Line(addOns: [new QuoteAddOnRequest(id, 1)]));

        r.Code.Should().Be("ADDON_NOT_ALLOWED");
    }

    [Fact]
    public async Task Quote_WhenAddOnQuantityZeroOrDuplicated_ShouldBeInvalid()
    {
        var f = new Fixture();

        (await f.Quote(f.Line(addOns: [new QuoteAddOnRequest(f.Wreath.Id, 0)]))).Outcome.Should().Be(QuoteOutcome.Invalid);
        var dup = await f.Quote(f.Line(addOns: [new QuoteAddOnRequest(f.Wreath.Id, 1), new QuoteAddOnRequest(f.Wreath.Id, 1)]));
        dup.Errors.Should().ContainKey("lines[0].addOns");
    }

    [Fact]
    public async Task Quote_WhenAddOnShapeIncomplete_ShouldBeInvalid()
    {
        var f = new Fixture();

        var r = await f.Svc.QuoteAsync(f.Account, new QuoteRequest([new QuoteLineRequest(f.Package.Id, "EXTERIOR", null, null, null, null, [new QuoteAddOnRequest(null, 1)])]));

        r.Errors.Should().ContainKey("lines[0].addOns");
    }

    // ---- errors ----
    [Theory]
    [InlineData(null, "PART_REQUIRED", 3)]
    [InlineData("NONE", "PART_REQUIRED", 3)]
    [InlineData("INTERIOR", "ROOMS_BELOW_DEFAULT", 2)]
    [InlineData("BOTH", "ROOMS_ABOVE_MAX", 6)]
    public async Task Quote_WhenRulesBroken_ShouldReturnContractCode(string? scope, string code, int rooms)
    {
        var f = new Fixture();

        var r = await f.Quote(f.Line(scope, rooms: rooms));

        r.Outcome.Should().Be(QuoteOutcome.Rejected);
        r.Code.Should().Be(code);
    }

    [Fact]
    public async Task Quote_WhenPackageDraftOrUnknown_ShouldReturnPackageNotAvailable()
    {
        var draft = new Fixture(publish: false);
        (await draft.Quote(draft.Line())).Code.Should().Be("PACKAGE_NOT_AVAILABLE");

        var f = new Fixture();
        var r = await f.Quote(new QuoteLineRequest(Guid.NewGuid(), "BOTH", null, 3, [], [], null));
        r.Code.Should().Be("PACKAGE_NOT_AVAILABLE");
    }

    [Fact]
    public async Task Quote_WhenTierUnknown_ShouldBeInvalid()
    {
        var f = new Fixture();
        var unpriced = Tier.Create("PREMIUM", "Premium", null, null);

        var r = await f.Quote(f.Line(tier: unpriced.Id));

        r.Outcome.Should().Be(QuoteOutcome.Invalid); // unknown tier id
        r.Errors.Should().ContainKey("lines[0].tierId");
    }

    [Fact]
    public async Task Quote_WhenRoomTypesOrAreasUnknown_ShouldBeInvalid()
    {
        var f = new Fixture();

        var rooms = await f.Quote(f.Line(roomTypes: [f.Living, f.Living]));
        var foreign = await f.Quote(f.Line(roomTypes: [f.Living, f.Living, Guid.NewGuid()]));
        var areas = await f.Quote(f.Line(areas: [Guid.NewGuid()]));

        rooms.Errors.Should().ContainKey("lines[0].roomTypes");
        foreign.Errors.Should().ContainKey("lines[0].roomTypes");
        areas.Errors.Should().ContainKey("lines[0].areas");
    }

    [Fact]
    public async Task Quote_WhenRequestEmptyOrTooLarge_ShouldBeInvalid()
    {
        var f = new Fixture();

        (await f.Svc.QuoteAsync(f.Account, null)).Errors.Should().ContainKey("lines");
        (await f.Svc.QuoteAsync(f.Account, new QuoteRequest([]))).Errors.Should().ContainKey("lines");
        (await f.Svc.QuoteAsync(f.Account, new QuoteRequest(Enumerable.Repeat(f.Line(), QuoteCalculatorService.MaxLines + 1).ToList()))).Errors.Should().ContainKey("lines");
        (await f.Svc.QuoteAsync(f.Account, new QuoteRequest([new QuoteLineRequest(null, "BOTH", null, null, null, null, null)]))).Errors.Should().ContainKey("lines[0].packageId");
    }

    [Fact]
    public async Task Quote_WhenSeveralLines_ShouldSumSubtotals()
    {
        var f = new Fixture();

        var r = await f.Quote(f.Line("INTERIOR"), f.Line("EXTERIOR"));

        r.Lines.Should().HaveCount(2);
        r.Lines![0].LineId.Should().Be("L1");
        r.Quote!.SubtotalMinor.Should().Be(56000 + 43000);
    }

    // ---- stored quotes ----
    [Fact]
    public async Task Get_ShouldReturnOwnStoredQuoteUntilItExpires()
    {
        var f = new Fixture();
        var id = (await f.Quote(f.Line())).Quote!.Id;

        var same = await f.Svc.GetAsync(f.Account, id);
        same!.Outcome.Should().Be(QuoteOutcome.Ok);
        same.Lines![0].Subtotal.Should().Be(99000);

        (await f.Svc.GetAsync(Guid.NewGuid(), id)).Should().BeNull();
        (await f.Svc.GetAsync(f.Account, "q_missing")).Should().BeNull();
        (await f.Svc.GetAsync(f.Account, " ")).Should().BeNull();

        f.Clock = Now.AddMinutes(PackageQuote.LifetimeMinutes + 1);
        (await f.Svc.GetAsync(f.Account, id))!.Code.Should().Be("QUOTE_EXPIRED");
    }

    // ---- domain ----
    [Fact]
    public void Issue_ShouldExpireAfterFifteenMinutesAndRejectBadInput()
    {
        var q = PackageQuote.Issue(Guid.NewGuid(), "pv_x", 100, "[]", Now);

        q.IsExpired(Now.AddMinutes(14)).Should().BeFalse();
        q.IsExpired(Now.AddMinutes(15)).Should().BeTrue();
        FluentActions.Invoking(() => PackageQuote.Issue(Guid.Empty, "pv", 1, "[]", Now)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => PackageQuote.Issue(Guid.NewGuid(), "pv", -1, "[]", Now)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Constructor_WhenDependencyMissing_ShouldThrow()
    {
        FluentActions.Invoking(() => new QuoteCalculatorService(null!, Substitute.For<IPackageRepository>(), Substitute.For<ITierRepository>(),
            Substitute.For<ICatalogItemRepository>())).Should().Throw<ArgumentNullException>();
    }
}
