using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Packages;
using Spark.Infrastructure.Catalog;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Catalog;

public class PackageCatalogRepositoryTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private static SparkDbContext NewDb() =>
        new(new DbContextOptionsBuilder<SparkDbContext>().UseInMemoryDatabase("catalog-repo-" + Guid.NewGuid()).Options);

    private static Season Open(string collection) => Season.Create(collection, 2026, new(2026, 8, 1), new(2026, 11, 1), new(2026, 9, 1), new(2026, 11, 15));

    private static Package Published(string name, string collection, Guid? window, bool publish = true)
    {
        var tiers = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var p = Package.Create(name, collection, 3, 8, window, "Cozy", "https://cdn.example.com/p.jpg", "Porch with wreath");
        var item = Guid.NewGuid();
        List<ItemDraft> Items() => [new(item, tiers.Select((t, i) => new TierContentDraft(t, i + 1, "Q")).ToList())];
        p.ReplacePart(PackagePartKind.Interior, [new ScopeDraft(Guid.NewGuid(), false, null, Items())]);
        p.ReplacePart(PackagePartKind.Exterior, [new ScopeDraft(Guid.NewGuid(), false, null, Items())]);
        p.SetPrices(tiers.SelectMany((t, i) => new[]
        {
            new PriceDraft(PackagePartKind.Interior, t, 39000 + i * 1000, 9500, Now.AddDays(-30)),
            new PriceDraft(PackagePartKind.Exterior, t, 29000 + i * 1000, null, Now.AddDays(-30)),
        }).ToList(), Now.AddDays(-30));
        if (publish) p.Publish();
        return p;
    }

    [Fact]
    public async Task ListBookable_ShouldReturnOnlyPublishedPackagesInOpenWindowWithContents()
    {
        await using var db = NewDb();
        var fall = Open("Fall");
        var spring = Season.Create("Spring", 2026, new(2026, 1, 1), new(2026, 3, 1), new(2026, 3, 15), new(2026, 5, 1));
        var good = Published("Good", "Fall", fall.Id);
        var retired = Published("Retired", "Fall", fall.Id);
        retired.Retire();
        db.Set<Season>().AddRange(fall, spring);
        db.Set<Package>().AddRange(good, retired, Published("Draft", "Fall", fall.Id, publish: false),
            Published("Closed", "Spring", spring.Id), Published("NoWindow", "Fall", null),
            Published("WrongCollection", "Summer", fall.Id), Published("UnknownWindow", "Fall", Guid.NewGuid()));
        await db.SaveChangesAsync();

        var list = await new PackageCatalogRepository(db).ListBookableAsync(Today);

        var b = list.Should().ContainSingle().Subject;
        b.Package.Id.Should().Be(good.Id);
        b.Window.Id.Should().Be(fall.Id);
        b.Package.Part(PackagePartKind.Interior).Scopes.Should().ContainSingle().Which.Items.Should().HaveCount(3);
        b.Package.Prices.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ListBookable_WhenNothingPublished_ShouldReturnEmpty()
    {
        await using var db = NewDb();

        (await new PackageCatalogRepository(db).ListBookableAsync(Today)).Should().BeEmpty();
    }

    [Fact]
    public async Task FindBookable_ShouldReturnPackageOnlyWhenPublishedAndWindowOpen()
    {
        await using var db = NewDb();
        var fall = Open("Fall");
        var closed = Season.Create("Spring", 2026, new(2026, 1, 1), new(2026, 3, 1), new(2026, 3, 15), new(2026, 5, 1));
        var ok = Published("Ok", "Fall", fall.Id);
        var outside = Published("Outside", "Spring", closed.Id);
        var draft = Published("Draft", "Fall", fall.Id, publish: false);
        db.Set<Season>().AddRange(fall, closed);
        db.Set<Package>().AddRange(ok, outside, draft);
        await db.SaveChangesAsync();
        var repo = new PackageCatalogRepository(db);

        (await repo.FindBookableAsync(ok.Id, Today))!.Window.Id.Should().Be(fall.Id);
        (await repo.FindBookableAsync(outside.Id, Today)).Should().BeNull();
        (await repo.FindBookableAsync(draft.Id, Today)).Should().BeNull();
        (await repo.FindBookableAsync(Guid.NewGuid(), Today)).Should().BeNull();
    }

    [Fact]
    public async Task FindBookable_WhenWindowRowMissing_ShouldReturnNull()
    {
        await using var db = NewDb();
        var orphan = Published("Orphan", "Fall", Guid.NewGuid());
        db.Set<Package>().Add(orphan);
        await db.SaveChangesAsync();

        (await new PackageCatalogRepository(db).FindBookableAsync(orphan.Id, Today)).Should().BeNull();
    }

    [Fact]
    public void Configuration_ShouldAddCatalogIndexOnStatusCollectionAndWindow()
    {
        using var db = NewDb();

        var index = db.Model.FindEntityType(typeof(Package))!.GetIndexes()
            .Single(i => i.GetDatabaseName() == PackageCatalogConfiguration.CatalogIndexName);

        index.Properties.Select(p => p.Name).Should().Equal(nameof(Package.Status), nameof(Package.Collection), nameof(Package.SeasonWindowId));
    }

    [Fact]
    public void Configuration_WhenBuilderNull_ShouldThrow()
    {
        var act = () => new PackageCatalogConfiguration().Configure(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Service_ShouldResolveCatalogRepositoryFromDependencyInjection()
    {
        using var app = new Spark.Api.Tests.Health.SparkApiFactory("InMemory", "catalog-di-" + Guid.NewGuid());
        using var scope = app.Services.CreateScope();

        scope.ServiceProvider.GetRequiredService<Spark.Application.Catalog.IPackageCatalogRepository>()
            .Should().BeOfType<PackageCatalogRepository>();
    }
}
