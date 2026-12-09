using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminCatalog;
using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;

namespace Spark.Application.Tests.Catalog;

public class PackageCatalogServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public List<Tier> Tiers { get; } = Tier.FixedTiers.Select(f => Tier.Create(f.Code, f.DefaultName, "Tier " + f.DefaultName, "Rules")).ToList();
        public CatalogItem Item { get; } = CatalogItem.Create("WREATH-01", "Wreath", "Door", "each", null, null, null);
        public RoomType Living { get; } = RoomType.Create(AreaKind.Interior, "Living room");
        public RoomType Bedroom { get; } = RoomType.Create(AreaKind.Interior, "Bedroom");
        public RoomType Porch { get; } = RoomType.Create(AreaKind.Exterior, "Porch");
        public RoomType Yard { get; } = RoomType.Create(AreaKind.Exterior, "Yard");
        public Season FallOpen { get; } = Season.Create("Fall", 2026, new(2026, 8, 1), new(2026, 11, 1), new(2026, 9, 1), new(2026, 11, 15));
        public Season SpringClosed { get; } = Season.Create("Spring", 2026, new(2026, 1, 1), new(2026, 3, 1), new(2026, 3, 15), new(2026, 5, 1));
        public List<Package> Published { get; } = [];
        public AddOn AddOn { get; }
        public PackageCatalogService Svc { get; }

        public Fixture()
        {
            AddOn = AddOn.Create(Item.Id, 1500, 4, []);
            var packages = Substitute.For<IPackageService>();
            packages.ListPublishedAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<Package>>(Published.ToList()));
            var seasons = Substitute.For<ISeasonRepository>();
            seasons.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Season>>([FallOpen, SpringClosed]));
            var cfg = Substitute.For<ITierRepository>();
            cfg.ListTiersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>(Tiers));
            cfg.ListRoomTypesAsync(AreaKind.Interior, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([Living, Bedroom]));
            cfg.ListRoomTypesAsync(AreaKind.Exterior, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([Porch, Yard]));
            cfg.AddOnsAllowedForPackageAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<AddOn>>([AddOn]));
            var items = Substitute.For<ICatalogItemRepository>();
            items.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(ci => Task.FromResult<CatalogItem?>(ci.ArgAt<Guid>(0) == Item.Id ? Item : null));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Svc = new PackageCatalogService(packages, seasons, cfg, items, time);
        }

        /// <summary>A complete published package; extra interior and exterior scopes make filter tests possible.</summary>
        public Package Publish(string name, string collection, Season? window, string? description = "Cozy", bool bedroom = false, bool yardOptional = false)
        {
            var p = Package.Create(name, collection, 3, 8, window?.Id, description, "https://cdn.example.com/p.jpg", "Porch with wreath");
            var interior = new List<ScopeDraft> { Scope(Living.Id, false) };
            if (bedroom) interior.Add(Scope(Bedroom.Id, false));
            p.ReplacePart(PackagePartKind.Interior, interior);
            var exterior = new List<ScopeDraft> { Scope(Porch.Id, false) };
            if (yardOptional) exterior.Add(new ScopeDraft(Yard.Id, true, 4500, Items()));
            p.ReplacePart(PackagePartKind.Exterior, exterior);
            p.SetPrices(Tiers.SelectMany((t, i) => new[]
            {
                new PriceDraft(PackagePartKind.Interior, t.Id, 39000 + i * 10000, 9500 + i * 1000, Now.AddDays(-30)),
                new PriceDraft(PackagePartKind.Exterior, t.Id, 29000 + i * 10000, null, Now.AddDays(-30)),
            }).ToList(), Now.AddDays(-30));
            p.Publish();
            Published.Add(p);
            return p;
        }

        private ScopeDraft Scope(Guid refId, bool optional) => new(refId, optional, null, Items());

        private List<ItemDraft> Items() =>
            [new(Item.Id, Tiers.Select((t, i) => new TierContentDraft(t.Id, i + 1, "Quality " + t.Name)).ToList())];
    }

    // ---- AC-028 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_WhenPublishedInOpenWindow_ShouldShowNameImageFromPricesAndTiers()
    {
        var f = new Fixture();
        var p = f.Publish("Fall Cozy Home", "Fall", f.FallOpen);

        var list = await f.Svc.ListAsync(new PackageCatalogFilter());

        var e = list.Should().ContainSingle().Subject;
        e.Id.Should().Be(p.Id);
        e.Name.Should().Be("Fall Cozy Home");
        e.ImageUrl.Should().Be("https://cdn.example.com/p.jpg");
        e.AltText.Should().Be("Porch with wreath");
        e.FromPrice.Interior.Should().Be(39000);
        e.FromPrice.Exterior.Should().Be(29000);
        e.Tiers.Should().Equal("Essential", "Signature", "Premium");
        e.InteriorItems.Should().Equal("Wreath");
    }

    [Fact]
    public async Task List_WhenWindowClosedOrMissing_ShouldNotShowPackage()
    {
        var f = new Fixture();
        f.Publish("Spring Blossom", "Spring", f.SpringClosed);
        f.Publish("No Window", "Fall", null);
        f.Publish("Wrong Collection", "Summer", f.FallOpen);

        (await f.Svc.ListAsync(new PackageCatalogFilter())).Should().BeEmpty();
    }

    [Fact]
    public async Task List_WhenWindowOpensOrClosesToday_ShouldIncludeBoundaryDays()
    {
        var f = new Fixture();
        var opensToday = Season.Create("Fall", 2026, new(2026, 10, 1), new(2026, 12, 1), new(2026, 10, 15), new(2026, 12, 20));
        var closesToday = Season.Create("Summer", 2026, new(2026, 5, 1), new(2026, 10, 1), new(2026, 6, 1), new(2026, 8, 31));
        var seasons = Substitute.For<ISeasonRepository>();
        seasons.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Season>>([opensToday, closesToday]));
        var packages = Substitute.For<IPackageService>();
        f.Publish("A", "Fall", opensToday);
        f.Publish("B", "Summer", closesToday);
        packages.ListPublishedAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Package>>(f.Published));
        var cfg = Substitute.For<ITierRepository>();
        cfg.ListTiersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>(f.Tiers));
        cfg.ListRoomTypesAsync(Arg.Any<AreaKind>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([]));
        var time = Substitute.For<TimeProvider>();
        time.GetUtcNow().Returns(Now);
        var svc = new PackageCatalogService(packages, seasons, cfg, Substitute.For<ICatalogItemRepository>(), time);

        (await svc.ListAsync(new PackageCatalogFilter())).Select(e => e.Name).Should().BeEquivalentTo("A", "B");
    }

    [Fact]
    public async Task List_WhenPackagesInSeveralCollections_ShouldOrderByCollectionThenName()
    {
        var f = new Fixture();
        var summer = Season.Create("Summer", 2026, new(2026, 8, 1), new(2026, 11, 1), new(2026, 9, 1), new(2026, 11, 15));
        var seasons = Substitute.For<ISeasonRepository>();
        seasons.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Season>>([f.FallOpen, summer]));
        f.Publish("Zeta", "Fall", f.FallOpen);
        f.Publish("Alpha", "Fall", f.FallOpen);
        f.Publish("Coastal", "Summer", summer);
        var packages = Substitute.For<IPackageService>();
        packages.ListPublishedAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Package>>(f.Published));
        var cfg = Substitute.For<ITierRepository>();
        cfg.ListTiersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>(f.Tiers));
        cfg.ListRoomTypesAsync(Arg.Any<AreaKind>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>([]));
        var time = Substitute.For<TimeProvider>();
        time.GetUtcNow().Returns(Now);
        var svc = new PackageCatalogService(packages, seasons, cfg, Substitute.For<ICatalogItemRepository>(), time);

        (await svc.ListAsync(new PackageCatalogFilter())).Select(e => e.Name).Should().Equal("Alpha", "Zeta", "Coastal");
    }

    [Fact]
    public void Ctor_WhenDependencyNull_ShouldThrow()
    {
        var act = () => new PackageCatalogService(null!, Substitute.For<ISeasonRepository>(), Substitute.For<ITierRepository>(), Substitute.For<ICatalogItemRepository>());
        act.Should().Throw<ArgumentNullException>();
    }

    // ---- AC-029 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_WhenFilteredBySeasonAndCollection_ShouldReturnOnlyMatching()
    {
        var f = new Fixture();
        f.Publish("Fall Cozy Home", "Fall", f.FallOpen);

        (await f.Svc.ListAsync(new PackageCatalogFilter(Season: "fall"))).Should().HaveCount(1);
        (await f.Svc.ListAsync(new PackageCatalogFilter(Collection: "Spring"))).Should().BeEmpty();
        (await f.Svc.ListAsync(new PackageCatalogFilter(Season: "Summer"))).Should().BeEmpty();
    }

    [Fact]
    public async Task List_WhenFilteredByRoomTypeAndExteriorArea_ShouldMatchNameOrId()
    {
        var f = new Fixture();
        f.Publish("Plain", "Fall", f.FallOpen);
        var rich = f.Publish("Rich", "Fall", f.FallOpen, bedroom: true, yardOptional: true);

        (await f.Svc.ListAsync(new PackageCatalogFilter(RoomType: "bedroom"))).Select(e => e.Id).Should().Equal(rich.Id);
        (await f.Svc.ListAsync(new PackageCatalogFilter(RoomType: f.Living.Id.ToString()))).Should().HaveCount(2);
        (await f.Svc.ListAsync(new PackageCatalogFilter(ExteriorArea: "Yard"))).Select(e => e.Id).Should().Equal(rich.Id);
        (await f.Svc.ListAsync(new PackageCatalogFilter(ExteriorArea: "Garage"))).Should().BeEmpty();
    }

    [Fact]
    public async Task List_WhenFilteredByStyle_ShouldMatchNameDescriptionOrCollection()
    {
        var f = new Fixture();
        f.Publish("Fall Cozy Home", "Fall", f.FallOpen, description: "Warm harvest tones");

        (await f.Svc.ListAsync(new PackageCatalogFilter(Style: "harvest"))).Should().HaveCount(1);
        (await f.Svc.ListAsync(new PackageCatalogFilter(Style: "COZY"))).Should().HaveCount(1);
        (await f.Svc.ListAsync(new PackageCatalogFilter(Style: "minimalist"))).Should().BeEmpty();
    }

    [Fact]
    public async Task List_WhenFiltersCombined_ShouldRequireAllToMatch()
    {
        var f = new Fixture();
        f.Publish("Rich", "Fall", f.FallOpen, bedroom: true);

        (await f.Svc.ListAsync(new PackageCatalogFilter(Season: "Fall", RoomType: "Bedroom", Style: "rich"))).Should().HaveCount(1);
        (await f.Svc.ListAsync(new PackageCatalogFilter(Season: "Fall", RoomType: "Bedroom", ExteriorArea: "Yard"))).Should().BeEmpty();
    }

    [Fact]
    public async Task List_WhenScopeInteriorOrExterior_ShouldKeepPackagesWithThatPart()
    {
        var f = new Fixture();
        f.Publish("Both", "Fall", f.FallOpen);

        (await f.Svc.ListAsync(new PackageCatalogFilter(Scope: CatalogScope.Interior))).Should().HaveCount(1);
        (await f.Svc.ListAsync(new PackageCatalogFilter(Scope: CatalogScope.Exterior))).Should().HaveCount(1);
    }

    // ---- AC-030 / AC-031 ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Get_WhenBookable_ShouldReturnBothPartsWithItemsPerTierPricesAddOnsAndRestrictions()
    {
        var f = new Fixture();
        var p = f.Publish("Fall Cozy Home", "Fall", f.FallOpen, yardOptional: true);

        var d = await f.Svc.GetAsync(p.Id);

        d.Should().NotBeNull();
        d!.DefaultRooms.Should().Be(3);
        d.MaxRooms.Should().Be(8);
        d.AltText.Should().Be("Porch with wreath");
        d.Tiers.Select(t => t.Name).Should().Equal("Essential", "Signature", "Premium");
        d.Parts.Select(x => x.Kind).Should().Equal("INTERIOR", "EXTERIOR");
        var interior = d.Parts[0];
        var item = interior.Scopes.Should().ContainSingle().Subject.Items.Should().ContainSingle().Subject;
        item.Name.Should().Be("Wreath");
        item.PerTier.Select(t => t.Quantity).Should().Equal(1, 2, 3);
        item.PerTier.Select(t => t.QualityNote).Should().Equal("Quality Essential", "Quality Signature", "Quality Premium");
        interior.Prices.Select(x => x.BasePrice).Should().Equal(39000, 49000, 59000);
        interior.Prices.Select(x => x.ExtraRoomPrice).Should().Equal(9500, 10500, 11500);
        d.Parts[1].Prices.Select(x => x.ExtraRoomPrice).Should().AllBeEquivalentTo((long?)null);
        d.Parts[1].Scopes.Should().Contain(s => s.Name == "Yard" && s.Optional && s.OptionalPrice == 4500);
        d.AddOns.Should().ContainSingle(a => a.Name == "Wreath" && a.Price == 1500 && a.MaxQuantity == 4);
        d.Restrictions.Should().Contain(r => r.Contains("at most 8 rooms")).And.Contain(r => r.Contains("Yard is an optional"));
    }

    [Fact]
    public async Task Get_WhenUnknownOrOutOfWindow_ShouldReturnNull()
    {
        var f = new Fixture();
        var closed = f.Publish("Spring Blossom", "Spring", f.SpringClosed);

        (await f.Svc.GetAsync(closed.Id)).Should().BeNull();
        (await f.Svc.GetAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task Get_WhenPackageIsDraftOrRetired_ShouldReturnNull()
    {
        var f = new Fixture();
        var retired = f.Publish("Old", "Fall", f.FallOpen);
        retired.Retire();
        // The published query never returns draft or retired packages; the fake mirrors that.
        f.Published.Remove(retired);

        (await f.Svc.GetAsync(retired.Id)).Should().BeNull();
        (await f.Svc.ListAsync(new PackageCatalogFilter())).Should().BeEmpty();
    }

    // ---- invariants ---------------------------------------------------------------------------------------------

    [Fact]
    public void Rules_IsBookable_ShouldRejectNonPublishedPackage()
    {
        var f = new Fixture();
        var draft = Package.Create("Draft", "Fall", 3, 8, f.FallOpen.Id, null, null, null);

        PackageCatalogRules.IsBookable(draft, f.FallOpen, new DateOnly(2026, 10, 1)).Should().BeFalse();
    }

    [Fact]
    public void Rules_StartingPrice_WhenNoPriceInForce_ShouldBeNull()
    {
        var f = new Fixture();
        var p = Package.Create("No price", "Fall", 3, 8, f.FallOpen.Id, null, null, null);

        PackageCatalogRules.StartingPrice(p, PackagePartKind.Interior, Now).Should().BeNull();
    }
}
