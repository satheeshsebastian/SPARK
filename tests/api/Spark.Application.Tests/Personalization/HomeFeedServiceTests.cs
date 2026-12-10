using FluentAssertions;
using NSubstitute;
using Spark.Application.Catalog;
using Spark.Application.Customers;
using Spark.Application.Loyalty;
using Spark.Application.Personalization;
using Spark.Domain.Catalog;
using Spark.Domain.Loyalty;
using Spark.Domain.Personalization;

namespace Spark.Application.Tests.Personalization;

public class HomeFeedServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Account = Guid.NewGuid();

    private static PackageCatalogEntry Entry(string name, string collection, string summary, string[]? rooms = null, string[]? areas = null) =>
        new(Guid.NewGuid(), name, collection, null, null, summary, new FromPrice(39000, 29000), 3, ["Essential"], rooms ?? ["Living room"], areas ?? ["Porch"], [], []);

    private sealed class Fixture
    {
        public IPreferenceService Prefs { get; } = Substitute.For<IPreferenceService>();
        public IPackageCatalogService Catalog { get; } = Substitute.For<IPackageCatalogService>();
        public ILoyaltyLedgerService Loyalty { get; } = Substitute.For<ILoyaltyLedgerService>();
        public IHomeFeedRepository Repo { get; } = Substitute.For<IHomeFeedRepository>();
        public HomeFeedService Svc { get; }

        public Fixture(PreferencesDto prefs, int balance, params PackageCatalogEntry[] packages)
        {
            Prefs.GetAsync(Account, Arg.Any<CancellationToken>()).Returns(prefs);
            Catalog.ListAsync(Arg.Any<PackageCatalogFilter>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PackageCatalogEntry>>(packages));
            Loyalty.GetSummaryAsync(Account, Arg.Any<CancellationToken>()).Returns(new LoyaltySummary(balance, [], []));
            Loyalty.Rewards().Returns([new LoyaltyReward("R25", "$25 off", 500, 2500), new LoyaltyReward("R60", "$60 off", 1200, 6000)]);
            var time = Substitute.For<TimeProvider>();
            time.GetUtcNow().Returns(Now);
            Svc = new HomeFeedService(Prefs, Catalog, Loyalty, Repo, time);
        }
    }

    private static readonly PackageCatalogEntry Cottage = Entry("Spring Cottage Blossom", "Spring", "Fresh florals");
    private static readonly PackageCatalogEntry Rustic = Entry("Fall Harvest", "Fall", "Warm rustic tones", ["Kitchen"], ["Yard"]);
    private static readonly PackageCatalogEntry Coastal = Entry("Summer Patio", "Summer", "Breezy blues", ["Dining room"], ["Porch"]);

    // AC-104
    [Fact]
    public async Task Get_WhenStylesStated_ShouldListOnlyMatchingPackages()
    {
        var f = new Fixture(new PreferencesDto([], ["Cottage"], [], null), 0, Cottage, Rustic, Coastal);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.Matched);

        feed.Packages.Should().Equal(Cottage);
        feed.NewUser.Should().BeFalse();
    }

    [Fact]
    public async Task Get_WhenRoomTypeOrColorStated_ShouldMatchRoomsAreasAndSummary()
    {
        var f = new Fixture(new PreferencesDto(["Yard", "dining room"], [], ["blues"], null), 0, Cottage, Rustic, Coastal);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.Matched);

        feed.Packages.Should().BeEquivalentTo([Rustic, Coastal]);
    }

    [Fact]
    public async Task Get_WhenBalanceCoversRewards_ShouldReturnBalanceAndOnlyEligibleOffers()
    {
        var f = new Fixture(new PreferencesDto([], ["Cottage"], [], null), 600, Cottage);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.Matched);

        feed.Balance.Should().Be(600);
        feed.Offers.Select(o => o.Id).Should().Equal("R25");
    }

    [Fact]
    public async Task Get_WhenBalanceCoversAllRewards_ShouldOrderCheapestFirst()
    {
        var f = new Fixture(new PreferencesDto([], ["Cottage"], [], null), 5000, Cottage);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.Matched);

        feed.Offers.Select(o => o.Id).Should().Equal("R25", "R60");
        feed.Offers[0].ValueMinor.Should().Be(2500);
    }

    // AC-105
    [Fact]
    public async Task Get_WhenScopeAll_ShouldListEveryPublishedPackageRegardlessOfInterests()
    {
        var f = new Fixture(new PreferencesDto([], ["Cottage"], [], null), 0, Cottage, Rustic, Coastal);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.All);

        feed.Packages.Should().Equal(Cottage, Rustic, Coastal);
        feed.Scope.Should().Be(HomeFeedScope.All);
    }

    [Fact]
    public async Task Get_WhenScopeAllAndNoInterests_ShouldStillListEveryPackage()
    {
        var f = new Fixture(new PreferencesDto([], [], [], null), 0, Cottage, Rustic);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.All);

        feed.Packages.Should().HaveCount(2);
    }

    [Fact]
    public async Task Get_WhenNoInterestsAndNoVisit_ShouldBeNewUserWithNoMatches()
    {
        var f = new Fixture(new PreferencesDto([], [], [], null), 0, Cottage);
        f.Repo.FindVisitAsync(Account, Arg.Any<CancellationToken>()).Returns((HomeFeedVisit?)null);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.Matched);

        feed.NewUser.Should().BeTrue();
        feed.Packages.Should().BeEmpty();
        await f.Repo.Received(1).SaveVisitAsync(Arg.Is<HomeFeedVisit>(v => v.AccountId == Account && v.Visits == 1 && v.FirstVisitAt == Now), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_WhenReturningWithoutInterests_ShouldNotBeNewUserAndCountVisit()
    {
        var f = new Fixture(new PreferencesDto([], [], [], null), 0, Cottage);
        var earlier = HomeFeedVisit.Create(Account, Now.AddDays(-3));
        f.Repo.FindVisitAsync(Account, Arg.Any<CancellationToken>()).Returns(earlier);

        var feed = await f.Svc.GetAsync(Account, HomeFeedScope.Matched);

        feed.NewUser.Should().BeFalse();
        earlier.Visits.Should().Be(2);
        earlier.LastVisitAt.Should().Be(Now);
        earlier.FirstVisitAt.Should().Be(Now.AddDays(-3));
    }

    [Fact]
    public void Matches_WhenInterestsEmpty_ShouldMatchNothing()
    {
        HomeFeedRules.Matches(new HomeFeedInterests([], [], []), Cottage).Should().BeFalse();
    }

    [Fact]
    public void Constructor_WhenDependencyNull_ShouldThrow()
    {
        var act = () => new HomeFeedService(null!, Substitute.For<IPackageCatalogService>(), Substitute.For<ILoyaltyLedgerService>(), Substitute.For<IHomeFeedRepository>());

        act.Should().Throw<ArgumentNullException>();
    }
}
