using FluentAssertions;
using NSubstitute;
using Spark.Application.Authorization;
using Spark.Application.Customers;
using Spark.Application.Identity;
using Spark.Application.Locations;
using Spark.Domain.Authorization;
using Spark.Domain.Locations;

namespace Spark.Application.Tests.Locations;

public class AvailabilityServiceTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeLocations : ILocationRepository
    {
        public List<Location> Items { get; } = [];
        public Task<IReadOnlyList<Location>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Location>>(Items.ToList());
        public Task<Location?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(l => l.Id == id));
        public Task AddAsync(Location l, CancellationToken ct = default) { Items.Add(l); return Task.CompletedTask; }
        public Task SaveAsync(Location l, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeCapacity : IAvailabilityRepository
    {
        public List<LocationDayCapacity> Items { get; } = [];
        public Task<IReadOnlyList<LocationDayCapacity>> ListFromAsync(Guid locationId, DateOnly from, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LocationDayCapacity>>(Items.Where(c => c.LocationId == locationId && c.Date >= from).ToList());
    }

    // 2026-12-08 12:00 UTC = Tue Dec 8 in Chicago, so the earliest bookable date is Fri Dec 11 (3 lead days).
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dec11 = new(2026, 12, 11);

    private sealed record Ctx(AvailabilityService Svc, FakeLocations Locs, FakeCapacity Cap, ICustomerProfileService Profiles, Location Dfw);

    private static Ctx Build(int capacity = 6)
    {
        var locs = new FakeLocations();
        var dfw = Location.Create("Dallas-Fort Worth", "America/Chicago", ["75074", "75201"], capacity);
        locs.Items.Add(dfw);
        var staff = new StaffRoleService(Substitute.For<IStaffRepository>(), Substitute.For<IPasswordHasher>());
        var cap = new FakeCapacity();
        var profiles = Substitute.For<ICustomerProfileService>();
        var svc = new AvailabilityService(new LocationService(locs, staff), locs, cap, profiles, new FixedClock(Now));
        return new Ctx(svc, locs, cap, profiles, dfw);
    }

    private static HomeDto HomeIn(string zip) =>
        new(Guid.NewGuid(), "Home", "1 Main St", "Plano", "TX", zip, "US", "single-family", 2000, null, false, null);

    // ---- AC-055 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task CheckPostalCode_WhenZipInActiveArea_ShouldReturnLocationNameAndNextBookableDate()
    {
        var c = Build();

        var r = await c.Svc.CheckPostalCodeAsync("75074");

        r.Serviceable.Should().BeTrue();
        r.LocationId.Should().Be(c.Dfw.Id);
        r.LocationName.Should().Be("Dallas-Fort Worth");
        r.NextBookableDate.Should().Be(Dec11);
        r.CanCheckout.Should().BeTrue();
    }

    [Fact]
    public async Task CheckPostalCode_WhenEarlyDatesClosedByCapacity_ShouldSkipToFirstDateWithCapacity()
    {
        var c = Build();
        c.Cap.Items.Add(LocationDayCapacity.Create(c.Dfw.Id, Dec11, 0));
        c.Cap.Items.Add(LocationDayCapacity.Create(c.Dfw.Id, Dec11.AddDays(1), 0));

        var r = await c.Svc.CheckPostalCodeAsync("75201");

        r.NextBookableDate.Should().Be(Dec11.AddDays(2));
    }

    [Fact]
    public async Task CheckPostalCode_WhenOverrideOpensDateOnZeroDefault_ShouldUseOverride()
    {
        var c = Build(capacity: 0);
        c.Cap.Items.Add(LocationDayCapacity.Create(c.Dfw.Id, Dec11.AddDays(5), 2));

        (await c.Svc.CheckPostalCodeAsync("75074")).NextBookableDate.Should().Be(Dec11.AddDays(5));
    }

    [Fact]
    public async Task CheckPostalCode_WhenNoCapacityAnywhere_ShouldBeServiceableWithoutDate()
    {
        var c = Build(capacity: 0);

        var r = await c.Svc.CheckPostalCodeAsync("75074");

        r.Serviceable.Should().BeTrue();
        r.NextBookableDate.Should().BeNull();
    }

    [Fact]
    public async Task CheckPostalCode_WhenLocationUsesAnotherTimeZone_ShouldComputeTodayInThatZone()
    {
        var c = Build();
        // 03:00 UTC on Dec 9 is still Dec 8 in Los Angeles (UTC-8) and already Dec 9 in UTC.
        var la = Location.Create("Los Angeles", "America/Los_Angeles", ["90001"], 5);
        c.Locs.Items.Add(la);
        var svc = new AvailabilityService(new LocationService(c.Locs, new StaffRoleService(Substitute.For<IStaffRepository>(), Substitute.For<IPasswordHasher>())),
            c.Locs, c.Cap, c.Profiles, new FixedClock(new DateTimeOffset(2026, 12, 9, 3, 0, 0, TimeSpan.Zero)));

        (await svc.CheckPostalCodeAsync("90001")).NextBookableDate.Should().Be(Dec11);
    }

    [Fact]
    public async Task CheckHome_WhenHomeZipServiced_ShouldReturnAvailabilityForThatHome()
    {
        var c = Build();
        var home = HomeIn("75074");
        var account = Guid.NewGuid();
        c.Profiles.GetHomeAsync(account, home.Id, Arg.Any<CancellationToken>()).Returns(CustomerResult<HomeDto>.Ok(home));

        var r = await c.Svc.CheckHomeAsync(account, home.Id);

        r.Outcome.Should().Be(AvailabilityOutcome.Ok);
        r.HomeId.Should().Be(home.Id);
        r.Availability!.LocationName.Should().Be("Dallas-Fort Worth");
    }

    // ---- AC-056 / AC-013 -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("99501")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("7507")]
    [InlineData("abcde")]
    public async Task CheckPostalCode_WhenOutsideEveryAreaOrInvalid_ShouldNotBeServiceableAndBlockCheckout(string? zip)
    {
        var c = Build();

        var r = await c.Svc.CheckPostalCodeAsync(zip);

        r.Serviceable.Should().BeFalse();
        r.CanCheckout.Should().BeFalse();
        r.LocationId.Should().BeNull();
        r.LocationName.Should().BeNull();
        r.NextBookableDate.Should().BeNull();
    }

    [Fact]
    public async Task CheckPostalCode_WhenLocationDeactivated_ShouldNotBeServiceable()
    {
        var c = Build();
        c.Dfw.Update(c.Dfw.Name, c.Dfw.TimeZone, c.Dfw.PostalCodes, c.Dfw.DefaultCapacity, false);

        (await c.Svc.CheckPostalCodeAsync("75074")).CanCheckout.Should().BeFalse();
    }

    [Fact]
    public async Task CheckHome_WhenHomeZipOutsideAreas_ShouldReportNotServiceable()
    {
        var c = Build();
        var home = HomeIn("99501");
        var account = Guid.NewGuid();
        c.Profiles.GetHomeAsync(account, home.Id, Arg.Any<CancellationToken>()).Returns(CustomerResult<HomeDto>.Ok(home));

        var r = await c.Svc.CheckHomeAsync(account, home.Id);

        r.Availability!.CanCheckout.Should().BeFalse();
    }

    [Fact]
    public async Task CheckHome_WhenHomeNotOwnedOrMissing_ShouldReturnNotFound()
    {
        var c = Build();
        c.Profiles.GetHomeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(CustomerResult<HomeDto>.NotFound());

        (await c.Svc.CheckHomeAsync(Guid.NewGuid(), Guid.NewGuid())).Outcome.Should().Be(AvailabilityOutcome.NotFound);
    }

    // ---- invariants ----------------------------------------------------------------------------------------------

    [Fact]
    public void LocationDayCapacity_WhenNegative_ShouldThrow()
    {
        var act = () => LocationDayCapacity.Create(Guid.NewGuid(), Dec11, -1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
