using FluentAssertions;
using Spark.Application.Authorization;
using Spark.Application.Identity;
using Spark.Domain.Authorization;

namespace Spark.Application.Tests.Authorization;

public class StaffRoleServiceTests
{
    private const string Password = "Correct-Horse-9";
    private static readonly Guid Dallas = Guid.NewGuid();
    private static readonly Guid Atlanta = Guid.NewGuid();

    private sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FakeRepo : IStaffRepository
    {
        public List<StaffUser> Users { get; } = [];
        public List<StaffSession> Sessions { get; } = [];
        public Task<StaffUser?> FindByEmailAsync(string e, CancellationToken ct = default) => Task.FromResult(Users.FirstOrDefault(u => u.NormalizedEmail == e));
        public Task<StaffUser?> FindByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Users.FirstOrDefault(u => u.Id == id));
        public Task<StaffSession?> FindSessionAsync(string h, CancellationToken ct = default) => Task.FromResult(Sessions.FirstOrDefault(s => s.TokenHash == h));
        public Task AddSessionAsync(StaffSession s, CancellationToken ct = default) { Sessions.Add(s); return Task.CompletedTask; }
        public Task SaveAsync(StaffUser u, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static readonly IPasswordHasher Hasher = new Pbkdf2PasswordHasher();
    private static readonly string Hash = Hasher.Hash(Password);

    private static (StaffRoleService, FakeRepo, FakeTimeProvider) Build(StaffRole role = StaffRole.LocationCrewManager, params Guid[] locations)
    {
        var repo = new FakeRepo();
        repo.Users.Add(StaffUser.Create("alex@spark.example", "Alex", Hash, role, role == StaffRole.CentralAdmin ? [] : locations.Length > 0 ? locations : [Dallas]));
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        return (new StaffRoleService(repo, Hasher, time), repo, time);
    }

    private static StaffPrincipal P(StaffRole role, params Guid[] loc) => new(Guid.NewGuid(), role, loc);

    [Fact]
    public async Task SignIn_WhenValid_ShouldIssueTokenWithRoleAndLocationsAndStoreOnlyHash()
    {
        var (svc, repo, _) = Build(StaffRole.LocationAdmin, Dallas, Atlanta);

        var r = await svc.SignInAsync("  ALEX@spark.example ", Password);

        r.Outcome.Should().Be(StaffSignInOutcome.Success);
        r.Principal!.Role.Should().Be(StaffRole.LocationAdmin);
        r.Principal.LocationIds.Should().BeEquivalentTo([Dallas, Atlanta]);
        repo.Sessions.Should().ContainSingle().Which.TokenHash.Should().NotBe(r.AccessToken);
    }

    [Theory]
    [InlineData(null, Password)]
    [InlineData("alex@spark.example", null)]
    [InlineData("alex@spark.example", "wrong-password-1!")]
    [InlineData("customer@example.com", Password)]
    [InlineData("", "")]
    public async Task SignIn_WhenInvalidOrNotStaff_ShouldReturnInvalidCredentials(string? email, string? pw)
    {
        var (svc, repo, _) = Build();
        (await svc.SignInAsync(email, pw)).Outcome.Should().Be(StaffSignInOutcome.InvalidCredentials);
        repo.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_WhenFiveFailures_ShouldLockEvenForCorrectPasswordThenUnlockAfter15Minutes()
    {
        var (svc, _, time) = Build();
        for (var i = 0; i < 5; i++) await svc.SignInAsync("alex@spark.example", "wrong-password-1!");

        (await svc.SignInAsync("alex@spark.example", Password)).Outcome.Should().Be(StaffSignInOutcome.InvalidCredentials);
        time.Advance(TimeSpan.FromMinutes(16));
        (await svc.SignInAsync("alex@spark.example", Password)).Outcome.Should().Be(StaffSignInOutcome.Success);
    }

    [Fact]
    public async Task Authenticate_ShouldClassifyStaffExpiredAndForeignTokens()
    {
        var (svc, _, time) = Build();
        var token = (await svc.SignInAsync("alex@spark.example", Password)).AccessToken!;

        (await svc.AuthenticateAsync(token)).Outcome.Should().Be(StaffAuthOutcome.Authenticated);
        (await svc.AuthenticateAsync("a-customer-access-token")).Outcome.Should().Be(StaffAuthOutcome.NotStaff);
        (await svc.AuthenticateAsync(null)).Outcome.Should().Be(StaffAuthOutcome.NotStaff);
        (await svc.AuthenticateAsync(new string('x', 500))).Outcome.Should().Be(StaffAuthOutcome.NotStaff);
        time.Advance(TimeSpan.FromHours(1));
        (await svc.AuthenticateAsync(token)).Outcome.Should().Be(StaffAuthOutcome.Expired);
    }

    [Fact]
    public async Task Authenticate_WhenStaffDeactivated_ShouldBeNotStaff()
    {
        var (svc, repo, _) = Build();
        var token = (await svc.SignInAsync("alex@spark.example", Password)).AccessToken!;
        repo.Users[0].Deactivate();

        (await svc.AuthenticateAsync(token)).Outcome.Should().Be(StaffAuthOutcome.NotStaff);
    }

    [Theory]
    [InlineData(StaffPermission.IssueRefunds)]
    [InlineData(StaffPermission.ChangePrices)]
    [InlineData(StaffPermission.ChangePackages)]
    [InlineData(StaffPermission.ChangeDiscountLoyaltyRules)]
    [InlineData(StaffPermission.ApproveChangeRequests)]
    [InlineData(StaffPermission.ManageRoles)]
    public void Authorize_WhenCrewManagerAttemptsRestrictedAction_ShouldDenyByRole(StaffPermission permission)
    {
        var (svc, _, _) = Build();
        svc.Authorize(P(StaffRole.LocationCrewManager, Dallas), [permission], null).Should().Be(AccessDecision.DeniedRole);
    }

    [Theory]
    [InlineData(StaffPermission.ViewBookings)]
    [InlineData(StaffPermission.UpdateOrderStatus)]
    [InlineData(StaffPermission.SetCapacity)]
    public void Authorize_WhenCrewManagerDoesOperations_ShouldAllow(StaffPermission permission)
    {
        var (svc, _, _) = Build();
        svc.Authorize(P(StaffRole.LocationCrewManager, Dallas), [permission], Dallas.ToString()).Should().Be(AccessDecision.Allowed);
    }

    [Fact]
    public void Authorize_ShouldFollowThePrototypeMatrixForAdminsAndCentral()
    {
        var (svc, _, _) = Build();
        svc.Authorize(P(StaffRole.LocationAdmin, Dallas), [StaffPermission.IssueRefunds], null).Should().Be(AccessDecision.Allowed);
        svc.Authorize(P(StaffRole.LocationAdmin, Dallas), [StaffPermission.ChangePrices], null).Should().Be(AccessDecision.DeniedRole);
        svc.Authorize(P(StaffRole.CentralAdmin), [StaffPermission.ChangePrices, StaffPermission.ManageRoles], null).Should().Be(AccessDecision.Allowed);
    }

    [Fact]
    public void Authorize_WhenOtherLocation_ShouldDenyForLocationStaffButNotCentral()
    {
        var (svc, _, _) = Build();
        var admin = P(StaffRole.LocationAdmin, Dallas);
        svc.Authorize(admin, [StaffPermission.ViewBookings], Atlanta.ToString()).Should().Be(AccessDecision.DeniedLocation);
        svc.Authorize(admin, [StaffPermission.ViewBookings], "not-a-guid").Should().Be(AccessDecision.DeniedLocation);
        svc.Authorize(P(StaffRole.CentralAdmin), [StaffPermission.ViewBookings], Atlanta.ToString()).Should().Be(AccessDecision.Allowed);
    }

    [Fact]
    public void Matrix_ShouldMatchPrototypeRows()
    {
        var (svc, _, _) = Build();
        var rows = svc.PermissionMatrix();
        rows.Should().HaveCount(9);
        rows.Single(r => r.Label.StartsWith("Issue refunds")).Permissions.Should().Equal(StaffPermission.IssueRefunds);
    }

    [Theory]
    [InlineData("POST", "/api/v1/staff/orders/42/refunds", StaffPermission.IssueRefunds)]
    [InlineData("PUT", "/api/v1/staff/pricing/items/3", StaffPermission.ChangePrices)]
    [InlineData("PUT", "/api/v1/staff/packages/7", StaffPermission.ChangePackages)]
    [InlineData("POST", "/api/v1/staff/discounts", StaffPermission.ChangeDiscountLoyaltyRules)]
    [InlineData("PATCH", "/api/v1/staff/loyalty/rules", StaffPermission.ChangeDiscountLoyaltyRules)]
    [InlineData("GET", "/api/v1/staff/roles", StaffPermission.ManageRoles)]
    [InlineData("DELETE", "/API/V1/STAFF/Refunds/9", StaffPermission.IssueRefunds)]
    public void Resolve_ShouldMapSensitiveRoutesToPermissions(string method, string path, StaffPermission expected) =>
        StaffRouteRules.Resolve(method, path).Should().Contain(expected);

    [Fact]
    public void Resolve_WhenReadOnlyOrOrdinary_ShouldOnlyNeedStaffAccess()
    {
        StaffRouteRules.Resolve("GET", "/api/v1/staff/packages").Should().Equal(StaffPermission.StaffAccess);
        StaffRouteRules.Resolve("GET", "/api/v1/staff/bookings").Should().Equal(StaffPermission.StaffAccess);
    }

    [Fact]
    public void IsStaffPath_ShouldMatchSegmentBoundariesOnly()
    {
        StaffRouteRules.IsStaffPath("/api/v1/staff").Should().BeTrue();
        StaffRouteRules.IsStaffPath("/api/V1/Staff/x").Should().BeTrue();
        StaffRouteRules.IsStaffPath("/api/v1/staffing").Should().BeFalse();
        StaffRouteRules.IsStaffAuthPath("/api/v1/staff/auth/signin").Should().BeTrue();
        StaffRouteRules.IsStaffAuthPath("/api/v1/staff/authors").Should().BeFalse();
    }

    [Fact]
    public void StaffUser_Create_ShouldValidateInvariants()
    {
        Action noLocation = () => StaffUser.Create("a@b.co", "A", "h", StaffRole.LocationAdmin, []);
        noLocation.Should().Throw<ArgumentException>();
        Action badRole = () => StaffUser.Create("a@b.co", "A", "h", (StaffRole)99, [Dallas]);
        badRole.Should().Throw<ArgumentOutOfRangeException>();
        Action noName = () => StaffUser.Create("a@b.co", " ", "h", StaffRole.CentralAdmin, []);
        noName.Should().Throw<ArgumentException>();
    }
}
