using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminCatalog;
using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;

namespace Spark.Application.Tests.Packages;

public class PackageServiceTests
{
    private sealed class FakeRepo : IPackageRepository
    {
        public Dictionary<Guid, Package> Packages { get; } = [];
        public List<PackageAuditEntry> Audit { get; } = [];
        public Task<IReadOnlyList<Package>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Package>>(Packages.Values.ToList());
        public Task<Package?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Packages.GetValueOrDefault(id));
        public Task<IReadOnlyList<Package>> ListPublishedAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Package>>(Packages.Values.Where(p => p.Status == PackageStatus.Published).ToList());
        public Task AddAsync(Package p, PackageAuditEntry a, CancellationToken ct = default) { Packages[p.Id] = p; Audit.Add(a); return Task.CompletedTask; }
        public Task SaveAsync(Package p, PackageAuditEntry a, CancellationToken ct = default) { Packages[p.Id] = p; Audit.Add(a); return Task.CompletedTask; }
        public Task<IReadOnlyList<PackageRef>> PublishedUsingItemAsync(Guid id, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PackageRef>>([]);
        public Task<IReadOnlyList<PackageRef>> PublishedUsingScopeAsync(Guid id, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PackageRef>>([]);
    }

    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public FakeRepo Repo { get; } = new();
        public List<Tier> Tiers { get; } = Tier.FixedTiers.Select(f => Tier.Create(f.Code, f.DefaultName, null, null)).ToList();
        public CatalogItem Item { get; } = CatalogItem.Create("WREATH-01", "Wreath", "Door", "each", null, null, null);
        public RoomType Living { get; } = RoomType.Create(AreaKind.Interior, "Living room");
        public RoomType Porch { get; } = RoomType.Create(AreaKind.Exterior, "Porch");
        public Season Fall { get; } = Season.Create("Fall", 2026, new(2026, 8, 1), new(2026, 11, 1), new(2026, 9, 1), new(2026, 11, 15));
        public PackageService Svc { get; }

        public Fixture(bool itemActive = true, bool roomActive = true)
        {
            var tierSvc = Substitute.For<ITierService>();
            tierSvc.ListTiersAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>(Tiers));
            var cfg = Substitute.For<ITierRepository>();
            cfg.FindRoomTypeAsync(Arg.Any<Guid>(), Arg.Any<AreaKind>(), Arg.Any<CancellationToken>()).Returns(ci =>
                Task.FromResult<RoomType?>(ci.ArgAt<Guid>(0) == Living.Id && ci.ArgAt<AreaKind>(1) == AreaKind.Interior ? Living
                    : ci.ArgAt<Guid>(0) == Porch.Id && ci.ArgAt<AreaKind>(1) == AreaKind.Exterior ? Porch : null));
            var items = Substitute.For<ICatalogItemRepository>();
            items.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(ci => Task.FromResult<CatalogItem?>(ci.ArgAt<Guid>(0) == Item.Id ? Item : null));
            var seasons = Substitute.For<ISeasonRepository>();
            seasons.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(ci => Task.FromResult<Season?>(ci.ArgAt<Guid>(0) == Fall.Id ? Fall : null));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Svc = new PackageService(Repo, tierSvc, cfg, items, seasons, time);
            if (!itemActive) Item.Update("WREATH-01", "Wreath", "Door", "each", null, null, null, false);
            if (!roomActive) Living.Update("Living room", false);
        }

        public PackageInput Input(string name = "Fall Cozy Home", string collection = "Fall", int rooms = 3, int max = 8, Guid? window = null,
            string? image = "https://cdn.example.com/fall.jpg", string? alt = "Autumn porch") =>
            new(name, collection, rooms, max, window, "Cozy", image, alt);

        public async Task<Package> Draft(Guid? window = null, string? alt = "Autumn porch") =>
            (await Svc.CreateAsync(Actor, Input(window: window ?? Fall.Id, alt: alt))).Package!;

        public IReadOnlyList<ScopeDraft> InteriorScopes(params int[] tierIdx) =>
            [new(Living.Id, false, null, [new(Item.Id, (tierIdx.Length == 0 ? [0, 1, 2] : tierIdx).Select(i => new TierContentDraft(Tiers[i].Id, i + 1, "note")).ToList())])];

        public IReadOnlyList<ScopeDraft> ExteriorScopes(bool optional = false) =>
            [new(Porch.Id, optional, optional ? 4500 : null, [new(Item.Id, Tiers.Select((t, i) => new TierContentDraft(t.Id, i + 1, null)).ToList())])];

        public IReadOnlyList<PriceDraft> Prices(bool interiorExtra = true) =>
            Tiers.SelectMany((t, i) => new[]
            {
                new PriceDraft(PackagePartKind.Interior, t.Id, 39000 + i * 1000, interiorExtra ? 9500 : null, null),
                new PriceDraft(PackagePartKind.Exterior, t.Id, 29000 + i * 1000, null, null),
            }).ToList();

        public async Task<Package> Complete()
        {
            var p = await Draft();
            (await Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, InteriorScopes())).Outcome.Should().Be(PackageOutcome.Ok);
            (await Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Exterior, ExteriorScopes())).Outcome.Should().Be(PackageOutcome.Ok);
            (await Svc.SavePricesAsync(Actor, p.Id, Prices())).Outcome.Should().Be(PackageOutcome.Ok);
            return p;
        }
    }

    // ---- AC-020 / AC-022 ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Fall")]
    [InlineData("Spring")]
    [InlineData("Christmas")]
    [InlineData("Summer")]
    public async Task Create_WhenValid_ShouldSaveDraftWithTwoPartsAndAudit(string collection)
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(Actor, f.Input(collection: collection));

        r.Outcome.Should().Be(PackageOutcome.Ok);
        r.Package!.Status.Should().Be(PackageStatus.Draft);
        r.Package.Version.Should().Be(1);
        r.Package.Parts.Select(p => p.Kind).Should().BeEquivalentTo([PackagePartKind.Interior, PackagePartKind.Exterior]);
        f.Repo.Audit.Should().ContainSingle(a => a.Action == "CREATED" && a.ActorStaffId == Actor && a.PackageId == r.Package.Id);
    }

    [Theory]
    [InlineData("", "Fall", 3, 8)]
    [InlineData("Pkg", "Easter", 3, 8)]
    [InlineData("Pkg", "Fall", 0, 8)]
    [InlineData("Pkg", "Fall", 5, 4)]
    public async Task Create_WhenInvalid_ShouldReturnErrorsAndSaveNothing(string name, string collection, int rooms, int max)
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(Actor, f.Input(name, collection, rooms, max));

        r.Outcome.Should().Be(PackageOutcome.Invalid);
        r.Errors.Should().NotBeEmpty();
        f.Repo.Packages.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WhenImageWithoutAltOrUnsafeUrl_ShouldBeInvalid()
    {
        var f = new Fixture();

        (await f.Svc.CreateAsync(Actor, f.Input(alt: ""))).Errors.Should().ContainKey("imageAlt");
        (await f.Svc.CreateAsync(Actor, f.Input(image: "javascript:alert(1)"))).Errors.Should().ContainKey("imageUrl");
    }

    [Fact]
    public async Task Create_WhenSeasonWindowUnknown_ShouldBeInvalid()
    {
        var f = new Fixture();

        var r = await f.Svc.CreateAsync(Actor, f.Input(window: Guid.NewGuid()));

        r.Errors.Should().ContainKey("seasonWindowId");
    }

    [Fact]
    public async Task Update_WhenRoomCountsChange_ShouldSaveAndBumpVersion()
    {
        var f = new Fixture();
        var p = await f.Draft();

        var r = await f.Svc.UpdateAsync(Actor, p.Id, f.Input(rooms: 4, max: 10, window: f.Fall.Id));

        r.Outcome.Should().Be(PackageOutcome.Ok);
        r.Package!.DefaultRooms.Should().Be(4);
        r.Package.MaxRooms.Should().Be(10);
        r.Package.Version.Should().Be(2);
        f.Repo.Audit.Last().Action.Should().Be("UPDATED");
    }

    [Fact]
    public async Task Update_WhenMaxBelowDefault_ShouldBeInvalid()
    {
        var f = new Fixture();
        var p = await f.Draft();

        (await f.Svc.UpdateAsync(Actor, p.Id, f.Input(rooms: 5, max: 2))).Errors.Should().ContainKey("maxRooms");
    }

    [Fact]
    public async Task Update_WhenMissingPackage_ShouldReturnNotFound()
    {
        var f = new Fixture();

        (await f.Svc.UpdateAsync(Actor, Guid.NewGuid(), f.Input())).Outcome.Should().Be(PackageOutcome.NotFound);
    }

    // ---- AC-021 / AC-023 ----------------------------------------------------------------------------------------

    [Fact]
    public async Task SavePart_WhenItemsPerTier_ShouldStoreQuantitiesAndNotesPerTier()
    {
        var f = new Fixture();
        var p = await f.Draft();

        var r = await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, f.InteriorScopes());

        r.Outcome.Should().Be(PackageOutcome.Ok);
        var items = r.Package!.Part(PackagePartKind.Interior).Scopes.Single().Items;
        items.Select(i => (i.TierId, i.Quantity, i.QualityNote)).Should().BeEquivalentTo(
            f.Tiers.Select((t, i) => (t.Id, i + 1, (string?)"note")));
        r.Package.Part(PackagePartKind.Exterior).Scopes.Should().BeEmpty("each part stores its own items");
        f.Repo.Audit.Last().Action.Should().Be("PART_SAVED");
    }

    [Fact]
    public async Task SavePart_WhenReplaced_ShouldDropPreviousItems()
    {
        var f = new Fixture();
        var p = await f.Draft();
        await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, f.InteriorScopes());

        var r = await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, f.InteriorScopes(0));

        r.Package!.Part(PackagePartKind.Interior).Scopes.Single().Items.Should().ContainSingle();
    }

    [Fact]
    public async Task SavePart_WhenReferencesAreInvalid_ShouldReturnErrors()
    {
        var f = new Fixture();
        var p = await f.Draft();
        var unknownItem = new ScopeDraft(f.Living.Id, false, null, [new(Guid.NewGuid(), [new(f.Tiers[0].Id, 1, null)])]);
        var unknownTier = new ScopeDraft(f.Living.Id, false, null, [new(f.Item.Id, [new(Guid.NewGuid(), 1, null)])]);
        var wrongKind = new ScopeDraft(f.Porch.Id, false, null, []);

        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, [unknownItem])).Errors.Should().ContainKey("scopes[0].items[0].catalogItemId");
        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, [unknownTier])).Errors.Should().ContainKey("scopes[0].items[0].perTier[0].tierId");
        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, [wrongKind])).Errors.Should().ContainKey("scopes[0].refId");
    }

    [Fact]
    public async Task SavePart_WhenItemRetiredOrRoomInactive_ShouldBeRejected()
    {
        var retired = new Fixture(itemActive: false);
        var p1 = await retired.Draft();
        (await retired.Svc.SavePartAsync(Actor, p1.Id, PackagePartKind.Interior, retired.InteriorScopes())).Errors
            .Should().ContainKey("scopes[0].items[0].catalogItemId");

        var inactive = new Fixture(roomActive: false);
        var p2 = await inactive.Draft();
        (await inactive.Svc.SavePartAsync(Actor, p2.Id, PackagePartKind.Interior, inactive.InteriorScopes())).Errors.Should().ContainKey("scopes[0].refId");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task SavePart_WhenQuantityOutOfRange_ShouldBeInvalid(int quantity)
    {
        var f = new Fixture();
        var p = await f.Draft();
        var scopes = new[] { new ScopeDraft(f.Living.Id, false, null, [new(f.Item.Id, [new(f.Tiers[0].Id, quantity, null)])]) };

        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, scopes)).Errors.Should().ContainKey("scopes[0].items[0].perTier[0].quantity");
    }

    [Fact]
    public async Task SavePart_WhenQualityNoteTooLong_ShouldBeInvalid()
    {
        var f = new Fixture();
        var p = await f.Draft();
        var scopes = new[] { new ScopeDraft(f.Living.Id, false, null, [new(f.Item.Id, [new(f.Tiers[0].Id, 1, new string('x', 201))])]) };

        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, scopes)).Errors.Should().ContainKey("scopes[0].items[0].perTier[0].qualityNote");
    }

    [Fact]
    public async Task SavePart_WhenOptionalExteriorAreaWithPrice_ShouldStoreOptionalPrice()
    {
        var f = new Fixture();
        var p = await f.Draft();

        var r = await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Exterior, f.ExteriorScopes(optional: true));

        var scope = r.Package!.Part(PackagePartKind.Exterior).Scopes.Single();
        scope.Optional.Should().BeTrue();
        scope.OptionalPrice.Should().Be(4500);
    }

    [Fact]
    public async Task SavePart_WhenOptionalAreaHasNoPriceOrInteriorIsOptional_ShouldBeInvalid()
    {
        var f = new Fixture();
        var p = await f.Draft();
        var noPrice = new ScopeDraft(f.Porch.Id, true, null, []);
        var interiorOptional = new ScopeDraft(f.Living.Id, true, 100, []);

        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Exterior, [noPrice])).Errors.Should().ContainKey("scopes[0].optionalPrice");
        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, [interiorOptional])).Errors.Should().ContainKey("scopes[0].optional");
    }

    [Fact]
    public async Task SavePart_WhenDuplicateScope_ShouldBeInvalid()
    {
        var f = new Fixture();
        var p = await f.Draft();
        var s = f.InteriorScopes()[0];

        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, [s, s])).Errors.Should().ContainKey("scopes");
    }

    [Fact]
    public async Task SavePart_WhenPackageMissing_ShouldReturnNotFound()
    {
        var f = new Fixture();

        (await f.Svc.SavePartAsync(Actor, Guid.NewGuid(), PackagePartKind.Interior, [])).Outcome.Should().Be(PackageOutcome.NotFound);
    }

    // ---- AC-024 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SavePrices_WhenSavedTwice_ShouldAppendVersionedRowsAndKeepHistory()
    {
        var f = new Fixture();
        var p = await f.Draft();
        var tier = f.Tiers[0].Id;
        await f.Svc.SavePricesAsync(Actor, p.Id, [new(PackagePartKind.Interior, tier, 39000, 9500, null), new(PackagePartKind.Exterior, tier, 29000, null, null)]);
        var later = Now.AddDays(10);

        var r = await f.Svc.SavePricesAsync(Actor, p.Id, [new(PackagePartKind.Interior, tier, 41000, 9900, later)]);

        r.Outcome.Should().Be(PackageOutcome.Ok);
        r.Package!.Prices.Should().HaveCount(3);
        r.Package.Prices.Where(x => x.Part == PackagePartKind.Interior).Select(x => x.Version).Should().Equal(1, 2);
        r.Package.PriceAt(PackagePartKind.Interior, tier, Now.AddDays(1))!.BasePrice.Should().Be(39000, "the new row is not effective yet");
        r.Package.PriceAt(PackagePartKind.Interior, tier, later)!.BasePrice.Should().Be(41000);
        r.Package.PriceAt(PackagePartKind.Interior, tier, Now.AddDays(-1)).Should().BeNull();
        r.Package.PriceAt(PackagePartKind.Exterior, tier, Now)!.BasePrice.Should().Be(29000, "interior and exterior are separate rows");
        f.Repo.Audit.Last().Action.Should().Be("PRICES_SAVED");
    }

    [Fact]
    public async Task SavePrices_WhenInvalid_ShouldReturnErrors()
    {
        var f = new Fixture();
        var p = await f.Draft();
        var t = f.Tiers[0].Id;

        (await f.Svc.SavePricesAsync(Actor, p.Id, [new(PackagePartKind.Interior, t, 0, null, null)])).Errors.Should().ContainKey("[0].basePrice");
        (await f.Svc.SavePricesAsync(Actor, p.Id, [new(PackagePartKind.Exterior, t, 100, 5, null)])).Errors.Should().ContainKey("[0].extraRoomPrice");
        (await f.Svc.SavePricesAsync(Actor, p.Id, [new(PackagePartKind.Interior, Guid.NewGuid(), 100, 5, null)])).Errors.Should().ContainKey("[0].tierId");
        (await f.Svc.SavePricesAsync(Actor, p.Id, [])).Errors.Should().ContainKey("prices");
        (await f.Svc.SavePricesAsync(Actor, p.Id, [new(PackagePartKind.Interior, t, 1, null, null), new(PackagePartKind.Interior, t, 2, null, null)]))
            .Errors.Should().ContainKey("prices");
        (await f.Svc.SavePricesAsync(Actor, Guid.NewGuid(), [new(PackagePartKind.Interior, t, 1, null, null)])).Outcome.Should().Be(PackageOutcome.NotFound);
    }

    // ---- AC-025 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Publish_WhenComplete_ShouldPublishAndAppearInCatalog()
    {
        var f = new Fixture();
        var p = await f.Complete();

        var r = await f.Svc.PublishAsync(Actor, p.Id);

        r.Outcome.Should().Be(PackageOutcome.Ok);
        r.Package!.Status.Should().Be(PackageStatus.Published);
        (await f.Svc.ListPublishedAsync()).Should().ContainSingle(x => x.Id == p.Id);
        f.Repo.Audit.Last().Action.Should().Be("PUBLISHED");
    }

    [Fact]
    public async Task Publish_WhenNothingConfigured_ShouldRefuseWithMissingList()
    {
        var f = new Fixture();
        var p = await f.Draft();
        p = (await f.Svc.UpdateAsync(Actor, p.Id, f.Input(image: null, alt: null))).Package!;

        var r = await f.Svc.PublishAsync(Actor, p.Id);

        r.Outcome.Should().Be(PackageOutcome.Incomplete);
        r.Missing.Should().Contain("Interior: items for Essential").And.Contain("Exterior: items for Premium")
            .And.Contain("Interior: price for Signature").And.Contain("Image alt text").And.Contain("Seasonal window");
        (await f.Svc.ListPublishedAsync()).Should().BeEmpty();
        p.Status.Should().Be(PackageStatus.Draft);
    }

    [Fact]
    public async Task Publish_WhenOneTierHasNoItemsOrExtraRoomPriceMissing_ShouldNameTheGap()
    {
        var f = new Fixture();
        var p = await f.Draft();
        await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, f.InteriorScopes(0, 1));
        await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Exterior, f.ExteriorScopes());
        await f.Svc.SavePricesAsync(Actor, p.Id, f.Prices(interiorExtra: false));

        var r = await f.Svc.PublishAsync(Actor, p.Id);

        r.Missing.Should().Contain("Interior: items for Premium").And.Contain("Interior: extra-room price for Essential");
        r.Missing.Should().NotContain(m => m.StartsWith("Exterior"));
    }

    [Fact]
    public async Task Publish_WhenWindowIsForAnotherCollection_ShouldBeRefused()
    {
        var f = new Fixture();
        var p = await f.Complete();
        await f.Svc.UpdateAsync(Actor, p.Id, f.Input(collection: "Spring", window: f.Fall.Id));

        var r = await f.Svc.PublishAsync(Actor, p.Id);

        r.Missing.Should().ContainSingle(m => m.StartsWith("Seasonal window"));
    }

    [Fact]
    public async Task Publish_WhenAlreadyPublishedOrRetiredOrMissing_ShouldNotBeAllowed()
    {
        var f = new Fixture();
        var p = await f.Complete();
        await f.Svc.PublishAsync(Actor, p.Id);

        (await f.Svc.PublishAsync(Actor, p.Id)).Outcome.Should().Be(PackageOutcome.InvalidState);
        await f.Svc.RetireAsync(Actor, p.Id);
        (await f.Svc.PublishAsync(Actor, p.Id)).Outcome.Should().Be(PackageOutcome.InvalidState);
        (await f.Svc.PublishAsync(Actor, Guid.NewGuid())).Outcome.Should().Be(PackageOutcome.NotFound);
    }

    [Fact]
    public async Task Edit_WhenPublishedPackageWouldBecomeIncomplete_ShouldBeRefusedWithoutSaving()
    {
        var f = new Fixture();
        var p = await f.Complete();
        await f.Svc.PublishAsync(Actor, p.Id);
        var auditCount = f.Repo.Audit.Count;

        var r = await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, f.InteriorScopes(0));

        r.Outcome.Should().Be(PackageOutcome.Incomplete);
        r.Missing.Should().Contain("Interior: items for Signature");
        f.Repo.Audit.Should().HaveCount(auditCount);
    }

    [Fact]
    public async Task Edit_WhenPublishedPackageStaysComplete_ShouldCreateNewVersion()
    {
        var f = new Fixture();
        var p = await f.Complete();
        var published = (await f.Svc.PublishAsync(Actor, p.Id)).Package!;
        var before = published.Version;

        var r = await f.Svc.SavePricesAsync(Actor, p.Id, [new(PackagePartKind.Exterior, f.Tiers[2].Id, 99000, null, null)]);

        r.Outcome.Should().Be(PackageOutcome.Ok);
        r.Package!.Version.Should().Be(before + 1);
        r.Package.Status.Should().Be(PackageStatus.Published);
    }

    // ---- AC-026 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Retire_WhenPublished_ShouldHideFromCatalogAndStopBeingOrderable()
    {
        var f = new Fixture();
        var p = await f.Complete();
        await f.Svc.PublishAsync(Actor, p.Id);

        var r = await f.Svc.RetireAsync(Actor, p.Id);

        r.Outcome.Should().Be(PackageOutcome.Ok);
        r.Package!.Status.Should().Be(PackageStatus.Retired);
        r.Package.IsOrderable.Should().BeFalse();
        (await f.Svc.ListPublishedAsync()).Should().BeEmpty();
        (await f.Svc.GetAsync(p.Id))!.Status.Should().Be(PackageStatus.Retired, "reports and confirmed orders can still read it");
        (await f.Svc.ListAsync()).Should().ContainSingle();
        f.Repo.Audit.Last().Action.Should().Be("RETIRED");
    }

    [Fact]
    public async Task Retire_WhenDraftRetiredOrMissing_ShouldNotBeAllowed()
    {
        var f = new Fixture();
        var p = await f.Draft();

        (await f.Svc.RetireAsync(Actor, p.Id)).Outcome.Should().Be(PackageOutcome.InvalidState);
        (await f.Svc.RetireAsync(Actor, Guid.NewGuid())).Outcome.Should().Be(PackageOutcome.NotFound);
    }

    [Fact]
    public async Task Edit_WhenRetired_ShouldBeRefused()
    {
        var f = new Fixture();
        var p = await f.Complete();
        await f.Svc.PublishAsync(Actor, p.Id);
        await f.Svc.RetireAsync(Actor, p.Id);

        (await f.Svc.UpdateAsync(Actor, p.Id, f.Input())).Outcome.Should().Be(PackageOutcome.InvalidState);
        (await f.Svc.SavePartAsync(Actor, p.Id, PackagePartKind.Interior, f.InteriorScopes())).Outcome.Should().Be(PackageOutcome.InvalidState);
        (await f.Svc.SavePricesAsync(Actor, p.Id, f.Prices())).Outcome.Should().Be(PackageOutcome.InvalidState);
    }

    [Fact]
    public void Constructor_WhenDependencyNull_ShouldThrow()
    {
        var act = () => new PackageService(null!, Substitute.For<ITierService>(), Substitute.For<ITierRepository>(),
            Substitute.For<ICatalogItemRepository>(), Substitute.For<ISeasonRepository>());

        act.Should().Throw<ArgumentNullException>();
    }
}
