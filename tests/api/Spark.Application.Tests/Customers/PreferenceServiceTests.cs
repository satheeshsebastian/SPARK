using FluentAssertions;
using Spark.Application.Customers;
using Spark.Domain.Customers;

namespace Spark.Application.Tests.Customers;

public class PreferenceServiceTests
{
    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeRepo : IPreferenceRepository
    {
        public Dictionary<Guid, Preference> Items { get; } = [];
        public int Saves { get; private set; }
        public Task<Preference?> FindAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(Items.GetValueOrDefault(accountId));
        public Task SaveAsync(Preference p, CancellationToken ct = default) { Items[p.AccountId] = p; Saves++; return Task.CompletedTask; }
    }

    private readonly FakeRepo _repo = new();
    private readonly PreferenceService _sut;
    private readonly Guid _me = Guid.NewGuid();

    public PreferenceServiceTests() => _sut = new PreferenceService(_repo, new FakeClock(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)));

    private static PreferencesRequest Req(string[]? rooms = null, string[]? styles = null, string[]? colors = null, string? special = "Pet-safe please") =>
        new(rooms ?? ["Entryway", "Porch"], styles ?? ["Classic"], colors ?? ["Red and gold"], special);

    [Fact]
    public async Task Get_WhenNothingSaved_ShouldReturnEmptyPreferences()
    {
        var dto = await _sut.GetAsync(_me);
        dto.RoomTypes.Should().BeEmpty();
        dto.Styles.Should().BeEmpty();
        dto.Colors.Should().BeEmpty();
        dto.SpecialRequests.Should().BeNull();
    }

    [Fact]
    public async Task Save_WhenValid_ShouldPersistAndBeReadBack()
    {
        var r = await _sut.SaveAsync(_me, Req());
        r.Outcome.Should().Be(CustomerOutcome.Ok);

        var dto = await _sut.GetAsync(_me);
        dto.RoomTypes.Should().Equal("Entryway", "Porch");
        dto.Styles.Should().Equal("Classic");
        dto.Colors.Should().Equal("Red and gold");
        dto.SpecialRequests.Should().Be("Pet-safe please");
    }

    [Fact]
    public async Task Save_WhenCalledAgain_ShouldUpdateTheSameRecord()
    {
        await _sut.SaveAsync(_me, Req());
        var r = await _sut.SaveAsync(_me, Req(rooms: ["Kitchen"], styles: ["Modern", "Coastal"], colors: [], special: "  "));

        r.Outcome.Should().Be(CustomerOutcome.Ok);
        _repo.Items.Should().HaveCount(1);
        var dto = await _sut.GetAsync(_me);
        dto.RoomTypes.Should().Equal("Kitchen");
        dto.Styles.Should().Equal("Modern", "Coastal");
        dto.Colors.Should().BeEmpty();
        dto.SpecialRequests.Should().BeNull();
    }

    [Fact]
    public async Task Save_WhenSelectionsEmpty_ShouldBeAllowed()
    {
        var r = await _sut.SaveAsync(_me, new PreferencesRequest(null, null, null, null));
        r.Outcome.Should().Be(CustomerOutcome.Ok);
    }

    [Fact]
    public async Task Save_WhenDuplicatesOrDifferentCase_ShouldNormalise()
    {
        var r = await _sut.SaveAsync(_me, Req(rooms: ["porch", "Porch", " Yard "]));
        r.Value!.RoomTypes.Should().Equal("Porch", "Yard");
    }

    [Theory]
    [InlineData("roomTypes")]
    [InlineData("styles")]
    [InlineData("colors")]
    public async Task Save_WhenValueNotInList_ShouldBeInvalid(string field)
    {
        var req = field switch
        {
            "roomTypes" => Req(rooms: ["Garage"]),
            "styles" => Req(styles: ["Baroque"]),
            _ => Req(colors: ["Neon"]),
        };
        var r = await _sut.SaveAsync(_me, req);
        r.Outcome.Should().Be(CustomerOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
        _repo.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Save_WhenSpecialRequestsTooLong_ShouldBeInvalid()
    {
        var r = await _sut.SaveAsync(_me, Req(special: new string('x', PreferenceService.MaxSpecialRequests + 1)));
        r.Outcome.Should().Be(CustomerOutcome.Invalid);
        r.Errors.Should().ContainKey("specialRequests");

        (await _sut.SaveAsync(_me, Req(special: new string('x', PreferenceService.MaxSpecialRequests)))).Outcome.Should().Be(CustomerOutcome.Ok);
    }

    [Fact]
    public async Task Get_ShouldBeScopedToTheAccount()
    {
        await _sut.SaveAsync(_me, Req());
        var other = await _sut.GetAsync(Guid.NewGuid());
        other.RoomTypes.Should().BeEmpty();
        other.SpecialRequests.Should().BeNull();
    }
}
