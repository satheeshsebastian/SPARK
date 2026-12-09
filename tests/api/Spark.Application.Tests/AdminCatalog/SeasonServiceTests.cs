using FluentAssertions;
using Spark.Application.AdminCatalog;
using Spark.Domain.AdminCatalog;

namespace Spark.Application.Tests.AdminCatalog;

public class SeasonServiceTests
{
    private sealed class FakeRepo : ISeasonRepository
    {
        public List<Season> Seasons { get; } = [];
        public int Saves { get; private set; }
        public Task<IReadOnlyList<Season>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Season>>(Seasons.ToList());
        public Task<Season?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Seasons.FirstOrDefault(s => s.Id == id));
        public Task<bool> ExistsAsync(string collection, int year, Guid? exceptId, CancellationToken ct = default) =>
            Task.FromResult(Seasons.Any(s => s.Collection == collection && s.Year == year && s.Id != exceptId));
        public Task AddAsync(Season season, CancellationToken ct = default) { Seasons.Add(season); return Task.CompletedTask; }
        public Task SaveAsync(Season season, CancellationToken ct = default) { Saves++; return Task.CompletedTask; }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static (SeasonService, FakeRepo) Build(string today = "2027-03-01")
    {
        var repo = new FakeRepo();
        return (new SeasonService(repo, new FixedTime(DateTimeOffset.Parse(today + "T12:00:00Z"))), repo);
    }

    private static DateOnly D(string s) => DateOnly.Parse(s);

    private static SeasonInput Input(string collection = "Summer", int year = 2027, string opens = "2027-03-01", string closes = "2027-06-01",
        string start = "2027-06-01", string end = "2027-08-31") =>
        new(collection, year, D(opens), D(closes), D(start), D(end));

    // ---- AC-027 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_WhenValid_ShouldSaveWindows()
    {
        var (svc, repo) = Build();

        var r = await svc.CreateAsync(Input());

        r.Outcome.Should().Be(SeasonOutcome.Ok);
        r.Season!.BookingOpens.Should().Be(D("2027-03-01"));
        r.Season.BookingCloses.Should().Be(D("2027-06-01"));
        repo.Seasons.Should().ContainSingle();
    }

    [Fact]
    public async Task Update_WhenWindowChanges_ShouldPersistNewDates()
    {
        var (svc, repo) = Build();
        var id = (await svc.CreateAsync(Input())).Season!.Id;

        var r = await svc.UpdateAsync(id, Input(opens: "2027-04-01", closes: "2027-05-01"));

        r.Outcome.Should().Be(SeasonOutcome.Ok);
        repo.Seasons[0].BookingOpens.Should().Be(D("2027-04-01"));
        repo.Saves.Should().Be(1);
    }

    [Fact]
    public async Task Storefront_ShouldReflectBookingWindowOnEachDay()
    {
        var (_, repo) = Build();
        var window = Input(opens: "2027-03-01", closes: "2027-06-01");
        await new SeasonService(repo).CreateAsync(window);

        async Task<SeasonAvailability> On(string day) =>
            (await new SeasonService(repo, new FixedTime(DateTimeOffset.Parse(day + "T00:00:00Z"))).StorefrontAsync()).Single().Availability;

        (await On("2027-02-28")).Should().Be(SeasonAvailability.Upcoming);
        (await On("2027-03-01")).Should().Be(SeasonAvailability.Open);
        (await On("2027-06-01")).Should().Be(SeasonAvailability.Open);
        (await On("2027-06-02")).Should().Be(SeasonAvailability.Closed);
    }

    [Fact]
    public async Task Storefront_WhenWindowEdited_ShouldChangeAvailability()
    {
        var (svc, _) = Build("2027-03-15");
        var id = (await svc.CreateAsync(Input(opens: "2027-04-01", closes: "2027-06-01"))).Season!.Id;
        (await svc.StorefrontAsync()).Single().Availability.Should().Be(SeasonAvailability.Upcoming);

        await svc.UpdateAsync(id, Input(opens: "2027-03-01", closes: "2027-06-01"));

        (await svc.StorefrontAsync()).Single().Availability.Should().Be(SeasonAvailability.Open);
    }

    [Fact]
    public async Task List_ShouldOrderByBookingOpens()
    {
        var (svc, _) = Build();
        await svc.CreateAsync(Input("Fall", opens: "2027-07-01", closes: "2027-10-15", start: "2027-09-15", end: "2027-11-15"));
        await svc.CreateAsync(Input("Spring", opens: "2027-01-05", closes: "2027-04-10", start: "2027-03-15", end: "2027-05-15"));

        (await svc.ListAsync()).Select(s => s.Collection).Should().Equal("Spring", "Fall");
    }

    // ---- validation / errors ------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_WhenClosesNotAfterOpens_ShouldBeInvalidWithPrototypeMessage()
    {
        var (svc, repo) = Build();

        var r = await svc.CreateAsync(Input(opens: "2027-06-01", closes: "2027-06-01"));

        r.Outcome.Should().Be(SeasonOutcome.Invalid);
        r.Errors!["bookingCloses"].Should().Be("Booking closes must be after it opens.");
        repo.Seasons.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WhenFieldsMissingOrUnsupported_ShouldReportEachField()
    {
        var (svc, _) = Build();

        var r = await svc.CreateAsync(new SeasonInput("Monsoon", 1999, null, null, null, null));

        r.Outcome.Should().Be(SeasonOutcome.Invalid);
        r.Errors!.Keys.Should().BeEquivalentTo("collection", "year", "bookingOpens", "bookingCloses", "serviceStart", "serviceEnd");
    }

    [Fact]
    public async Task Create_WhenServiceEndBeforeStart_ShouldBeInvalid()
    {
        var (svc, _) = Build();

        var r = await svc.CreateAsync(Input(start: "2027-08-31", end: "2027-06-01"));

        r.Errors!.Should().ContainKey("serviceEnd");
    }

    [Fact]
    public async Task Create_WhenSameCollectionAndYear_ShouldBeDuplicate()
    {
        var (svc, _) = Build();
        await svc.CreateAsync(Input());

        (await svc.CreateAsync(Input())).Outcome.Should().Be(SeasonOutcome.Duplicate);
    }

    [Fact]
    public async Task Update_WhenCollidesWithAnotherSeason_ShouldBeDuplicate()
    {
        var (svc, _) = Build();
        await svc.CreateAsync(Input("Summer"));
        var id = (await svc.CreateAsync(Input("Fall", opens: "2027-07-01", closes: "2027-10-15", start: "2027-09-15", end: "2027-11-15"))).Season!.Id;

        (await svc.UpdateAsync(id, Input("Summer"))).Outcome.Should().Be(SeasonOutcome.Duplicate);
    }

    [Fact]
    public async Task Update_WhenUnknownId_ShouldBeNotFound()
    {
        var (svc, _) = Build();

        (await svc.UpdateAsync(Guid.NewGuid(), Input())).Outcome.Should().Be(SeasonOutcome.NotFound);
    }

    [Fact]
    public async Task Update_WhenInvalid_ShouldLeaveSeasonUnchanged()
    {
        var (svc, repo) = Build();
        var id = (await svc.CreateAsync(Input())).Season!.Id;

        var r = await svc.UpdateAsync(id, Input(opens: "2027-06-01", closes: "2027-03-01"));

        r.Outcome.Should().Be(SeasonOutcome.Invalid);
        repo.Seasons[0].BookingOpens.Should().Be(D("2027-03-01"));
        repo.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Constructor_WhenRepoNull_ShouldThrow()
    {
        var act = () => new SeasonService(null!);
        act.Should().Throw<ArgumentNullException>();
        await Task.CompletedTask;
    }
}
