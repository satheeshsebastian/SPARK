using FluentAssertions;
using NSubstitute;
using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Gifts;
using Spark.Application.Locations;
using Spark.Domain.Catalog;
using Spark.Domain.Gifts;
using Spark.Domain.Locations;

namespace Spark.Application.Tests.Gifts;

public class GiftRedemptionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDate = new(2026, 10, 4);

    private sealed class FakeRepo : IGiftRedemptionRepository
    {
        public List<Gift> Gifts { get; } = [];
        public List<GiftRedemption> Redemptions { get; } = [];
        public Task<Gift?> FindGiftByTokenAsync(string token, CancellationToken ct = default) => Task.FromResult(Gifts.FirstOrDefault(g => g.Token == token));
        public Task<GiftRedemption?> FindByGiftAsync(Guid giftId, CancellationToken ct = default) => Task.FromResult(Redemptions.FirstOrDefault(r => r.GiftId == giftId));
        public Task<IReadOnlyDictionary<DateOnly, int>> CountByDateAsync(Guid locationId, DateOnly from, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<DateOnly, int>>(Redemptions.Where(r => r.LocationId == locationId && r.ServiceDate >= from)
                .GroupBy(r => r.ServiceDate).ToDictionary(g => g.Key, g => g.Count()));
        public Task<bool> TryAddAsync(GiftRedemption redemption, CancellationToken ct = default)
        {
            if (Redemptions.Any(r => r.GiftId == redemption.GiftId)) return Task.FromResult(false);
            Redemptions.Add(redemption);
            return Task.FromResult(true);
        }
    }

    private sealed class Fixture
    {
        public Guid Living { get; } = Guid.NewGuid();
        public Guid Kitchen { get; } = Guid.NewGuid();
        public Location Plano { get; } = Location.Create("Plano", "America/Chicago", ["75074"], 1);
        public FakeRepo Repo { get; } = new();
        public IAvailabilityRepository Capacity { get; } = Substitute.For<IAvailabilityRepository>();
        public GiftRedemptionService Svc { get; }
        public Gift Gift { get; private set; } = null!;

        public Fixture(string scope = "BOTH", int rooms = 2, bool sent = true)
        {
            var locations = Substitute.For<ILocationService>();
            locations.CheckServiceAreaAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(c => Task.FromResult(c.Arg<string?>() == "75074" ? new ServiceAreaResult(true, Plano.Id, Plano.Name) : new ServiceAreaResult(false, null, null)));
            var locationRepo = Substitute.For<ILocationRepository>();
            locationRepo.FindAsync(Plano.Id, Arg.Any<CancellationToken>()).Returns(Plano);
            Capacity.ListFromAsync(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<LocationDayCapacity>>([]));
            var tiers = Substitute.For<ITierRepository>();
            tiers.ListRoomTypesAsync(AreaKind.Interior, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RoomType>>(
                [RoomType.Create(AreaKind.Interior, "Living room"), RoomType.Create(AreaKind.Interior, "Kitchen")]));
            var accounts = Substitute.For<ICustomerProfileRepository>();
            accounts.GetAccountContactAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string Name, string Email)?>(("Jordan Rivera", "j@example.com")));
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Svc = new GiftRedemptionService(Repo, locations, locationRepo, Capacity, tiers, accounts, time);
            NewGift(scope, rooms, sent, tiers);
        }

        private void NewGift(string scope, int rooms, bool sent, ITierRepository tiers)
        {
            Gift = Gift.Create(Guid.NewGuid(), Guid.NewGuid(), "priya@example.com", "Priya", "Happy housewarming!", new DateOnly(2026, 9, 30),
                Guid.NewGuid(), "Spring Signature", "Spring", 2027, scope, null, scope == "EXTERIOR" ? null : rooms, [], [], [], 1, Now.AddDays(-5));
            if (sent) { Gift.MarkPaid(Now.AddDays(-4)); Gift.MarkSent(Now.AddDays(-1)); }
            Repo.Gifts.Add(Gift);
        }

        public GiftRedeemRequest Request(DateOnly? date = null, string zip = "75074", IReadOnlyList<Guid>? rooms = null, string street = "1200 Main St") =>
            new(street, "Plano", zip, rooms, date ?? FirstDate);
    }

    private static async Task<IReadOnlyList<Guid>> RoomIds(Fixture f)
    {
        var view = (await f.Svc.OpenAsync(f.Gift.Token, null)).View!;
        return view.RoomTypes.Select(r => r.Id).ToList();
    }

    // ---- AC-075 ----
    [Fact]
    public async Task Redeem_WhenAddressDateAndRoomTypesValid_ShouldCreateTheBookingAtTheServingLocation()
    {
        var f = new Fixture();
        var rooms = await RoomIds(f);

        var r = await f.Svc.RedeemAsync(f.Gift.Token, f.Request(rooms: [rooms[0], rooms[1]]));

        r.Outcome.Should().Be(GiftRedeemOutcome.Ok);
        var b = f.Repo.Redemptions.Should().ContainSingle().Subject;
        b.GiftId.Should().Be(f.Gift.Id);
        b.LocationId.Should().Be(f.Plano.Id);
        b.ServiceDate.Should().Be(FirstDate);
        b.Zip.Should().Be("75074");
        b.RoomTypes.Should().BeEquivalentTo(new[] { rooms[0], rooms[1] });
        b.Status.Should().Be("BOOKED");
    }

    [Fact]
    public async Task Redeem_WhenPackageHasNoInteriorPart_ShouldNotRequireRoomTypes()
    {
        var f = new Fixture(scope: "EXTERIOR");

        var r = await f.Svc.RedeemAsync(f.Gift.Token, f.Request());

        r.Outcome.Should().Be(GiftRedeemOutcome.Ok);
        f.Repo.Redemptions.Single().RoomTypes.Should().BeEmpty();
    }

    [Fact]
    public async Task Redeem_WhenInteriorAndRoomTypesMissingOrWrongCount_ShouldBeInvalid()
    {
        var f = new Fixture();
        var rooms = await RoomIds(f);

        (await f.Svc.RedeemAsync(f.Gift.Token, f.Request(rooms: []))).Errors.Should().ContainKey("roomTypes");
        (await f.Svc.RedeemAsync(f.Gift.Token, f.Request(rooms: [rooms[0]]))).Errors.Should().ContainKey("roomTypes");
        (await f.Svc.RedeemAsync(f.Gift.Token, f.Request(rooms: [rooms[0], Guid.NewGuid()]))).Errors.Should().ContainKey("roomTypes");
        f.Repo.Redemptions.Should().BeEmpty();
    }

    [Fact]
    public async Task Redeem_WhenAddressOutsideServiceArea_ShouldBeOutOfAreaAndCreateNothing()
    {
        var f = new Fixture();
        var rooms = await RoomIds(f);

        var r = await f.Svc.RedeemAsync(f.Gift.Token, f.Request(zip: "99999", rooms: [rooms[0], rooms[1]]));

        r.Outcome.Should().Be(GiftRedeemOutcome.OutOfArea);
        f.Repo.Redemptions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "Plano", "75074", "street")]
    [InlineData("1 Main", "", "75074", "city")]
    [InlineData("1 Main", "Plano", "abc", "zip")]
    public async Task Redeem_WhenAddressIncomplete_ShouldBeInvalid(string street, string city, string zip, string field)
    {
        var f = new Fixture();
        var rooms = await RoomIds(f);

        var r = await f.Svc.RedeemAsync(f.Gift.Token, new GiftRedeemRequest(street, city, zip, [rooms[0], rooms[1]], FirstDate));

        r.Outcome.Should().Be(GiftRedeemOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task Redeem_WhenDateTooSoonClosedOrFull_ShouldBeUnavailable()
    {
        var f = new Fixture();
        var rooms = await RoomIds(f);
        f.Capacity.ListFromAsync(f.Plano.Id, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<LocationDayCapacity>>([LocationDayCapacity.Create(f.Plano.Id, FirstDate.AddDays(1), 0)]));
        var pair = new[] { rooms[0], rooms[1] };

        (await f.Svc.RedeemAsync(f.Gift.Token, f.Request(date: new DateOnly(2026, 10, 2), rooms: pair))).Outcome.Should().Be(GiftRedeemOutcome.Unavailable);
        (await f.Svc.RedeemAsync(f.Gift.Token, f.Request(date: FirstDate.AddDays(1), rooms: pair))).Outcome.Should().Be(GiftRedeemOutcome.Unavailable);
        f.Repo.Redemptions.Should().BeEmpty();
    }

    [Fact]
    public async Task Open_WithZip_ShouldOfferDatesWithRemainingCapacity()
    {
        var f = new Fixture();

        var view = (await f.Svc.OpenAsync(f.Gift.Token, "75074")).View!;

        view.ServiceArea!.Serviceable.Should().BeTrue();
        view.ServiceArea.LocationName.Should().Be("Plano");
        view.ServiceArea.Dates.Should().HaveCount(GiftRedemptionService.MaxDates).And.StartWith(FirstDate);
        view.SenderName.Should().Be("Jordan Rivera");
        view.NeedsRoomTypes.Should().BeTrue();
        view.RoomTypes.Select(t => t.Name).Should().BeEquivalentTo("Living room", "Kitchen");
    }

    [Fact]
    public async Task Open_WhenCapacityUsedByAnotherGift_ShouldSkipThatDate()
    {
        var f = new Fixture();
        var rooms = await RoomIds(f);
        await f.Svc.RedeemAsync(f.Gift.Token, f.Request(rooms: [rooms[0], rooms[1]]));
        f.Repo.Gifts.Add(Gift.Create(Guid.NewGuid(), Guid.NewGuid(), "x@example.com", null, null, new DateOnly(2026, 9, 1), Guid.NewGuid(), "P", "Fall", 2026, "BOTH", null, 2, [], [], [], 1, Now));
        var second = f.Repo.Gifts[^1];
        second.MarkPaid(Now);
        second.MarkSent(Now);

        var view = (await f.Svc.OpenAsync(second.Token, "75074")).View!;

        view.ServiceArea!.Dates.Should().NotContain(FirstDate).And.StartWith(FirstDate.AddDays(1));
    }

    [Fact]
    public async Task Open_WhenZipNotServed_ShouldReportNotServiceableWithoutDates()
    {
        var f = new Fixture();

        var view = (await f.Svc.OpenAsync(f.Gift.Token, "99999")).View!;

        view.ServiceArea!.Serviceable.Should().BeFalse();
        view.ServiceArea.Dates.Should().BeEmpty();
    }

    // ---- AC-076 ----
    [Fact]
    public async Task Open_WhenTokenUnknownOrBlank_ShouldBeNotFound()
    {
        var f = new Fixture();

        (await f.Svc.OpenAsync("nope", null)).Outcome.Should().Be(GiftRedeemOutcome.NotFound);
        (await f.Svc.OpenAsync(" ", null)).Outcome.Should().Be(GiftRedeemOutcome.NotFound);
        (await f.Svc.RedeemAsync("nope", f.Request())).Outcome.Should().Be(GiftRedeemOutcome.NotFound);
        f.Repo.Redemptions.Should().BeEmpty();
    }

    [Fact]
    public async Task Redeem_WhenGiftNotYetSent_ShouldBeGoneAndCreateNothing()
    {
        var f = new Fixture(sent: false);

        (await f.Svc.RedeemAsync(f.Gift.Token, f.Request())).Outcome.Should().Be(GiftRedeemOutcome.Gone);
        (await f.Svc.OpenAsync(f.Gift.Token, null)).Outcome.Should().Be(GiftRedeemOutcome.Gone);
        f.Repo.Redemptions.Should().BeEmpty();
    }

    [Fact]
    public async Task Redeem_WhenLinkExpired_ShouldBeGoneAndCreateNothing()
    {
        var f = new Fixture();
        var late = Substitute.For<TimeProvider>();
        late.GetUtcNow().Returns(Now.AddDays(GiftRedemption.LinkValidDays + 2));
        var svc = new GiftRedemptionService(f.Repo, Substitute.For<ILocationService>(), Substitute.For<ILocationRepository>(), f.Capacity,
            Substitute.For<ITierRepository>(), Substitute.For<ICustomerProfileRepository>(), late);

        (await svc.RedeemAsync(f.Gift.Token, f.Request())).Outcome.Should().Be(GiftRedeemOutcome.Gone);
        f.Repo.Redemptions.Should().BeEmpty();
    }

    [Fact]
    public async Task Redeem_WhenAlreadyRedeemed_ShouldBeGoneAndCreateNoSecondBooking()
    {
        var f = new Fixture();
        var rooms = await RoomIds(f);
        var ok = await f.Svc.RedeemAsync(f.Gift.Token, f.Request(rooms: [rooms[0], rooms[1]]));
        ok.Outcome.Should().Be(GiftRedeemOutcome.Ok);

        var again = await f.Svc.RedeemAsync(f.Gift.Token, f.Request(date: FirstDate.AddDays(1), rooms: [rooms[0], rooms[1]]));

        again.Outcome.Should().Be(GiftRedeemOutcome.Gone);
        (await f.Svc.OpenAsync(f.Gift.Token, null)).Outcome.Should().Be(GiftRedeemOutcome.Gone);
        f.Repo.Redemptions.Should().ContainSingle();
    }

    [Fact]
    public void Domain_ShouldNormalizeZipAndDecideRoomTypeNeed()
    {
        GiftRedemption.NormalizeZip("75074-1234").Should().Be("75074");
        GiftRedemption.NormalizeZip("7507").Should().BeNull();
        GiftRedemption.NeedsRoomTypes("INTERIOR").Should().BeTrue();
        GiftRedemption.NeedsRoomTypes("BOTH").Should().BeTrue();
        GiftRedemption.NeedsRoomTypes("EXTERIOR").Should().BeFalse();
    }
}
