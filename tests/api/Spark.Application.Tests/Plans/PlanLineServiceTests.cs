using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminCatalog;
using Spark.Application.Customers;
using Spark.Application.Packages;
using Spark.Application.Plans;
using Spark.Domain.AdminCatalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;

namespace Spark.Application.Tests.Plans;

public class PlanLineServiceTests
{
    // 2026-10-01: Fall 2026 and Spring 2027 are open; Christmas 2026 opens 2026-11-15; Summer 2026 closed on 2026-09-01.
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakePlanLines : IPlanLineRepository
    {
        public List<PlanLine> Items { get; } = [];
        public Task<IReadOnlyList<PlanLine>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PlanLine>>(Items.Where(l => l.AccountId == accountId && l.PlanId == planId).ToList());
        public Task<PlanLine?> FindAsync(Guid accountId, Guid planId, Guid lineId, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(l => l.Id == lineId && l.AccountId == accountId && l.PlanId == planId));
        public Task AddRangeAsync(IReadOnlyList<PlanLine> lines, CancellationToken ct = default) { Items.AddRange(lines); return Task.CompletedTask; }
        public Task SaveAsync(PlanLine line, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(PlanLine line, CancellationToken ct = default) { Items.Remove(line); return Task.CompletedTask; }
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Plan { get; } = Guid.NewGuid();
        public Guid Home { get; } = Guid.NewGuid();
        public FakePlanLines Lines { get; } = new();
        public Season Fall2026 { get; } = Season.Create("Fall", 2026, new(2026, 8, 1), new(2026, 11, 1), new(2026, 9, 1), new(2026, 11, 15));
        public Season Fall2025 { get; } = Season.Create("Fall", 2025, new(2025, 8, 1), new(2025, 11, 1), new(2025, 9, 1), new(2025, 11, 15));
        public Season Spring2027 { get; } = Season.Create("Spring", 2027, new(2026, 9, 15), new(2027, 2, 1), new(2027, 3, 1), new(2027, 5, 1));
        public Season Christmas2026 { get; } = Season.Create("Christmas", 2026, new(2026, 11, 15), new(2026, 12, 15), new(2026, 12, 1), new(2026, 12, 31));
        public Season Summer2026 { get; } = Season.Create("Summer", 2026, new(2026, 5, 1), new(2026, 9, 1), new(2026, 6, 1), new(2026, 8, 31));
        public Dictionary<Guid, Package> Packages { get; } = [];
        public PlanLineService Svc { get; }

        public Fixture()
        {
            var seasonRepo = Substitute.For<ISeasonRepository>();
            seasonRepo.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Season>>([Fall2026, Fall2025, Spring2027, Christmas2026, Summer2026]));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            var profiles = Substitute.For<ICustomerProfileService>();
            profiles.GetHomeAsync(Account, Home, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(CustomerResult<HomeDto>.Ok(new HomeDto(Home, "Home", "1 Main", "Plano", "TX", "75074", "US", "single-family", 2000, null, false, null))));
            profiles.GetHomeAsync(Arg.Is<Guid>(a => a != Account), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(CustomerResult<HomeDto>.NotFound()));
            profiles.GetHomeAsync(Account, Arg.Is<Guid>(h => h != Home), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(CustomerResult<HomeDto>.NotFound()));
            var pkgs = Substitute.For<IPackageRepository>();
            pkgs.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c => Task.FromResult(Packages.GetValueOrDefault(c.ArgAt<Guid>(0))));
            Svc = new PlanLineService(Lines, profiles, new SeasonService(seasonRepo, time), pkgs, time);
        }

        public Package Pkg(string name, string collection, Season? window, bool publish = true)
        {
            var p = Package.Create(name, collection, 3, 8, window?.Id, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
            if (publish) p.Publish();
            Packages[p.Id] = p;
            return p;
        }
    }

    private static PlanLineSelection Sel(string season, int year, Package p) => new(season, year, p.Id);

    // ---- AC-033 ----
    [Fact]
    public async Task Add_WhenSeveralSeasonsAndYears_ShouldCreateOneLinePerSeasonAndYearWithItsPackage()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027);

        var r = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, fall), Sel("Spring", 2027, spring)]);

        r.Outcome.Should().Be(PlanLineOutcome.Ok);
        r.Lines.Should().HaveCount(2);
        r.Lines!.Select(l => (l.Season, l.Year, l.PackageId, l.PackageName, l.HomeId)).Should().BeEquivalentTo(
            [("Fall", 2026, fall.Id, "Fall Cozy", f.Home), ("Spring", 2027, spring.Id, "Spring Blossom", f.Home)]);
        (await f.Svc.ListAsync(f.Account, f.Plan)).Should().HaveCount(2);
    }

    [Fact]
    public async Task Add_WhenSameSeasonAndYearTwice_ShouldRejectAsDuplicateAndAddNothing()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026);

        var inBatch = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, fall), Sel("Fall", 2026, fall)]);
        inBatch.Outcome.Should().Be(PlanLineOutcome.Duplicate);
        inBatch.Index.Should().Be(1);
        f.Lines.Items.Should().BeEmpty();

        (await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, fall)])).Outcome.Should().Be(PlanLineOutcome.Ok);
        var again = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, fall)]);
        again.Outcome.Should().Be(PlanLineOutcome.Duplicate);
        again.Code.Should().Be("DUPLICATE_LINE");
    }

    [Fact]
    public async Task Add_WhenAnyLineIsRejected_ShouldAddNone()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        var summer = f.Pkg("Summer Pool", "Summer", f.Summer2026);

        var r = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, fall), Sel("Summer", 2026, summer)]);

        r.Outcome.Should().Be(PlanLineOutcome.Rejected);
        r.Index.Should().Be(1);
        f.Lines.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Add_WhenSameSeasonForAnotherHome_ShouldBeAllowed()
    {
        var f = new Fixture();
        var fall = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        f.Lines.Items.Add(PlanLine.Create(f.Plan, f.Account, Guid.NewGuid(), "Fall", 2026, fall.Id, "Fall Cozy", Now));

        (await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, fall)])).Outcome.Should().Be(PlanLineOutcome.Ok);
    }

    // ---- AC-032 ----
    [Theory]
    [InlineData("Christmas", 2026, "opens for booking on 2026-11-15")]
    [InlineData("Summer", 2026, "closed on 2026-09-01")]
    [InlineData("Fall", 2030, "not scheduled")]
    public async Task Add_WhenSeasonNotInOpenWindow_ShouldRejectWithOpeningInformation(string season, int year, string expected)
    {
        var f = new Fixture();
        var p = f.Pkg("Any", season, f.Fall2026);

        var r = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel(season, year, p)]);

        r.Outcome.Should().Be(PlanLineOutcome.Rejected);
        r.Code.Should().Be("SEASON_NOT_OPEN");
        r.Message.Should().Contain(expected);
        f.Lines.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Add_WhenSeasonIsOnItsLastBookingDay_ShouldStillBeAllowed()
    {
        var f = new Fixture();
        var last = Season.Create("Fall", 2026, new(2026, 8, 1), new(2026, 10, 1), new(2026, 10, 5), new(2026, 11, 1));
        var seasonRepo = Substitute.For<ISeasonRepository>();
        seasonRepo.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Season>>([last]));
        var time = Substitute.For<TimeProvider>();
        time.GetUtcNow().Returns(Now);
        var profiles = Substitute.For<ICustomerProfileService>();
        profiles.GetHomeAsync(f.Account, f.Home, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(CustomerResult<HomeDto>.Ok(new HomeDto(f.Home, null, "1 Main", "Plano", "TX", "75074", "US", "condo", 900, null, false, null))));
        var p = Package.Create("Fall", "Fall", 3, 8, last.Id, null, null, null);
        p.Publish();
        var pkgs = Substitute.For<IPackageRepository>();
        pkgs.FindAsync(p.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Package?>(p));
        var svc = new PlanLineService(f.Lines, profiles, new SeasonService(seasonRepo, time), pkgs, time);

        (await svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, p)])).Outcome.Should().Be(PlanLineOutcome.Ok);
    }

    // ---- AC-034 ----
    [Fact]
    public async Task Add_WhenPackageIsDraftOrUnknown_ShouldRejectAsNotAvailable()
    {
        var f = new Fixture();
        var draft = f.Pkg("Draft", "Fall", f.Fall2026, publish: false);

        var r = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, draft)]);
        r.Outcome.Should().Be(PlanLineOutcome.Rejected);
        r.Code.Should().Be("PACKAGE_NOT_AVAILABLE");

        var unknown = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [new PlanLineSelection("Fall", 2026, Guid.NewGuid())]);
        unknown.Code.Should().Be("PACKAGE_NOT_AVAILABLE");
    }

    [Fact]
    public async Task Add_WhenPackageIsRetired_ShouldRejectAsNotAvailable()
    {
        var f = new Fixture();
        var p = f.Pkg("Old", "Fall", f.Fall2026);
        p.Retire();

        (await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, p)])).Code.Should().Be("PACKAGE_NOT_AVAILABLE");
    }

    [Fact]
    public async Task Add_WhenPackageBelongsToAnotherCollection_ShouldRejectWithCollectionReason()
    {
        var f = new Fixture();
        var spring = f.Pkg("Spring Blossom", "Spring", f.Spring2027);

        var r = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, spring)]);

        r.Code.Should().Be("PACKAGE_WRONG_COLLECTION");
        r.Message.Should().Contain("Spring").And.Contain("not Fall");
    }

    [Fact]
    public async Task Add_WhenPackageOutsideItsSeasonalWindow_ShouldRejectWithRestrictionReason()
    {
        var f = new Fixture();
        // Published Fall package whose own window (Fall 2025) has already closed.
        var r = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, f.Pkg("Fall Old", "Fall", f.Fall2025))]);

        r.Outcome.Should().Be(PlanLineOutcome.Rejected);
        r.Code.Should().Be("PACKAGE_OUT_OF_WINDOW");
        r.Message.Should().Contain("Fall Old").And.Contain("2025-08-01").And.Contain("2025-11-01");

        // Published Christmas package whose window has not opened yet cannot be changed onto an open line either.
        var upcoming = f.Pkg("Christmas Classic", "Christmas", f.Christmas2026);
        var wrong = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, upcoming)]);
        wrong.Code.Should().Be("PACKAGE_WRONG_COLLECTION");
    }

    [Fact]
    public async Task Add_WhenPackageWindowIsOfAnotherCollection_ShouldRejectAsOutOfWindow()
    {
        var f = new Fixture();

        var r = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, f.Pkg("Fall Odd", "Fall", f.Summer2026))]);

        r.Code.Should().Be("PACKAGE_OUT_OF_WINDOW");
    }

    [Fact]
    public async Task Add_WhenPackageHasNoWindow_ShouldRejectAsOutOfWindow()
    {
        var f = new Fixture();
        var p = f.Pkg("No window", "Fall", null);

        (await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, p)])).Code.Should().Be("PACKAGE_OUT_OF_WINDOW");
    }

    // ---- validation / authorization ----
    [Fact]
    public async Task Add_WhenInputMalformed_ShouldReturnFieldErrors()
    {
        var f = new Fixture();

        var none = await f.Svc.AddAsync(f.Account, f.Plan, null, []);
        none.Outcome.Should().Be(PlanLineOutcome.Invalid);
        none.Errors.Should().ContainKeys("homeId", "selections");

        var bad = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [new PlanLineSelection("Autumn", 1999, null)]);
        bad.Errors.Should().ContainKeys("selections[0].season", "selections[0].year", "selections[0].packageId");

        var tooMany = await f.Svc.AddAsync(f.Account, f.Plan, f.Home, Enumerable.Repeat(new PlanLineSelection("Fall", 2026, Guid.NewGuid()), 21).ToList());
        tooMany.Errors.Should().ContainKey("selections");
    }

    [Fact]
    public async Task Add_WhenHomeNotOwnedOrUnknown_ShouldReturnNotFound()
    {
        var f = new Fixture();
        var p = f.Pkg("Fall Cozy", "Fall", f.Fall2026);

        (await f.Svc.AddAsync(Guid.NewGuid(), f.Plan, f.Home, [Sel("Fall", 2026, p)])).Outcome.Should().Be(PlanLineOutcome.NotFound);
        (await f.Svc.AddAsync(f.Account, f.Plan, Guid.NewGuid(), [Sel("Fall", 2026, p)])).Outcome.Should().Be(PlanLineOutcome.NotFound);
        f.Lines.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task List_ShouldOnlyReturnTheCallersLinesOfThePlan()
    {
        var f = new Fixture();
        var p = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, p)]);

        (await f.Svc.ListAsync(Guid.NewGuid(), f.Plan)).Should().BeEmpty();
        (await f.Svc.ListAsync(f.Account, Guid.NewGuid())).Should().BeEmpty();
    }

    // ---- change / remove ----
    [Fact]
    public async Task ChangePackage_WhenValid_ShouldReplaceThePackageOfTheLine()
    {
        var f = new Fixture();
        var a = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        var b = f.Pkg("Fall Grand", "Fall", f.Fall2026);
        var line = (await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, a)])).Lines![0];

        var r = await f.Svc.ChangePackageAsync(f.Account, f.Plan, line.Id, b.Id);

        r.Outcome.Should().Be(PlanLineOutcome.Ok);
        r.Lines![0].PackageId.Should().Be(b.Id);
        r.Lines[0].PackageName.Should().Be("Fall Grand");
    }

    [Fact]
    public async Task ChangePackage_WhenWrongCollectionMissingOrForeign_ShouldFail()
    {
        var f = new Fixture();
        var a = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        var spring = f.Pkg("Spring", "Spring", f.Spring2027);
        var line = (await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, a)])).Lines![0];

        (await f.Svc.ChangePackageAsync(f.Account, f.Plan, line.Id, spring.Id)).Code.Should().Be("PACKAGE_WRONG_COLLECTION");
        (await f.Svc.ChangePackageAsync(f.Account, f.Plan, line.Id, null)).Outcome.Should().Be(PlanLineOutcome.Invalid);
        (await f.Svc.ChangePackageAsync(Guid.NewGuid(), f.Plan, line.Id, a.Id)).Outcome.Should().Be(PlanLineOutcome.NotFound);
        line.PackageId.Should().Be(a.Id);
    }

    [Fact]
    public async Task Remove_ShouldDeleteOnlyTheCallersLine()
    {
        var f = new Fixture();
        var a = f.Pkg("Fall Cozy", "Fall", f.Fall2026);
        var line = (await f.Svc.AddAsync(f.Account, f.Plan, f.Home, [Sel("Fall", 2026, a)])).Lines![0];

        (await f.Svc.RemoveAsync(Guid.NewGuid(), f.Plan, line.Id)).Should().BeFalse();
        (await f.Svc.RemoveAsync(f.Account, f.Plan, line.Id)).Should().BeTrue();
        (await f.Svc.RemoveAsync(f.Account, f.Plan, line.Id)).Should().BeFalse();
    }

    [Fact]
    public void PlanLine_Create_ShouldRejectInvalidInput()
    {
        var id = Guid.NewGuid();
        var bad = () => PlanLine.Create(id, id, id, "Autumn", 2026, id, "x", Now);
        bad.Should().Throw<ArgumentException>();
        var empty = () => PlanLine.Create(Guid.Empty, id, id, "Fall", 2026, id, "x", Now);
        empty.Should().Throw<ArgumentException>();
        PlanLine.Create(id, id, id, "Fall", 2026, id, "  ", Now).PackageName.Should().Be("Package");
        PlanLine.Create(id, id, id, "Fall", 2026, id, new string('x', 300), Now).PackageName.Should().HaveLength(PlanLine.MaxPackageNameLength);
    }
}
