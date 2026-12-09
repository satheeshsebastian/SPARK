using FluentAssertions;
using Spark.Application.Customers;
using Spark.Domain.Customers;

namespace Spark.Application.Tests.Customers;

public class CustomerProfileServiceTests
{
    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => start;
    }

    private sealed class FakeRepo : ICustomerProfileRepository
    {
        public Dictionary<Guid, (string Name, string Email)> Accounts { get; } = [];
        public Dictionary<string, (Guid Id, DateTimeOffset Expires)> Sessions { get; } = [];
        public Dictionary<Guid, CustomerProfile> Profiles { get; } = [];
        public List<CustomerHome> Homes { get; } = [];

        public Task<Guid?> FindAccountIdBySessionHashAsync(string h, DateTimeOffset now, CancellationToken ct = default) =>
            Task.FromResult<Guid?>(Sessions.TryGetValue(h, out var s) && s.Expires > now ? s.Id : null);
        public Task<(string Name, string Email)?> GetAccountContactAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult<(string, string)?>(Accounts.TryGetValue(id, out var a) ? a : null);
        public Task<CustomerProfile?> FindProfileAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Profiles.GetValueOrDefault(id));
        public Task SaveProfileAsync(CustomerProfile p, CancellationToken ct = default) { Profiles[p.AccountId] = p; return Task.CompletedTask; }
        public Task<IReadOnlyList<CustomerHome>> ListHomesAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CustomerHome>>(Homes.Where(h => h.AccountId == id).ToList());
        public Task<CustomerHome?> FindHomeAsync(Guid id, Guid homeId, CancellationToken ct = default) =>
            Task.FromResult(Homes.FirstOrDefault(h => h.Id == homeId && h.AccountId == id));
        public Task AddHomeAsync(CustomerHome h, CancellationToken ct = default) { Homes.Add(h); return Task.CompletedTask; }
        public Task SaveHomeAsync(CustomerHome h, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveHomeAsync(CustomerHome h, CancellationToken ct = default) { Homes.Remove(h); return Task.CompletedTask; }
    }

    private readonly FakeRepo _repo = new();
    private readonly CustomerProfileService _sut;
    private readonly Guid _me = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();

    public CustomerProfileServiceTests()
    {
        _sut = new CustomerProfileService(_repo, new FakeClock(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)));
        _repo.Accounts[_me] = ("Jordan Rivera", "jordan@example.com");
    }

    private static HomeRequest Home(string? street = "412 Maple St", string? state = "TX", string? zip = "75074", string? country = "US",
        string? type = "single-family", int? size = 2400, string? nickname = "Maple Street house", string? city = "Plano") =>
        new(nickname, street, city, state, zip, country, type, size, null);

    // ---- AC-007 ----
    [Fact]
    public async Task GetProfileAsync_WhenNeverSaved_ShouldSeedFromAccount()
    {
        var p = await _sut.GetProfileAsync(_me);
        p.Should().Be(new ProfileDto("Jordan Rivera", "jordan@example.com", null));
    }

    [Fact]
    public async Task UpdateProfileAsync_WhenValid_ShouldPersistAndReturnOnReload()
    {
        var r = await _sut.UpdateProfileAsync(_me, new UpdateProfileRequest(" Jordan R. ", "j@example.com", "(972) 555-0142"));

        r.Outcome.Should().Be(CustomerOutcome.Ok);
        (await _sut.GetProfileAsync(_me)).Should().Be(new ProfileDto("Jordan R.", "j@example.com", "(972) 555-0142"));
    }

    [Fact]
    public async Task UpdateProfileAsync_WhenBlankPhone_ShouldClearIt()
    {
        await _sut.UpdateProfileAsync(_me, new UpdateProfileRequest("J", "j@example.com", "9725550142"));
        await _sut.UpdateProfileAsync(_me, new UpdateProfileRequest("J", "j@example.com", "  "));
        (await _sut.GetProfileAsync(_me)).Phone.Should().BeNull();
    }

    [Theory]
    [InlineData("", "j@example.com", null, "name")]
    [InlineData("J", "not-an-email", null, "email")]
    [InlineData("J", "j@example.com", "12345", "phone")]
    [InlineData("J", "j@example.com", "call me maybe", "phone")]
    public async Task UpdateProfileAsync_WhenInvalid_ShouldReturnFieldErrorAndNotPersist(string name, string email, string? phone, string field)
    {
        var r = await _sut.UpdateProfileAsync(_me, new UpdateProfileRequest(name, email, phone));

        r.Outcome.Should().Be(CustomerOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
        (await _sut.GetProfileAsync(_me)).Name.Should().Be("Jordan Rivera");
    }

    // ---- AC-008 ----
    [Fact]
    public async Task AddHomeAsync_WhenUsHome_ShouldAppearInList()
    {
        var r = await _sut.AddHomeAsync(_me, Home(state: "tx"));

        r.Outcome.Should().Be(CustomerOutcome.Ok);
        r.Value!.State.Should().Be("TX");
        r.Value.HomeType.Should().Be("single-family");
        r.Value.Country.Should().Be("US");
        (await _sut.ListHomesAsync(_me)).Should().ContainSingle(h => h.Id == r.Value.Id && h.SizeSqFt == 2400);
    }

    [Theory]
    [InlineData("CA", "country")]
    [InlineData("MX", "country")]
    public async Task AddHomeAsync_WhenNonUsCountry_ShouldRejectWithCountryError(string country, string field)
    {
        var r = await _sut.AddHomeAsync(_me, Home(country: country));
        r.Outcome.Should().Be(CustomerOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
        _repo.Homes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ON")]
    [InlineData("XX")]
    [InlineData("")]
    public async Task AddHomeAsync_WhenNonUsState_ShouldRejectWithStateError(string state)
    {
        var r = await _sut.AddHomeAsync(_me, Home(state: state));
        r.Outcome.Should().Be(CustomerOutcome.Invalid);
        r.Errors.Should().ContainKey("state");
    }

    [Theory]
    [InlineData("M5V 2T6")]
    [InlineData("1234")]
    [InlineData("")]
    public async Task AddHomeAsync_WhenZipNotUs_ShouldRejectWithZipError(string zip)
    {
        var r = await _sut.AddHomeAsync(_me, Home(zip: zip));
        r.Errors.Should().ContainKey("zip");
        r.Errors!["zip"].Should().Contain("US");
    }

    [Fact]
    public async Task AddHomeAsync_WhenZipPlusFour_ShouldAccept()
    {
        (await _sut.AddHomeAsync(_me, Home(zip: "75074-1234"))).Outcome.Should().Be(CustomerOutcome.Ok);
    }

    [Theory]
    [InlineData(null, "type")]
    [InlineData("mansion", "type")]
    public async Task AddHomeAsync_WhenTypeInvalid_ShouldReject(string? type, string _)
    {
        (await _sut.AddHomeAsync(_me, Home(type: type))).Errors.Should().ContainKey("homeType");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(199)]
    [InlineData(50_001)]
    public async Task AddHomeAsync_WhenSizeOutOfRange_ShouldReject(int? size)
    {
        (await _sut.AddHomeAsync(_me, Home(size: size))).Errors.Should().ContainKey("sizeSqFt");
    }

    [Fact]
    public async Task AddHomeAsync_WhenStreetAndCityMissing_ShouldReportBothFields()
    {
        var r = await _sut.AddHomeAsync(_me, Home(street: " ", city: null));
        r.Errors.Should().ContainKeys("street", "city");
    }

    [Fact]
    public async Task AddHomeAsync_WhenLimitReached_ShouldReject()
    {
        for (var i = 0; i < CustomerProfileService.MaxHomes; i++) (await _sut.AddHomeAsync(_me, Home())).Outcome.Should().Be(CustomerOutcome.Ok);
        (await _sut.AddHomeAsync(_me, Home())).Outcome.Should().Be(CustomerOutcome.Invalid);
    }

    [Fact]
    public async Task UpdateHomeAsync_WhenValid_ShouldChangeTheHome()
    {
        var id = (await _sut.AddHomeAsync(_me, Home())).Value!.Id;

        var r = await _sut.UpdateHomeAsync(_me, id, Home(street: "1 New Rd", type: "condo", size: 900));

        r.Value!.Street.Should().Be("1 New Rd");
        (await _sut.ListHomesAsync(_me)).Single().HomeType.Should().Be("condo");
    }

    [Fact]
    public async Task UpdateHomeAsync_WhenInvalid_ShouldKeepOriginal()
    {
        var id = (await _sut.AddHomeAsync(_me, Home())).Value!.Id;

        var r = await _sut.UpdateHomeAsync(_me, id, Home(zip: "bad"));

        r.Outcome.Should().Be(CustomerOutcome.Invalid);
        (await _sut.ListHomesAsync(_me)).Single().Zip.Should().Be("75074");
    }

    [Fact]
    public async Task RemoveHomeAsync_WhenOwned_ShouldRemoveIt()
    {
        var id = (await _sut.AddHomeAsync(_me, Home())).Value!.Id;
        (await _sut.RemoveHomeAsync(_me, id)).Should().BeTrue();
        (await _sut.ListHomesAsync(_me)).Should().BeEmpty();
    }

    // ---- authorization / isolation ----
    [Fact]
    public async Task HomeOperations_WhenHomeBelongsToAnotherCustomer_ShouldBeNotFoundAndUnchanged()
    {
        var theirs = (await _sut.AddHomeAsync(_other, Home(street: "9 Other St"))).Value!.Id;

        (await _sut.GetHomeAsync(_me, theirs)).Outcome.Should().Be(CustomerOutcome.NotFound);
        (await _sut.UpdateHomeAsync(_me, theirs, Home(street: "hijack"))).Outcome.Should().Be(CustomerOutcome.NotFound);
        (await _sut.RemoveHomeAsync(_me, theirs)).Should().BeFalse();
        (await _sut.ListHomesAsync(_me)).Should().BeEmpty();
        (await _sut.ListHomesAsync(_other)).Single().Street.Should().Be("9 Other St");
    }

    [Fact]
    public async Task AuthenticateAsync_WhenCredentialUnknownExpiredOrBlank_ShouldReturnNull()
    {
        const string token = "session-token";
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        _repo.Sessions[hash] = (_me, new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero));

        (await _sut.AuthenticateAsync(token)).Should().Be(_me);
        (await _sut.AuthenticateAsync("other")).Should().BeNull();
        (await _sut.AuthenticateAsync(" ")).Should().BeNull();
        (await _sut.AuthenticateAsync(null)).Should().BeNull();
        (await _sut.AuthenticateAsync(new string('x', 300))).Should().BeNull();
        _repo.Sessions[hash] = (_me, new DateTimeOffset(2026, 12, 8, 11, 0, 0, TimeSpan.Zero));
        (await _sut.AuthenticateAsync(token)).Should().BeNull();
    }

    // ---- AC-009 ----
    [Fact]
    public async Task GetHomeAsync_WhenSeveralHomes_ShouldReturnOnlyTheSelectedHome()
    {
        var a = (await _sut.AddHomeAsync(_me, Home(street: "1 A St"))).Value!;
        var b = (await _sut.AddHomeAsync(_me, Home(street: "2 B St"))).Value!;

        var r = await _sut.GetHomeAsync(_me, b.Id);

        r.Value.Should().Be(b);
        r.Value!.Id.Should().NotBe(a.Id);
        (await _sut.ListHomesAsync(_me)).Should().HaveCount(2);
    }
}
