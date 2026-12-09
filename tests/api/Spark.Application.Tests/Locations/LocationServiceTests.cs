using FluentAssertions;
using NSubstitute;
using Spark.Application.Authorization;
using Spark.Application.Identity;
using Spark.Application.Locations;
using Spark.Domain.Authorization;
using Spark.Domain.Locations;

namespace Spark.Application.Tests.Locations;

public class LocationServiceTests
{
    private sealed class FakeRepo : ILocationRepository
    {
        public List<Location> Items { get; } = [];
        public Task<IReadOnlyList<Location>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Location>>(Items.ToList());
        public Task<Location?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(l => l.Id == id));
        public Task AddAsync(Location l, CancellationToken ct = default) { Items.Add(l); return Task.CompletedTask; }
        public Task SaveAsync(Location l, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static (LocationService, FakeRepo) Build()
    {
        var repo = new FakeRepo();
        // Real US-003 authorization (Authorize is pure); its repository/hasher are not touched here.
        var staff = new StaffRoleService(Substitute.For<IStaffRepository>(), Substitute.For<IPasswordHasher>());
        return (new LocationService(repo, staff), repo);
    }

    private static LocationInput Input(string name = "Dallas-Fort Worth", string[]? zips = null, int cap = 6, string tz = "America/Chicago") =>
        new(name, tz, zips ?? ["75074", "75201"], cap);

    private static StaffPrincipal Central() => new(Guid.NewGuid(), StaffRole.CentralAdmin, []);
    private static StaffPrincipal Admin(params Guid[] loc) => new(Guid.NewGuid(), StaffRole.LocationAdmin, loc);

    // ---- AC-011 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_WhenValid_ShouldSaveAndUsePostalCodesForAvailability()
    {
        var (svc, repo) = Build();

        var r = await svc.CreateAsync(Input(zips: ["75074, 75201", "75204"]));

        r.Outcome.Should().Be(LocationOutcome.Ok);
        repo.Items.Should().ContainSingle().Which.PostalCodes.Should().Equal("75074", "75201", "75204");
        var area = await svc.CheckServiceAreaAsync("75201");
        area.Serviceable.Should().BeTrue();
        area.LocationId.Should().Be(r.Location!.Id);
    }

    [Fact]
    public async Task Create_WhenZipOwnedByActiveLocation_ShouldReturnAreaOverlapAndNotSave()
    {
        var (svc, repo) = Build();
        await svc.CreateAsync(Input());

        var r = await svc.CreateAsync(Input("Austin", ["78701", "75074"], tz: "America/Chicago"));

        r.Outcome.Should().Be(LocationOutcome.AreaOverlap);
        r.OverlapPostalCode.Should().Be("75074");
        r.OverlapLocationName.Should().Be("Dallas-Fort Worth");
        repo.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task Create_WhenZipOwnedByInactiveLocation_ShouldBeAllowed()
    {
        var (svc, _) = Build();
        var first = (await svc.CreateAsync(Input())).Location!;
        await svc.UpdateAsync(first.Id, Input() with { Active = false });

        var r = await svc.CreateAsync(Input("Austin", ["75074"]));

        r.Outcome.Should().Be(LocationOutcome.Ok);
    }

    [Theory]
    [InlineData("", "America/Chicago", "75074", 4, "name")]
    [InlineData("X", "Mars/Base", "75074", 4, "timeZone")]
    [InlineData("X", "America/Chicago", "7507", 4, "postalCodes")]
    [InlineData("X", "America/Chicago", "ABCDE", 4, "postalCodes")]
    [InlineData("X", "America/Chicago", "", 4, "postalCodes")]
    [InlineData("X", "America/Chicago", "75074", -1, "defaultCapacity")]
    [InlineData("X", "America/Chicago", "75074", 1001, "defaultCapacity")]
    public async Task Create_WhenInvalid_ShouldReturnFieldErrors(string name, string tz, string zips, int cap, string field)
    {
        var (svc, repo) = Build();

        var r = await svc.CreateAsync(new LocationInput(name, tz, [zips], cap));

        r.Outcome.Should().Be(LocationOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
        repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WhenMissingCapacity_ShouldBeInvalid()
    {
        var (svc, _) = Build();
        (await svc.CreateAsync(new LocationInput("X", "America/Chicago", ["75074"], null))).Errors.Should().ContainKey("defaultCapacity");
    }

    [Fact]
    public async Task Update_WhenChangingZipsToOneOwnedByAnother_ShouldOverlap_AndKeepOwnZips()
    {
        var (svc, _) = Build();
        var a = (await svc.CreateAsync(Input())).Location!;
        var b = (await svc.CreateAsync(Input("Atlanta", ["30060"], tz: "America/New_York"))).Location!;

        (await svc.UpdateAsync(b.Id, Input("Atlanta", ["30060", "75201"], tz: "America/New_York"))).Outcome.Should().Be(LocationOutcome.AreaOverlap);
        (await svc.UpdateAsync(a.Id, Input(zips: ["75074", "75201", "75202"]))).Outcome.Should().Be(LocationOutcome.Ok);
    }

    [Fact]
    public async Task Update_WhenUnknownId_ShouldReturnNotFound()
    {
        var (svc, _) = Build();
        (await svc.UpdateAsync(Guid.NewGuid(), Input())).Outcome.Should().Be(LocationOutcome.NotFound);
    }

    // ---- AC-013 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deactivate_ShouldStopServiceabilityAndKeepData_AndReactivationRechecksOverlap()
    {
        var (svc, _) = Build();
        var a = (await svc.CreateAsync(Input())).Location!;

        (await svc.UpdateAsync(a.Id, Input() with { Active = false })).Location!.Active.Should().BeFalse();
        (await svc.CheckServiceAreaAsync("75074")).Serviceable.Should().BeFalse();
        a.PostalCodes.Should().Contain("75074");

        await svc.CreateAsync(Input("Austin", ["75074"]));
        (await svc.UpdateAsync(a.Id, Input() with { Active = true })).Outcome.Should().Be(LocationOutcome.AreaOverlap);
    }

    [Fact]
    public async Task Update_WhenActiveOmitted_ShouldKeepCurrentFlag()
    {
        var (svc, _) = Build();
        var a = (await svc.CreateAsync(Input())).Location!;
        await svc.UpdateAsync(a.Id, Input() with { Active = false });

        (await svc.UpdateAsync(a.Id, Input("Renamed"))).Location!.Active.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("7507")]
    [InlineData("75074x")]
    [InlineData("99999")]
    public async Task CheckServiceArea_WhenInvalidOrUnknown_ShouldNotBeServiceable(string? zip)
    {
        var (svc, _) = Build();
        await svc.CreateAsync(Input());
        (await svc.CheckServiceAreaAsync(zip)).Serviceable.Should().BeFalse();
    }

    // ---- AC-012 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ListFor_WhenLocationAdmin_ShouldReturnOnlyAssignedLocations()
    {
        var (svc, _) = Build();
        var a = (await svc.CreateAsync(Input())).Location!;
        var b = (await svc.CreateAsync(Input("Atlanta", ["30060"], tz: "America/New_York"))).Location!;

        (await svc.ListForAsync(Admin(a.Id))).Select(l => l.Id).Should().Equal(a.Id).And.NotContain(b.Id);
        (await svc.ListForAsync(Central())).Should().HaveCount(2);
        (await svc.ListForAsync(Admin())).Should().BeEmpty();
    }

    [Fact]
    public async Task GetFor_WhenOutsideScope_ShouldReturnNullButCentralAdminSeesAll()
    {
        var (svc, _) = Build();
        var a = (await svc.CreateAsync(Input())).Location!;
        var b = (await svc.CreateAsync(Input("Atlanta", ["30060"], tz: "America/New_York"))).Location!;

        (await svc.GetForAsync(Admin(a.Id), b.Id)).Should().BeNull();
        (await svc.GetForAsync(Admin(a.Id), a.Id)).Should().NotBeNull();
        (await svc.GetForAsync(Central(), b.Id)).Should().NotBeNull();
        (await svc.GetForAsync(Central(), Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public void Domain_Create_WhenInvalid_ShouldThrow()
    {
        var act = () => Location.Create(" ", "America/Chicago", ["75074"], 3);
        act.Should().Throw<ArgumentException>();
        var ok = Location.Create(" Name ", "America/Chicago", ["75074", "75074"], 3);
        ok.Name.Should().Be("Name");
        ok.PostalCodes.Should().ContainSingle();
        var upd = () => ok.Update("", "America/Chicago", ["75074"], 3, true);
        upd.Should().Throw<ArgumentException>();
        Location.ParsePostalCodes(null).Codes.Should().BeEmpty();
    }
}
