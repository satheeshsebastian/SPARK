using FluentAssertions;
using NSubstitute;
using Spark.Application.Catalog;
using Spark.Application.Packages;
using Spark.Application.Plans;
using Spark.Domain.Catalog;
using Spark.Domain.Packages;
using Spark.Domain.Plans;

namespace Spark.Application.Tests.Plans;

public class PackageSelectionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeLines : IPlanLineRepository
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

    private sealed class FakeSelections : IPackageSelectionRepository
    {
        public List<PackageSelection> Items { get; } = [];
        public Task<PackageSelection?> FindByLineAsync(Guid accountId, Guid planLineId, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(s => s.AccountId == accountId && s.PlanLineId == planLineId));
        public Task AddAsync(PackageSelection selection, CancellationToken ct = default) { Items.Add(selection); return Task.CompletedTask; }
        public Task SaveAsync(PackageSelection selection, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Plan { get; } = Guid.NewGuid();
        public FakeLines Lines { get; } = new();
        public FakeSelections Selections { get; } = new();
        public Tier Essential { get; } = Tier.Create("ESSENTIAL", "Essential", null, null);
        public Tier Signature { get; } = Tier.Create("SIGNATURE", "Signature", null, null);
        public Tier Premium { get; } = Tier.Create("PREMIUM", "Premium", null, null);
        public Guid Living { get; } = Guid.NewGuid();
        public Guid Dining { get; } = Guid.NewGuid();
        public Guid Bedroom { get; } = Guid.NewGuid();
        public Guid Entry { get; } = Guid.NewGuid();
        public Guid Porch { get; } = Guid.NewGuid();
        public Guid Yard { get; } = Guid.NewGuid();
        public Package Package { get; }
        public PlanLine Line { get; }
        public PackageSelectionService Svc { get; }

        public Fixture(bool publish = true)
        {
            Package = Package.Create("Fall Cozy Home", "Fall", 3, 5, null, "Cozy", "https://cdn.example.com/p.jpg", "Porch");
            Package.ReplacePart(PackagePartKind.Interior, [new(Living, false, null, []), new(Dining, false, null, []), new(Bedroom, false, null, [])]);
            Package.ReplacePart(PackagePartKind.Exterior, [new(Entry, false, null, []), new(Porch, false, null, []), new(Yard, true, 7000, [])]);
            var past = Now.AddDays(-1);
            Package.SetPrices([
                new(PackagePartKind.Interior, Signature.Id, 56000, 13000, past), new(PackagePartKind.Exterior, Signature.Id, 43000, null, past),
                new(PackagePartKind.Interior, Premium.Id, 78000, 18000, past), new(PackagePartKind.Exterior, Premium.Id, 62000, null, past)], past);
            if (publish) Package.Publish();
            Line = PlanLine.Create(Plan, Account, Guid.NewGuid(), "Fall", 2026, Package.Id, Package.Name, Now);
            Lines.Items.Add(Line);

            var pkgs = Substitute.For<IPackageRepository>();
            pkgs.FindAsync(Package.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Package?>(Package));
            var tiers = Substitute.For<ITierRepository>();
            tiers.ListTiersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Tier>>([Essential, Signature, Premium]));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Svc = new PackageSelectionService(Selections, Lines, pkgs, tiers, time);
        }

        public Task<ConfigurationResult> Save(string? scope, int? rooms = null, Guid[]? roomTypes = null, Guid[]? areas = null, Guid? tier = null, Guid? account = null) =>
            Svc.SaveAsync(account ?? Account, Plan, Line.Id, new ConfigureRequest(scope, tier ?? Signature.Id, rooms, roomTypes, areas));
    }

    // ---- AC-035 ----
    [Fact]
    public async Task Save_WhenInteriorOnly_ShouldStoreNoExteriorAndPriceOnlyInterior()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", 3, [f.Living, f.Dining, f.Bedroom], areas: [f.Yard]);

        r.Outcome.Should().Be(ConfigurationOutcome.Ok);
        r.Selection!.AreaIds.Should().BeEmpty();
        r.Breakdown!.Exterior.Should().BeNull();
        r.Breakdown.Subtotal.Should().Be(56000);
    }

    [Fact]
    public async Task Save_WhenExteriorOnly_ShouldStoreNoRoomsAndPriceOnlyExterior()
    {
        var f = new Fixture();

        var r = await f.Save("exterior", rooms: 7, roomTypes: [f.Living]);

        r.Selection!.Rooms.Should().BeNull();
        r.Selection.RoomTypeIds.Should().BeEmpty();
        r.Breakdown!.Interior.Should().BeNull();
        r.Breakdown.Subtotal.Should().Be(43000);
    }

    [Fact]
    public async Task Save_WhenBoth_ShouldConfigureEachPartIndependentlyAndSumThem()
    {
        var f = new Fixture();

        var r = await f.Save("BOTH", 3, [f.Living, f.Dining, f.Bedroom]);

        r.Breakdown!.Interior!.Total.Should().Be(56000);
        r.Breakdown.Exterior!.Total.Should().Be(43000);
        r.Breakdown.Subtotal.Should().Be(99000);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("NONE")]
    public async Task Save_WhenNoPartSelected_ShouldReturnPartRequiredAndStoreNothing(string? scope)
    {
        var f = new Fixture();

        var r = await f.Save(scope);

        r.Outcome.Should().Be(ConfigurationOutcome.Rejected);
        r.Code.Should().Be("PART_REQUIRED");
        f.Selections.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Save_WhenRequestMissing_ShouldReturnPartRequired()
    {
        var f = new Fixture();

        var r = await f.Svc.SaveAsync(f.Account, f.Plan, f.Line.Id, null);

        r.Code.Should().Be("PART_REQUIRED");
    }

    [Fact]
    public async Task Save_WhenCalledAgain_ShouldReplaceTheConfigurationAndDropUnselectedPart()
    {
        var f = new Fixture();
        await f.Save("BOTH", 3, [f.Living, f.Dining, f.Bedroom]);

        var r = await f.Save("EXTERIOR");

        f.Selections.Items.Should().ContainSingle();
        r.Selection!.Rooms.Should().BeNull();
        r.Selection.RoomTypeIds.Should().BeEmpty();
    }

    // ---- AC-036 ----
    [Fact]
    public async Task Save_WhenRoomsOmitted_ShouldPreselectDefaultRoomsAndIncludeThemInBasePrice()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", rooms: null, roomTypes: [f.Living, f.Dining, f.Bedroom]);

        r.Selection!.Rooms.Should().Be(3);
        r.Breakdown!.Interior.Should().Match<InteriorBreakdown>(i => i.Base == 56000 && i.IncludedRooms == 3 && i.ExtraRooms == 0 && i.Total == 56000);
    }

    [Fact]
    public async Task Save_WhenRoomTypeCountDiffersFromRooms_ShouldBeInvalid()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", 3, [f.Living, f.Dining]);

        r.Outcome.Should().Be(ConfigurationOutcome.Invalid);
        r.Errors.Should().ContainKey("roomTypeIds");
    }

    [Fact]
    public async Task Save_WhenRoomTypeNotAllowedByPackage_ShouldBeInvalid()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", 3, [f.Living, f.Dining, Guid.NewGuid()]);

        r.Outcome.Should().Be(ConfigurationOutcome.Invalid);
        r.Errors!["roomTypeIds"].Should().Contain("offered by this package");
    }

    [Fact]
    public async Task Save_WhenSameRoomTypeChosenForSeveralRooms_ShouldAccept()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", 3, [f.Bedroom, f.Bedroom, f.Bedroom]);

        r.Outcome.Should().Be(ConfigurationOutcome.Ok);
    }

    // ---- AC-037 ----
    [Fact]
    public async Task Save_WhenRoomsAboveDefault_ShouldAddExtraRoomPriceOfChosenTierPerExtraRoom()
    {
        var f = new Fixture();

        var sig = await f.Save("INTERIOR", 5, [f.Living, f.Dining, f.Bedroom, f.Living, f.Dining]);
        var prem = await f.Save("INTERIOR", 4, [f.Living, f.Dining, f.Bedroom, f.Living], tier: f.Premium.Id);

        sig.Breakdown!.Interior.Should().Be(new InteriorBreakdown(56000, 5, 3, 2, 13000, 26000, 82000));
        prem.Breakdown!.Interior.Should().Be(new InteriorBreakdown(78000, 4, 3, 1, 18000, 18000, 96000));
    }

    [Fact]
    public async Task Save_WhenRoomsAboveMaximum_ShouldReturnRoomsAboveMax()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", 6, [f.Living, f.Living, f.Living, f.Living, f.Living, f.Living]);

        r.Outcome.Should().Be(ConfigurationOutcome.Rejected);
        r.Code.Should().Be("ROOMS_ABOVE_MAX");
        r.Message.Should().Contain("Maximum is 5 rooms");
    }

    [Fact]
    public async Task Save_WhenRoomsEqualMaximum_ShouldAccept()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", 5, [f.Living, f.Living, f.Living, f.Living, f.Living]);

        r.Outcome.Should().Be(ConfigurationOutcome.Ok);
    }

    // ---- AC-038 ----
    [Fact]
    public async Task Save_WhenRoomsBelowDefault_ShouldRejectAndExplainIncludedRoomsDoNotLowerPrice()
    {
        var f = new Fixture();

        var r = await f.Save("INTERIOR", 2, [f.Living, f.Dining]);

        r.Outcome.Should().Be(ConfigurationOutcome.Rejected);
        r.Code.Should().Be("ROOMS_BELOW_DEFAULT");
        r.Message.Should().Contain("3 rooms are included").And.Contain("price does not decrease");
        f.Selections.Items.Should().BeEmpty();
    }

    // ---- AC-039 ----
    [Fact]
    public async Task Save_WhenExterior_ShouldAlwaysIncludeIncludedAreasAndOnlyChosenOptionalAreas()
    {
        var f = new Fixture();

        var without = await f.Save("EXTERIOR", areas: []);
        var withoutAreas = without.Selection!.AreaIds.ToList();
        var with = await f.Save("EXTERIOR", areas: [f.Yard]);

        withoutAreas.Should().BeEquivalentTo([f.Entry, f.Porch]);
        without.Breakdown!.Exterior!.OptionalAreas.Should().BeEmpty();
        with.Selection!.AreaIds.Should().BeEquivalentTo([f.Entry, f.Porch, f.Yard]);
        with.Breakdown!.Exterior!.IncludedAreaIds.Should().BeEquivalentTo([f.Entry, f.Porch]);
        with.Breakdown.Exterior.OptionalAreas.Should().Equal(new AreaCharge(f.Yard, 7000));
        with.Breakdown.Exterior.Total.Should().Be(50000);
    }

    [Fact]
    public async Task Save_WhenAreaNotOfferedByPackage_ShouldBeInvalid()
    {
        var f = new Fixture();

        var r = await f.Save("EXTERIOR", areas: [Guid.NewGuid()]);

        r.Outcome.Should().Be(ConfigurationOutcome.Invalid);
        r.Errors.Should().ContainKey("areaIds");
    }

    [Fact]
    public async Task Get_ShouldReturnStoredAreasAndBreakdownAndNullBeforeConfiguration()
    {
        var f = new Fixture();
        (await f.Svc.GetAsync(f.Account, f.Plan, f.Line.Id)).Selection.Should().BeNull();
        await f.Save("EXTERIOR", areas: [f.Yard]);

        var r = await f.Svc.GetAsync(f.Account, f.Plan, f.Line.Id);

        r.Selection!.AreaIds.Should().Contain(f.Yard);
        r.Breakdown!.Subtotal.Should().Be(50000);
    }

    // ---- invariants / authorization ----
    [Fact]
    public async Task Save_WhenLineBelongsToAnotherCustomer_ShouldBeNotFound()
    {
        var f = new Fixture();

        (await f.Save("EXTERIOR", account: Guid.NewGuid())).Outcome.Should().Be(ConfigurationOutcome.NotFound);
        (await f.Svc.GetAsync(Guid.NewGuid(), f.Plan, f.Line.Id)).Outcome.Should().Be(ConfigurationOutcome.NotFound);
    }

    [Fact]
    public async Task Save_WhenPackageNotPublished_ShouldReturnPackageNotAvailable()
    {
        var f = new Fixture(publish: false);

        (await f.Save("EXTERIOR")).Code.Should().Be("PACKAGE_NOT_AVAILABLE");
    }

    [Fact]
    public async Task Save_WhenTierUnknown_ShouldBeInvalid()
    {
        var f = new Fixture();

        var r = await f.Save("EXTERIOR", tier: Guid.NewGuid());

        r.Errors.Should().ContainKey("tierId");
    }

    [Fact]
    public async Task Save_WhenNoTierChosen_ShouldPriceAtMiddleTierWithoutStoringIt()
    {
        var f = new Fixture();

        var r = await f.Svc.SaveAsync(f.Account, f.Plan, f.Line.Id, new ConfigureRequest("EXTERIOR", null, null, null, null));

        r.Selection!.TierId.Should().BeNull();
        r.Breakdown!.TierId.Should().Be(f.Signature.Id);
        r.Breakdown.Subtotal.Should().Be(43000);
    }

    [Fact]
    public void RoomRules_ShouldComputeExtraRoomsAndBounds()
    {
        RoomRules.ExtraRooms(2, 3).Should().Be(0);
        RoomRules.InteriorPrice(56000, 6, 3, 13000).Should().Be(95000);
        RoomRules.Check(3, 3, 8).Should().BeNull();
        RoomRules.Check(8, 3, 8).Should().BeNull();
        RoomRules.Check(9, 3, 8).Should().Be(RoomRules.AboveMax);
        RoomRules.Check(2, 3, 8).Should().Be(RoomRules.BelowDefault);
        RoomRules.Explain("x", 3, 8).Should().NotBeEmpty();
    }

    [Fact]
    public void PackageSelection_ShouldRequireRoomsForInteriorAndParseScopes()
    {
        var act = () => PackageSelection.Create(Guid.NewGuid(), Guid.NewGuid(), PartScope.Interior, null, null, [], [], Now);

        act.Should().Throw<ArgumentException>();
        PackageSelection.ParseScope(" both ").Should().Be(PartScope.Both);
        PackageSelection.ParseScope("x").Should().BeNull();
    }
}
