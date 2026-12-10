using FluentAssertions;
using NSubstitute;
using Spark.Application.AdminPricing;
using Spark.Application.Authorization;
using Spark.Application.Identity;
using Spark.Application.Locations;
using Spark.Application.Staffing;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;
using Spark.Domain.Locations;
using Spark.Domain.Orders;
using Spark.Domain.Staffing;

namespace Spark.Application.Tests.Staffing;

public class StaffAccountServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeRepo : IStaffAccountRepository
    {
        public List<StaffUser> Staff { get; } = [];
        public List<StaffAccountEvent> Events { get; } = [];
        public List<RequestSource> Requests { get; } = [];
        public List<ChangeRequestDecision> Decisions { get; } = [];

        public Task<IReadOnlyList<StaffUser>> ListLocationStaffAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<StaffUser>>(Staff.Where(s => s.Role != StaffRole.CentralAdmin).ToList());
        public Task<StaffUser?> FindStaffAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Staff.FirstOrDefault(s => s.Id == id));
        public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default) => Task.FromResult(Staff.Any(s => s.NormalizedEmail == normalizedEmail));
        public Task AddStaffAsync(StaffUser user, StaffAccountEvent auditEvent, CancellationToken ct = default) { Staff.Add(user); Events.Add(auditEvent); return Task.CompletedTask; }
        public Task SaveDeactivatedAsync(StaffUser user, StaffAccountEvent auditEvent, CancellationToken ct = default) { Events.Add(auditEvent); return Task.CompletedTask; }
        public Task<IReadOnlyList<RequestSource>> ListRequestsAsync(IReadOnlyCollection<Guid>? locationIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RequestSource>>(Requests.Where(r => locationIds is null || (r.Request.LocationId is { } l && locationIds.Contains(l))).ToList());
        public Task<RequestSource?> FindRequestAsync(Guid requestId, CancellationToken ct = default) => Task.FromResult(Requests.FirstOrDefault(r => r.Request.Id == requestId));
        public Task<IReadOnlyList<RequestSource>> ListRequestsForOrderAsync(Guid orderId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RequestSource>>(Requests.Where(r => r.Request.OrderId == orderId).ToList());
        public Task SaveDecisionAsync(Guid requestId, string status, ChangeRequestDecision decision, CancellationToken ct = default)
        {
            Decisions.Add(decision);
            var i = Requests.FindIndex(r => r.Request.Id == requestId);
            Requests[i] = Requests[i] with { Decision = decision };
            return Task.CompletedTask;
        }
    }

    private readonly FakeRepo _repo = new();
    private readonly Location _plano = Location.Create("Plano", "America/Chicago", ["75074"], 2);
    private readonly Location _austin = Location.Create("Austin", "America/Chicago", ["78701"], 2);
    private readonly ILocationRepository _locations = Substitute.For<ILocationRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly IAuditLog _audit = Substitute.For<IAuditLog>();
    private readonly IChangeDecisionNotifier _notifier = Substitute.For<IChangeDecisionNotifier>();
    private readonly StaffAccountService _sut;

    public StaffAccountServiceTests()
    {
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);
        _locations.ListAsync(Arg.Any<CancellationToken>()).Returns([_plano, _austin]);
        _locations.FindAsync(_plano.Id, Arg.Any<CancellationToken>()).Returns(_plano);
        _locations.FindAsync(_austin.Id, Arg.Any<CancellationToken>()).Returns(_austin);
        _hasher.Hash(Arg.Any<string>()).Returns(c => "hash:" + c.Arg<string>());
        _audit.RecordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        _notifier.SendAsync(Arg.Any<ChangeDecisionMessage>(), Arg.Any<CancellationToken>()).Returns(true);
        _sut = new StaffAccountService(_repo, _locations, _hasher, _audit, _notifier, clock);
    }

    private StaffPrincipal Admin(Location? l = null) => new(Guid.NewGuid(), StaffRole.LocationAdmin, [(l ?? _plano).Id]);
    private StaffPrincipal Crew(Location? l = null) => new(Guid.NewGuid(), StaffRole.LocationCrewManager, [(l ?? _plano).Id]);
    private static StaffPrincipal Central() => new(Guid.NewGuid(), StaffRole.CentralAdmin, []);

    private StaffUser AddStaff(string name, StaffRole role, Location? l = null)
    {
        var u = StaffUser.Create($"{name.Replace(' ', '.').ToLowerInvariant()}@spark.example", name, "h", role, role == StaffRole.CentralAdmin ? [] : [(l ?? _plano).Id]);
        _repo.Staff.Add(u);
        return u;
    }

    private RequestSource AddRequest(string type = ChangeRequestTypes.Change, Location? l = null, bool refund = false, string? email = "jordan@example.com")
    {
        var loc = l ?? _plano;
        var r = ChangeRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), loc.Id, type, "Move the install", null, Now.AddHours(-3));
        var s = new RequestSource(r, null, "SP-10482", "Jordan Rivera", email, refund);
        _repo.Requests.Add(s);
        return s;
    }

    // ---- AC-106 ----
    [Fact]
    public async Task CreateAsync_WhenLocationAdmin_ShouldSaveCrewManagerForOwnLocationAndAuditIt()
    {
        var admin = Admin();

        var r = await _sut.CreateAsync(admin, new CreateStaffInput("Riley Gomez", "Riley@Spark.example", "LOCATION_CREW_MANAGER", null));

        r.Outcome.Should().Be(StaffOutcome.Ok);
        r.Value!.Account.Role.Should().Be("LOCATION_CREW_MANAGER");
        r.Value.Account.Locations.Should().ContainSingle(l => l.Id == _plano.Id);
        r.Value.TemporaryPassword.Should().NotBeNullOrWhiteSpace();
        var saved = _repo.Staff.Should().ContainSingle().Subject;
        saved.PasswordHash.Should().Be("hash:" + r.Value.TemporaryPassword).And.NotBe(r.Value.TemporaryPassword);
        saved.NormalizedEmail.Should().Be("riley@spark.example");
        var ev = _repo.Events.Should().ContainSingle().Subject;
        (ev.Action, ev.ActorId, ev.TargetStaffId, ev.LocationId).Should().Be((StaffAccountEvent.Created, admin.StaffId, saved.Id, (Guid?)_plano.Id));
    }

    [Theory]
    [InlineData("CENTRAL_ADMIN")]
    [InlineData("LOCATION_ADMIN")]
    public async Task CreateAsync_WhenLocationAdminAsksForAnAdminRole_ShouldBeForbiddenAndSaveNothing(string role)
    {
        var r = await _sut.CreateAsync(Admin(), new CreateStaffInput("Eve", "eve@spark.example", role, null));

        r.Outcome.Should().Be(StaffOutcome.Forbidden);
        _repo.Staff.Should().BeEmpty();
        _repo.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_WhenLocationAdminTargetsAnotherLocation_ShouldBeForbidden()
    {
        var r = await _sut.CreateAsync(Admin(_plano), new CreateStaffInput("Eve", "eve@spark.example", null, _austin.Id));

        r.Outcome.Should().Be(StaffOutcome.Forbidden);
        _repo.Staff.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_WhenCrewManager_ShouldBeForbidden()
    {
        (await _sut.CreateAsync(Crew(), new CreateStaffInput("Eve", "eve@spark.example", null, null))).Outcome.Should().Be(StaffOutcome.Forbidden);
    }

    [Fact]
    public async Task CreateAsync_WhenCentralAdmin_ShouldNeedALocationAndThenCreateThere()
    {
        var central = Central();

        var missing = await _sut.CreateAsync(central, new CreateStaffInput("Eve", "eve@spark.example", null, null));
        var ok = await _sut.CreateAsync(central, new CreateStaffInput("Eve", "eve@spark.example", null, _austin.Id));
        var admin = await _sut.CreateAsync(central, new CreateStaffInput("Mal", "mal@spark.example", "CENTRAL_ADMIN", _austin.Id));

        missing.Outcome.Should().Be(StaffOutcome.Invalid);
        missing.Errors.Should().ContainKey("locationId");
        ok.Outcome.Should().Be(StaffOutcome.Ok);
        ok.Value!.Account.Locations.Single().Id.Should().Be(_austin.Id);
        admin.Outcome.Should().Be(StaffOutcome.Forbidden);
    }

    [Fact]
    public async Task CreateAsync_WhenInputIsBad_ShouldReturnFieldErrors()
    {
        AddStaff("Sam Patel", StaffRole.LocationCrewManager);

        var bad = await _sut.CreateAsync(Admin(), new CreateStaffInput(" ", "not-an-email", null, null));
        var dup = await _sut.CreateAsync(Admin(), new CreateStaffInput("Sam P", "SAM.PATEL@spark.example", null, null));
        var role = await _sut.CreateAsync(Admin(), new CreateStaffInput("Sam P", "sp@spark.example", "WIZARD", null));
        var none = await _sut.CreateAsync(Admin(), null);

        bad.Outcome.Should().Be(StaffOutcome.Invalid);
        bad.Errors.Should().ContainKeys("name", "email");
        dup.Errors!["email"].Should().Contain("already");
        role.Errors.Should().ContainKey("role");
        none.Outcome.Should().Be(StaffOutcome.Invalid);
    }

    [Fact]
    public async Task ListAsync_ShouldShowOnlyStaffOfTheAdminsLocationAndNoCentralAdmins()
    {
        AddStaff("Maria Lopez", StaffRole.LocationAdmin);
        AddStaff("Sam Patel", StaffRole.LocationCrewManager);
        AddStaff("Austin Crew", StaffRole.LocationCrewManager, _austin);
        AddStaff("Chief", StaffRole.CentralAdmin);

        var plano = await _sut.ListAsync(Admin(), null);
        var all = await _sut.ListAsync(Central(), null);
        var otherLocation = await _sut.ListAsync(Admin(_plano), _austin.Id);

        plano.Value!.Scope.Select(s => s.Name).Should().Equal("Plano");
        plano.Value.Items.Select(i => i.Name).Should().Equal("Maria Lopez", "Sam Patel");
        plano.Value.Items.Single(i => i.Name == "Maria Lopez").CanDeactivate.Should().BeFalse();
        plano.Value.Items.Single(i => i.Name == "Sam Patel").CanDeactivate.Should().BeTrue();
        all.Value!.Items.Select(i => i.Name).Should().Equal("Austin Crew", "Maria Lopez", "Sam Patel");
        otherLocation.Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.ListAsync(Crew(), null)).Outcome.Should().Be(StaffOutcome.Forbidden);
    }

    [Fact]
    public async Task DeactivateAsync_WhenOwnCrewManager_ShouldDeactivateAndAudit()
    {
        var sam = AddStaff("Sam Patel", StaffRole.LocationCrewManager);
        var admin = Admin();

        var r = await _sut.DeactivateAsync(admin, sam.Id);

        r.Outcome.Should().Be(StaffOutcome.Ok);
        r.Value!.Active.Should().BeFalse();
        sam.Active.Should().BeFalse();
        _repo.Events.Should().ContainSingle(e => e.Action == StaffAccountEvent.Deactivated && e.ActorId == admin.StaffId && e.TargetStaffId == sam.Id);
    }

    [Fact]
    public async Task DeactivateAsync_WhenAlreadyInactive_ShouldNotAuditAgain()
    {
        var sam = AddStaff("Sam Patel", StaffRole.LocationCrewManager);
        await _sut.DeactivateAsync(Admin(), sam.Id);

        var again = await _sut.DeactivateAsync(Admin(), sam.Id);

        again.Outcome.Should().Be(StaffOutcome.Ok);
        _repo.Events.Should().ContainSingle();
    }

    [Fact]
    public async Task DeactivateAsync_WhenNotAllowed_ShouldBeForbiddenOrNotFound()
    {
        var austinCrew = AddStaff("Austin Crew", StaffRole.LocationCrewManager, _austin);
        var planoAdmin = AddStaff("Maria Lopez", StaffRole.LocationAdmin);
        var chief = AddStaff("Chief", StaffRole.CentralAdmin);

        (await _sut.DeactivateAsync(Admin(_plano), austinCrew.Id)).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.DeactivateAsync(Admin(), planoAdmin.Id)).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.DeactivateAsync(Admin(), chief.Id)).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.DeactivateAsync(Crew(), austinCrew.Id)).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.DeactivateAsync(Admin(), Guid.NewGuid())).Outcome.Should().Be(StaffOutcome.NotFound);
        austinCrew.Active.Should().BeTrue();
        _repo.Events.Should().BeEmpty();
    }

    // ---- AC-107 ----
    [Fact]
    public async Task ListRequestsAsync_ShouldScopeToTheStaffMembersLocationsAndShowOpenOnlyByDefault()
    {
        var mine = AddRequest();
        AddRequest(l: _austin);
        var decided = AddRequest();
        await _sut.DecideAsync(Admin(), decided.Request.Id, new DecideInput("DENY", "No slot."));

        var open = await _sut.ListRequestsAsync(Admin(), null, null);
        var denied = await _sut.ListRequestsAsync(Admin(), "denied", null);
        var central = await _sut.ListRequestsAsync(Central(), "ALL", null);

        open.Value!.Items.Should().ContainSingle(i => i.Id == mine.Request.Id);
        open.Value.Items[0].OrderNumber.Should().Be("SP-10482");
        open.Value.Items[0].LocationName.Should().Be("Plano");
        denied.Value!.Items.Should().ContainSingle(i => i.Id == decided.Request.Id && i.DecisionReason == "No slot.");
        central.Value!.Items.Should().HaveCount(3);
        (await _sut.ListRequestsAsync(Admin(), null, _austin.Id)).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.ListRequestsAsync(Crew(), null, null)).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.ListRequestsAsync(Admin(), "BOGUS", null)).Outcome.Should().Be(StaffOutcome.Invalid);
    }

    [Theory]
    [InlineData("APPROVE", "APPROVED")]
    [InlineData("deny", "DENIED")]
    public async Task DecideAsync_WhenOwnLocationAdmin_ShouldSetStatusAuditAndEmailTheCustomer(string decision, string status)
    {
        var req = AddRequest();
        var admin = Admin();

        var r = await _sut.DecideAsync(admin, req.Request.Id, new DecideInput(decision, "  Dec 16 is available. "));

        r.Outcome.Should().Be(StaffOutcome.Ok);
        r.Value!.Request.Status.Should().Be(status);
        r.Value.Request.DecisionReason.Should().Be("Dec 16 is available.");
        r.Value.CustomerEmailed.Should().BeTrue();
        _repo.Decisions.Should().ContainSingle(d => d.Outcome == status && d.DecidedBy == admin.StaffId && d.AuditEntryId == r.Value.AuditEntryId);
        await _audit.Received(1).RecordAsync(admin.StaffId, AuditEntry.AreaRefund, Arg.Is<string>(a => a.Contains(req.Request.Number)), "OPEN", Arg.Is<string?>(a => a!.Contains("Dec 16")), Arg.Any<CancellationToken>());
        await _notifier.Received(1).SendAsync(
            Arg.Is<ChangeDecisionMessage>(m => m.ToEmail == "jordan@example.com" && m.RequestNumber == req.Request.Number && m.Approved == (status == "APPROVED")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DecideAsync_WhenCentralAdmin_ShouldDecideAnyLocation()
    {
        var req = AddRequest(l: _austin);

        (await _sut.DecideAsync(Central(), req.Request.Id, new DecideInput("APPROVE", "OK"))).Outcome.Should().Be(StaffOutcome.Ok);
    }

    [Fact]
    public async Task DecideAsync_WhenAdminOfAnotherLocationOrCrew_ShouldBeForbiddenAndChangeNothing()
    {
        var req = AddRequest(l: _plano);

        (await _sut.DecideAsync(Admin(_austin), req.Request.Id, new DecideInput("APPROVE", "OK"))).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.DecideAsync(Crew(), req.Request.Id, new DecideInput("APPROVE", "OK"))).Outcome.Should().Be(StaffOutcome.Forbidden);

        _repo.Decisions.Should().BeEmpty();
        await _audit.DidNotReceiveWithAnyArgs().RecordAsync(default, default!, default!, default, default, default);
        await _notifier.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task DecideAsync_WhenRequestHasNoLocation_ShouldBeCentralAdminOnly()
    {
        var r = ChangeRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, ChangeRequestTypes.Change, "x", null, Now);
        _repo.Requests.Add(new RequestSource(r, null, "SP-1", "J", null, false));

        (await _sut.DecideAsync(Admin(), r.Id, new DecideInput("APPROVE", "OK"))).Outcome.Should().Be(StaffOutcome.Forbidden);
        var central = await _sut.DecideAsync(Central(), r.Id, new DecideInput("APPROVE", "OK"));
        central.Outcome.Should().Be(StaffOutcome.Ok);
        central.Value!.CustomerEmailed.Should().BeFalse();
    }

    [Fact]
    public async Task DecideAsync_WhenInputIsInvalid_ShouldReturnErrorsAndNotDecide()
    {
        var req = AddRequest();

        var noReason = await _sut.DecideAsync(Admin(), req.Request.Id, new DecideInput("APPROVE", " "));
        var badWord = await _sut.DecideAsync(Admin(), req.Request.Id, new DecideInput("MAYBE", "x"));
        var tooLong = await _sut.DecideAsync(Admin(), req.Request.Id, new DecideInput("DENY", new string('x', 1001)));

        noReason.Errors.Should().ContainKey("reason");
        badWord.Errors.Should().ContainKey("decision");
        tooLong.Errors.Should().ContainKey("reason");
        _repo.Decisions.Should().BeEmpty();
        (await _sut.DecideAsync(Admin(), req.Request.Id, null)).Outcome.Should().Be(StaffOutcome.Invalid);
    }

    [Fact]
    public async Task DecideAsync_WhenAlreadyDecidedOrMissing_ShouldConflictOrNotFound()
    {
        var req = AddRequest();
        await _sut.DecideAsync(Admin(), req.Request.Id, new DecideInput("APPROVE", "OK"));

        var again = await _sut.DecideAsync(Admin(), req.Request.Id, new DecideInput("DENY", "Changed my mind"));

        again.Outcome.Should().Be(StaffOutcome.Conflict);
        _repo.Decisions.Should().ContainSingle();
        (await _sut.DecideAsync(Admin(), Guid.NewGuid(), new DecideInput("APPROVE", "OK"))).Outcome.Should().Be(StaffOutcome.NotFound);
    }

    [Fact]
    public async Task DecideAsync_WhenEmailFails_ShouldStillSaveAndReportNotEmailed()
    {
        _notifier.SendAsync(Arg.Any<ChangeDecisionMessage>(), Arg.Any<CancellationToken>()).Returns(false);
        var req = AddRequest();

        var r = await _sut.DecideAsync(Admin(), req.Request.Id, new DecideInput("APPROVE", "OK"));

        r.Outcome.Should().Be(StaffOutcome.Ok);
        r.Value!.CustomerEmailed.Should().BeFalse();
        _repo.Decisions.Should().ContainSingle();
    }

    // ---- AC-108 ----
    [Fact]
    public async Task DecideAsync_WhenApprovingACancellation_ShouldCreateNoRefundAndFlagRefundPending()
    {
        var req = AddRequest(ChangeRequestTypes.Cancel);

        var r = await _sut.DecideAsync(Admin(), req.Request.Id, new DecideInput("APPROVE", "Cancelled per policy."));

        r.Value!.RefundCreated.Should().BeFalse();
        r.Value.Request.RefundPending.Should().BeTrue();
        var flag = await _sut.GetRefundFlagAsync(Admin(), req.Request.OrderId);
        flag.Value.Should().Be(new RefundFlagView(true, req.Request.Number));
        // The service has no refund port at all: the only writes are the decision row and the audit entry (the API test checks the refund table stays empty).
        _repo.Decisions.Should().ContainSingle();
    }

    [Fact]
    public async Task GetRefundFlagAsync_ShouldBeFalseForChangesDenialsAndRefundedOrders_AndHiddenFromCrewAndOtherLocations()
    {
        var change = AddRequest();
        await _sut.DecideAsync(Admin(), change.Request.Id, new DecideInput("APPROVE", "OK"));
        var denied = AddRequest(ChangeRequestTypes.Cancel);
        await _sut.DecideAsync(Admin(), denied.Request.Id, new DecideInput("DENY", "No"));
        var refunded = AddRequest(ChangeRequestTypes.Cancel, refund: true);
        await _sut.DecideAsync(Admin(), refunded.Request.Id, new DecideInput("APPROVE", "OK"));
        var cancel = AddRequest(ChangeRequestTypes.Cancel);
        await _sut.DecideAsync(Admin(), cancel.Request.Id, new DecideInput("APPROVE", "OK"));

        (await _sut.GetRefundFlagAsync(Admin(), change.Request.OrderId)).Value!.RefundPending.Should().BeFalse();
        (await _sut.GetRefundFlagAsync(Admin(), denied.Request.OrderId)).Value!.RefundPending.Should().BeFalse();
        (await _sut.GetRefundFlagAsync(Admin(), refunded.Request.OrderId)).Value!.RefundPending.Should().BeFalse();
        (await _sut.GetRefundFlagAsync(Admin(), Guid.NewGuid())).Value!.RefundPending.Should().BeFalse();
        (await _sut.GetRefundFlagAsync(Central(), cancel.Request.OrderId)).Value!.RefundPending.Should().BeTrue();
        (await _sut.GetRefundFlagAsync(Crew(), cancel.Request.OrderId)).Outcome.Should().Be(StaffOutcome.Forbidden);
        (await _sut.GetRefundFlagAsync(Admin(_austin), cancel.Request.OrderId)).Outcome.Should().Be(StaffOutcome.Forbidden);
    }

    [Fact]
    public void Rules_ShouldValidateRolesNamesAndDecisions()
    {
        StaffAccountRules.ParseRole("location_admin").Should().Be(StaffRole.LocationAdmin);
        StaffAccountRules.ParseRole("x").Should().BeNull();
        StaffAccountRules.Validate(new string('n', 101), "a@b").Should().ContainKeys("name", "email");
        StaffAccountRules.Validate("Ok", "ok@spark.example").Should().BeEmpty();
        ChangeRequestDecision.StatusFor("Approve").Should().Be(ChangeRequestStatus.Approved);
        ChangeRequestDecision.StatusFor(null).Should().BeNull();
        var act = () => StaffAccountEvent.Create("BOGUS", Guid.NewGuid(), Guid.NewGuid(), StaffRole.LocationCrewManager, null, Now);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
