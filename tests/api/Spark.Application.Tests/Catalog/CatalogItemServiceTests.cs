using FluentAssertions;
using Spark.Application.Catalog;
using Spark.Domain.Catalog;

namespace Spark.Application.Tests.Catalog;

public class CatalogItemServiceTests
{
    private sealed class FakeRepo : ICatalogItemRepository
    {
        public List<CatalogItem> Items { get; } = [];
        public List<CatalogItemVersion> Versions { get; } = [];
        public List<CatalogItemAuditEntry> Audit { get; } = [];
        public Dictionary<Guid, List<PackageRef>> Usage { get; } = [];
        public Task<IReadOnlyList<CatalogItem>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<CatalogItem>>(Items.ToList());
        public Task<CatalogItem?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
        public Task<bool> SkuExistsAsync(string sku, Guid? exceptId, CancellationToken ct = default) =>
            Task.FromResult(Items.Any(i => i.Sku == sku && i.Id != exceptId));
        public Task AddAsync(CatalogItem i, CatalogItemVersion v, CatalogItemAuditEntry a, CancellationToken ct = default)
        { Items.Add(i); Versions.Add(v); Audit.Add(a); return Task.CompletedTask; }
        public Task SaveAsync(CatalogItem i, CatalogItemVersion v, CatalogItemAuditEntry a, CancellationToken ct = default)
        { Versions.Add(v); Audit.Add(a); return Task.CompletedTask; }
        public Task<IReadOnlyList<PackageRef>> PublishedPackagesUsingAsync(Guid itemId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PackageRef>>(Usage.GetValueOrDefault(itemId) ?? []);
    }

    private static readonly Guid Actor = Guid.NewGuid();

    private static (CatalogItemService, FakeRepo) Build()
    {
        var repo = new FakeRepo();
        return (new CatalogItemService(repo), repo);
    }

    private static CatalogItemInput Input(string sku = "wreath-01", string name = "Wreath", string category = "Door", string unit = "each",
        string? image = "https://cdn.example.com/wreath.jpg", string? alt = "A pine wreath", bool? active = null) =>
        new(sku, name, category, unit, "Door wreath", image, alt, active);

    // ---- AC-014 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_WhenValid_ShouldSaveVersion1AndWriteAudit()
    {
        var (svc, repo) = Build();

        var r = await svc.CreateAsync(Actor, Input());

        r.Outcome.Should().Be(CatalogItemOutcome.Ok);
        r.Item!.Sku.Should().Be("WREATH-01");
        r.Item.Version.Should().Be(1);
        repo.Versions.Should().ContainSingle().Which.Version.Should().Be(1);
        repo.Audit.Should().ContainSingle().Which.Should().Match<CatalogItemAuditEntry>(a => a.Action == "CREATED" && a.ActorStaffId == Actor);
    }

    [Fact]
    public async Task Update_WhenEdited_ShouldBumpVersionAndKeepSnapshotAndAudit()
    {
        var (svc, repo) = Build();
        var id = (await svc.CreateAsync(Actor, Input())).Item!.Id;

        var r = await svc.UpdateAsync(Actor, id, Input(name: "Big wreath"));

        r.Outcome.Should().Be(CatalogItemOutcome.Ok);
        r.Item!.Version.Should().Be(2);
        repo.Versions.Select(v => (v.Version, v.Name)).Should().Equal((1, "Wreath"), (2, "Big wreath"));
        repo.Audit.Select(a => a.Action).Should().Equal("CREATED", "UPDATED");
    }

    [Fact]
    public async Task Update_WhenUnknownId_ShouldReturnNotFound()
    {
        var (svc, _) = Build();
        (await svc.UpdateAsync(Actor, Guid.NewGuid(), Input())).Outcome.Should().Be(CatalogItemOutcome.NotFound);
    }

    [Theory]
    [InlineData("", "Wreath", "Door", "each", "sku")]
    [InlineData("a", "Wreath", "Door", "each", "sku")]
    [InlineData("W-1", " ", "Door", "each", "name")]
    [InlineData("W-1", "Wreath", "Bogus", "each", "category")]
    [InlineData("W-1", "Wreath", "Door", " ", "unit")]
    public async Task Create_WhenFieldInvalid_ShouldReturnInvalidAndSaveNothing(string sku, string name, string cat, string unit, string field)
    {
        var (svc, repo) = Build();

        var r = await svc.CreateAsync(Actor, Input(sku, name, cat, unit));

        r.Outcome.Should().Be(CatalogItemOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
        repo.Items.Should().BeEmpty();
        repo.Audit.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://cdn.example.com/a.jpg", "", "imageAlt")]
    [InlineData("javascript:alert(1)", "alt", "imageUrl")]
    [InlineData("//evil.example/a.jpg", "alt", "imageUrl")]
    public async Task Create_WhenImageInvalid_ShouldRequireAltAndSafeUrl(string image, string alt, string field)
    {
        var (svc, _) = Build();
        var r = await svc.CreateAsync(Actor, Input(image: image, alt: alt));
        r.Outcome.Should().Be(CatalogItemOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task Create_WhenNoImage_ShouldDropAlt()
    {
        var (svc, _) = Build();
        var r = await svc.CreateAsync(Actor, Input(image: null, alt: "ignored"));
        r.Item!.ImageUrl.Should().BeNull();
        r.Item.ImageAlt.Should().BeNull();
    }

    [Fact]
    public async Task Domain_WhenInvalid_ShouldThrow()
    {
        var act = () => CatalogItem.Create("", "x", "Door", "each", null, null, null);
        act.Should().Throw<ArgumentException>();
        await Task.CompletedTask;
    }

    // ---- AC-015 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_WhenSkuExistsIgnoringCase_ShouldReturnSkuExistsAndSaveNothing()
    {
        var (svc, repo) = Build();
        await svc.CreateAsync(Actor, Input(sku: "WREATH-01"));

        var r = await svc.CreateAsync(Actor, Input(sku: " wreath-01 ", name: "Other"));

        r.Outcome.Should().Be(CatalogItemOutcome.SkuExists);
        repo.Items.Should().HaveCount(1);
        repo.Versions.Should().HaveCount(1);
        repo.Audit.Should().HaveCount(1);
    }

    [Fact]
    public async Task Update_WhenSkuTakenByAnotherItem_ShouldReturnSkuExists_ButOwnSkuIsFine()
    {
        var (svc, repo) = Build();
        await svc.CreateAsync(Actor, Input(sku: "A-1"));
        var b = (await svc.CreateAsync(Actor, Input(sku: "B-1", name: "Garland"))).Item!;

        (await svc.UpdateAsync(Actor, b.Id, Input(sku: "a-1"))).Outcome.Should().Be(CatalogItemOutcome.SkuExists);
        (await svc.UpdateAsync(Actor, b.Id, Input(sku: "B-1", name: "Garland 2"))).Outcome.Should().Be(CatalogItemOutcome.Ok);
        repo.Audit.Should().HaveCount(3);
    }

    // ---- AC-016 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Update_WhenRetiringItemUsedByPublishedPackage_ShouldReturnItemInUseAndStayActive()
    {
        var (svc, repo) = Build();
        var item = (await svc.CreateAsync(Actor, Input())).Item!;
        repo.Usage[item.Id] = [new PackageRef(Guid.NewGuid(), "Classic Holiday")];

        var r = await svc.UpdateAsync(Actor, item.Id, Input(active: false));

        r.Outcome.Should().Be(CatalogItemOutcome.ItemInUse);
        r.Packages.Should().ContainSingle().Which.Name.Should().Be("Classic Holiday");
        item.Active.Should().BeTrue();
        item.Version.Should().Be(1);
        repo.Audit.Should().HaveCount(1);
    }

    [Fact]
    public async Task Update_WhenRetiringUnusedItem_ShouldRetireAndAudit_AndReactivationIsAllowed()
    {
        var (svc, repo) = Build();
        var item = (await svc.CreateAsync(Actor, Input())).Item!;

        (await svc.UpdateAsync(Actor, item.Id, Input(active: false))).Item!.Active.Should().BeFalse();
        (await svc.UpdateAsync(Actor, item.Id, Input(active: false, name: "Renamed"))).Outcome.Should().Be(CatalogItemOutcome.Ok);
        (await svc.UpdateAsync(Actor, item.Id, Input(active: true))).Item!.Active.Should().BeTrue();
        repo.Audit.Select(a => a.Action).Should().Equal("CREATED", "RETIRED", "UPDATED_INACTIVE", "UPDATED");
    }

    [Fact]
    public async Task Update_WhenEditingActiveItemUsedByPackage_ShouldStillAllowNonRetireEdits()
    {
        var (svc, repo) = Build();
        var item = (await svc.CreateAsync(Actor, Input())).Item!;
        repo.Usage[item.Id] = [new PackageRef(Guid.NewGuid(), "P")];

        (await svc.UpdateAsync(Actor, item.Id, Input(name: "Renamed"))).Outcome.Should().Be(CatalogItemOutcome.Ok);
    }

    [Fact]
    public async Task ListAndGet_ShouldReturnItems()
    {
        var (svc, _) = Build();
        var item = (await svc.CreateAsync(Actor, Input())).Item!;
        (await svc.ListAsync()).Should().ContainSingle();
        (await svc.GetAsync(item.Id)).Should().BeSameAs(item);
        (await svc.GetAsync(Guid.NewGuid())).Should().BeNull();
    }
}
