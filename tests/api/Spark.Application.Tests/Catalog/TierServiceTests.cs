using FluentAssertions;
using Spark.Application.Catalog;
using Spark.Domain.Catalog;

namespace Spark.Application.Tests.Catalog;

public class TierServiceTests
{
    private sealed class FakeRepo : ITierRepository
    {
        public List<Tier> Tiers { get; } = [];
        public List<RoomType> Rooms { get; } = [];
        public List<AddOn> AddOns { get; } = [];
        public List<CatalogItem> Items { get; } = [];
        public List<CatalogConfigAuditEntry> Audit { get; } = [];
        public Dictionary<Guid, List<PackageRef>> RoomUsage { get; } = [];

        public Task<IReadOnlyList<Tier>> ListTiersAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Tier>>(Tiers.ToList());
        public Task<Tier?> FindTierAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Tiers.FirstOrDefault(t => t.Id == id));
        public Task AddTiersAsync(IReadOnlyList<(Tier Tier, CatalogConfigAuditEntry Audit)> tiers, CancellationToken ct = default)
        { foreach (var (t, a) in tiers) { Tiers.Add(t); Audit.Add(a); } return Task.CompletedTask; }
        public Task SaveTierAsync(Tier t, CatalogConfigAuditEntry a, CancellationToken ct = default) { Audit.Add(a); return Task.CompletedTask; }

        public Task<IReadOnlyList<RoomType>> ListRoomTypesAsync(AreaKind kind, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RoomType>>(Rooms.Where(r => r.Kind == kind).ToList());
        public Task<RoomType?> FindRoomTypeAsync(Guid id, AreaKind kind, CancellationToken ct = default) =>
            Task.FromResult(Rooms.FirstOrDefault(r => r.Id == id && r.Kind == kind));
        public Task<bool> RoomTypeNameExistsAsync(AreaKind kind, string name, Guid? exceptId, CancellationToken ct = default) =>
            Task.FromResult(Rooms.Any(r => r.Kind == kind && r.Id != exceptId && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)));
        public Task AddRoomTypeAsync(RoomType r, CatalogConfigAuditEntry a, CancellationToken ct = default) { Rooms.Add(r); Audit.Add(a); return Task.CompletedTask; }
        public Task SaveRoomTypeAsync(RoomType r, CatalogConfigAuditEntry a, CancellationToken ct = default) { Audit.Add(a); return Task.CompletedTask; }
        public Task<IReadOnlyList<PackageRef>> PublishedPackagesUsingRoomTypeAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PackageRef>>(RoomUsage.GetValueOrDefault(id) ?? []);

        public Task<IReadOnlyList<AddOn>> ListAddOnsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AddOn>>(AddOns.ToList());
        public Task<AddOn?> FindAddOnAsync(Guid id, CancellationToken ct = default) => Task.FromResult(AddOns.FirstOrDefault(a => a.Id == id));
        public Task<CatalogItem?> FindCatalogItemAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
        public Task<bool> AddOnExistsForItemAsync(Guid itemId, Guid? exceptId, CancellationToken ct = default) =>
            Task.FromResult(AddOns.Any(a => a.CatalogItemId == itemId && a.Id != exceptId));
        public Task AddAddOnAsync(AddOn a, CatalogConfigAuditEntry au, CancellationToken ct = default) { AddOns.Add(a); Audit.Add(au); return Task.CompletedTask; }
        public Task SaveAddOnAsync(AddOn a, CatalogConfigAuditEntry au, CancellationToken ct = default) { Audit.Add(au); return Task.CompletedTask; }
        public Task<IReadOnlyList<AddOn>> AddOnsAllowedForPackageAsync(Guid packageId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AddOn>>(AddOns.Where(a => a.IsAllowedFor(packageId)).ToList());
    }

    private static readonly Guid Actor = Guid.NewGuid();

    private static (TierService, FakeRepo) Build()
    {
        var repo = new FakeRepo();
        return (new TierService(repo), repo);
    }

    private static CatalogItem NewItem(FakeRepo repo, string sku = "LIGHT-1", bool active = true)
    {
        var item = CatalogItem.Create(sku, "Light timer", "Lighting", "each", null, null, null);
        if (!active) item.Update(sku, "Light timer", "Lighting", "each", null, null, null, false);
        repo.Items.Add(item);
        return item;
    }

    // ---- AC-017 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ListTiers_WhenNoneStored_ShouldCreateEssentialSignaturePremiumInOrderAndAudit()
    {
        var (svc, repo) = Build();

        var tiers = await svc.ListTiersAsync(Actor);

        tiers.Select(t => t.Name).Should().Equal("Essential", "Signature", "Premium");
        tiers.Select(t => t.Code).Should().Equal("ESSENTIAL", "SIGNATURE", "PREMIUM");
        repo.Audit.Should().HaveCount(3).And.OnlyContain(a => a.Action == "CREATED" && a.ActorStaffId == Actor && a.EntityType == "TIER");
        (await svc.ListTiersAsync(Actor)).Should().HaveCount(3);
        repo.Audit.Should().HaveCount(3);
    }

    [Fact]
    public async Task UpdateTier_WhenValid_ShouldSaveFieldsBumpVersionAndAudit()
    {
        var (svc, repo) = Build();
        var tier = (await svc.ListTiersAsync(Actor))[1];

        var r = await svc.UpdateTierAsync(Actor, tier.Id, new TierInput("Signature Plus", "More items", "Upgraded greenery"));

        r.Outcome.Should().Be(ConfigOutcome.Ok);
        r.Value!.Name.Should().Be("Signature Plus");
        r.Value.QualityRules.Should().Be("Upgraded greenery");
        r.Value.Code.Should().Be("SIGNATURE");
        r.Value.Version.Should().Be(2);
        repo.Audit.Last().Action.Should().Be("UPDATED");
    }

    [Fact]
    public async Task UpdateTier_WhenInvalidDuplicateNameOrUnknown_ShouldRejectWithoutSaving()
    {
        var (svc, repo) = Build();
        var tiers = await svc.ListTiersAsync(Actor);
        var audits = repo.Audit.Count;

        (await svc.UpdateTierAsync(Actor, tiers[0].Id, new TierInput(" ", null, null))).Errors.Should().ContainKey("name");
        (await svc.UpdateTierAsync(Actor, tiers[0].Id, new TierInput("x", new string('d', 501), new string('q', 1001)))).Errors
            .Should().ContainKeys("description", "qualityRules");
        (await svc.UpdateTierAsync(Actor, tiers[0].Id, new TierInput("premium", null, null))).Errors.Should().ContainKey("name");
        (await svc.UpdateTierAsync(Actor, Guid.NewGuid(), new TierInput("x", null, null))).Outcome.Should().Be(ConfigOutcome.NotFound);

        repo.Audit.Should().HaveCount(audits);
        tiers[0].Name.Should().Be("Essential");
    }

    [Fact]
    public async Task CreateTier_WhenCodeUnknownOrExisting_ShouldRejectAndOtherwiseCreate()
    {
        var (svc, repo) = Build();

        (await svc.CreateTierAsync(Actor, new TierInput("Gold", null, null, "GOLD"))).Errors.Should().ContainKey("code");
        var ok = await svc.CreateTierAsync(Actor, new TierInput("Essential", "Core", "Basic rules", " essential "));
        ok.Outcome.Should().Be(ConfigOutcome.Ok);
        ok.Value!.Code.Should().Be("ESSENTIAL");
        (await svc.CreateTierAsync(Actor, new TierInput("Again", null, null, "ESSENTIAL"))).Outcome.Should().Be(ConfigOutcome.Duplicate);
        repo.Tiers.Should().HaveCount(1);
    }

    // ---- AC-019 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task CreateRoomType_WhenValid_ShouldSaveActiveAndKeepKindsSeparate()
    {
        var (svc, repo) = Build();

        var room = await svc.CreateRoomTypeAsync(Actor, AreaKind.Interior, new RoomTypeInput("  Living room "));
        var porch = await svc.CreateRoomTypeAsync(Actor, AreaKind.Exterior, new RoomTypeInput("Living room"));

        room.Outcome.Should().Be(ConfigOutcome.Ok);
        room.Value!.Name.Should().Be("Living room");
        room.Value.Active.Should().BeTrue();
        porch.Outcome.Should().Be(ConfigOutcome.Ok);
        (await svc.ListRoomTypesAsync(AreaKind.Interior)).Should().ContainSingle();
        (await svc.ListRoomTypesAsync(AreaKind.Exterior)).Should().ContainSingle();
        repo.Audit.Select(a => a.EntityType).Should().Equal("ROOM_TYPE", "EXTERIOR_AREA");
    }

    [Fact]
    public async Task CreateRoomType_WhenBlankTooLongOrDuplicate_ShouldReject()
    {
        var (svc, _) = Build();
        await svc.CreateRoomTypeAsync(Actor, AreaKind.Interior, new RoomTypeInput("Bedroom"));

        (await svc.CreateRoomTypeAsync(Actor, AreaKind.Interior, new RoomTypeInput(""))).Errors.Should().ContainKey("name");
        (await svc.CreateRoomTypeAsync(Actor, AreaKind.Interior, new RoomTypeInput(new string('x', 61)))).Errors.Should().ContainKey("name");
        (await svc.CreateRoomTypeAsync(Actor, AreaKind.Interior, new RoomTypeInput("BEDROOM"))).Outcome.Should().Be(ConfigOutcome.Duplicate);
    }

    [Fact]
    public async Task UpdateRoomType_WhenDeactivatingUnused_ShouldDeactivateAndAuditAndReactivate()
    {
        var (svc, repo) = Build();
        var id = (await svc.CreateRoomTypeAsync(Actor, AreaKind.Exterior, new RoomTypeInput("Yard"))).Value!.Id;

        var off = await svc.UpdateRoomTypeAsync(Actor, AreaKind.Exterior, id, new RoomTypeInput("Yard", false));
        off.Value!.Active.Should().BeFalse();
        repo.Audit.Last().Action.Should().Be("DEACTIVATED");
        (await svc.UpdateRoomTypeAsync(Actor, AreaKind.Exterior, id, new RoomTypeInput("Yard", true))).Value!.Active.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateRoomType_WhenUsedByPublishedPackage_ShouldBlockDeactivationListingPackages()
    {
        var (svc, repo) = Build();
        var id = (await svc.CreateRoomTypeAsync(Actor, AreaKind.Interior, new RoomTypeInput("Hallway"))).Value!.Id;
        var pkg = Guid.NewGuid();
        repo.RoomUsage[id] = [new PackageRef(pkg, "Classic")];

        var r = await svc.UpdateRoomTypeAsync(Actor, AreaKind.Interior, id, new RoomTypeInput("Hallway", false));

        r.Outcome.Should().Be(ConfigOutcome.InUse);
        r.Packages.Should().ContainSingle(p => p.Id == pkg);
        repo.Rooms.Single().Active.Should().BeTrue();
        // renaming while still active is allowed
        (await svc.UpdateRoomTypeAsync(Actor, AreaKind.Interior, id, new RoomTypeInput("Hall"))).Outcome.Should().Be(ConfigOutcome.Ok);
    }

    [Fact]
    public async Task UpdateRoomType_WhenUnknownWrongKindOrInvalid_ShouldReject()
    {
        var (svc, _) = Build();
        var id = (await svc.CreateRoomTypeAsync(Actor, AreaKind.Interior, new RoomTypeInput("Kitchen"))).Value!.Id;

        (await svc.UpdateRoomTypeAsync(Actor, AreaKind.Interior, Guid.NewGuid(), new RoomTypeInput("x"))).Outcome.Should().Be(ConfigOutcome.NotFound);
        (await svc.UpdateRoomTypeAsync(Actor, AreaKind.Exterior, id, new RoomTypeInput("x"))).Outcome.Should().Be(ConfigOutcome.NotFound);
        (await svc.UpdateRoomTypeAsync(Actor, AreaKind.Interior, id, new RoomTypeInput(null))).Errors.Should().ContainKey("name");
    }

    // ---- AC-018 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task CreateAddOn_WhenValid_ShouldSaveAndBeOfferedOnlyForItsPackages()
    {
        var (svc, repo) = Build();
        var item = NewItem(repo);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();

        var r = await svc.CreateAddOnAsync(Actor, new AddOnInput(item.Id, 2500, 4, [p1, p1]));

        r.Outcome.Should().Be(ConfigOutcome.Ok);
        r.Value!.Price.Should().Be(2500);
        r.Value.MaxQuantity.Should().Be(4);
        r.Value.PackageIds.Should().Equal([p1]);
        repo.Audit.Single().EntityType.Should().Be("ADDON");
        (await svc.AddOnsForPackageAsync(p1)).Should().ContainSingle();
        (await svc.AddOnsForPackageAsync(p2)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0L, 4)]
    [InlineData(-5L, 4)]
    [InlineData(2500L, 0)]
    [InlineData(2500L, 100)]
    public async Task CreateAddOn_WhenPriceOrQuantityOutOfRange_ShouldReject(long price, int qty)
    {
        var (svc, repo) = Build();
        var item = NewItem(repo);

        var r = await svc.CreateAddOnAsync(Actor, new AddOnInput(item.Id, price, qty, []));

        r.Outcome.Should().Be(ConfigOutcome.Invalid);
        r.Errors.Should().ContainKey(price <= 0 ? "price" : "maxQuantity");
        repo.AddOns.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAddOn_WhenItemMissingRetiredDuplicateOrFieldsNull_ShouldReject()
    {
        var (svc, repo) = Build();
        var item = NewItem(repo);
        var retired = NewItem(repo, "OLD-1", active: false);

        (await svc.CreateAddOnAsync(Actor, new AddOnInput(null, null, null, null))).Errors.Should().ContainKeys("catalogItemId", "price", "maxQuantity");
        (await svc.CreateAddOnAsync(Actor, new AddOnInput(Guid.NewGuid(), 100, 1, []))).Errors.Should().ContainKey("catalogItemId");
        (await svc.CreateAddOnAsync(Actor, new AddOnInput(retired.Id, 100, 1, []))).Errors.Should().ContainKey("catalogItemId");
        (await svc.CreateAddOnAsync(Actor, new AddOnInput(item.Id, 100, 1, [Guid.Empty]))).Errors.Should().ContainKey("packageIds");
        (await svc.CreateAddOnAsync(Actor, new AddOnInput(item.Id, 100, 1, []))).Outcome.Should().Be(ConfigOutcome.Ok);
        (await svc.CreateAddOnAsync(Actor, new AddOnInput(item.Id, 200, 2, []))).Outcome.Should().Be(ConfigOutcome.Duplicate);
    }

    [Fact]
    public async Task UpdateAddOn_WhenChangingPackagesPriceAndActive_ShouldApplyAndStopOfferingWhenInactive()
    {
        var (svc, repo) = Build();
        var item = NewItem(repo);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var id = (await svc.CreateAddOnAsync(Actor, new AddOnInput(item.Id, 2500, 4, [p1]))).Value!.Id;

        var moved = await svc.UpdateAddOnAsync(Actor, id, new AddOnInput(item.Id, 3000, 2, [p2]));
        moved.Value!.PackageIds.Should().Equal([p2]);
        moved.Value.Price.Should().Be(3000);
        moved.Value.Version.Should().Be(2);
        (await svc.AddOnsForPackageAsync(p1)).Should().BeEmpty();
        (await svc.AddOnsForPackageAsync(p2)).Should().ContainSingle();

        var off = await svc.UpdateAddOnAsync(Actor, id, new AddOnInput(null, 3000, 2, null, false));
        off.Value!.Active.Should().BeFalse();
        off.Value.PackageIds.Should().Equal([p2]);
        repo.Audit.Last().Action.Should().Be("DEACTIVATED");
        (await svc.AddOnsForPackageAsync(p2)).Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAddOn_WhenUnknownInvalidOrChangingItem_ShouldReject()
    {
        var (svc, repo) = Build();
        var item = NewItem(repo);
        var id = (await svc.CreateAddOnAsync(Actor, new AddOnInput(item.Id, 100, 1, []))).Value!.Id;

        (await svc.UpdateAddOnAsync(Actor, Guid.NewGuid(), new AddOnInput(item.Id, 100, 1, []))).Outcome.Should().Be(ConfigOutcome.NotFound);
        (await svc.UpdateAddOnAsync(Actor, id, new AddOnInput(item.Id, 0, 1, []))).Errors.Should().ContainKey("price");
        (await svc.UpdateAddOnAsync(Actor, id, new AddOnInput(Guid.NewGuid(), 100, 1, []))).Errors.Should().ContainKey("catalogItemId");
        repo.AddOns.Single().Version.Should().Be(1);
    }

    [Fact]
    public void Constructor_WhenRepositoryNull_ShouldThrow() =>
        FluentActions.Invoking(() => new TierService(null!)).Should().Throw<ArgumentNullException>();
}
