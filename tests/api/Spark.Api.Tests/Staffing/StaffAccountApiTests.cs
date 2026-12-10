using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Spark.Api.Tests.Health;
using Spark.Application.Identity;
using Spark.Application.Orders;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;
using Spark.Domain.Identity;
using Spark.Domain.Locations;
using Spark.Domain.Operations;
using Spark.Domain.Orders;
using Spark.Domain.Payments;
using Spark.Domain.Staffing;
using Spark.Infrastructure.Persistence;

namespace Spark.Api.Tests.Staffing;

public class StaffAccountApiTests
{
    private const string Password = "Correct-Horse-9";

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private sealed record World(SparkApiFactory App, Location Plano, Location Austin, Guid AccountId, Guid OrderId, ChangeRequest Change, ChangeRequest Cancel, ChangeRequest AustinRequest);

    private static SnapshotMoney M(long minor) => new(minor);

    private static string SnapshotJson() => new OrderSnapshot(
        1, "pv_1", "USD",
        [new SnapshotLine(
            Guid.NewGuid(), Guid.NewGuid(), "Fall Cozy Home", 7, "FALL", "Fall", 2026, "SIGNATURE", "BOTH", ["Interior"], "Fall Cozy Home (both parts)", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10), "Maple Lane", null,
            new SnapshotInterior(3, 3, ["Living room"], M(56000), 0, M(13000), [new SnapshotItem("Living room", "Mantel garland", "MG-1", 1, null)]),
            new SnapshotExterior(["Porch"], M(43000), []), [], M(100000), [], new SnapshotTax(M(8250), 8.25m, "TX"), M(108250))],
        M(100000), M(0), M(0), M(0), M(8250), M(108250), "ref").ToJson();

    private static async Task<World> Seed()
    {
        var app = new SparkApiFactory("InMemory", "staffing-" + Guid.NewGuid());
        var plano = Location.Create("Plano", "America/Chicago", ["75074"], 2);
        var austin = Location.Create("Austin", "America/Chicago", ["78701"], 2);
        var client = app.CreateClient();
        var email = $"cust-{Guid.NewGuid():N}@example.com";
        (await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, name = "Jordan Rivera" })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
        var account = await db.Set<Account>().FirstAsync(a => a.NormalizedEmail == Account.Normalize(email));
        var now = DateTimeOffset.UtcNow;
        db.Set<Location>().AddRange(plano, austin);
        var session = PaymentSession.Create(Guid.NewGuid(), account.Id, Guid.NewGuid(), PayModes.Full, null, false, 1, 108250, 108250, "cs_" + Guid.NewGuid().ToString("N"),
            SnapshotJson(), now.AddDays(-1), TimeSpan.FromMinutes(30));
        session.Confirm("evt_" + Guid.NewGuid().ToString("N"), null, now.AddDays(-1));
        db.Set<PaymentSession>().Add(session);
        var change = ChangeRequest.Create(Guid.NewGuid(), session.Id, account.Id, plano.Id, ChangeRequestTypes.Change, "Can we move the install to Dec 16?", null, now.AddHours(-2));
        var cancel = ChangeRequest.Create(Guid.NewGuid(), session.Id, account.Id, plano.Id, ChangeRequestTypes.Cancel, "Cancel the whole order", null, now.AddHours(-1));
        var other = ChangeRequest.Create(Guid.NewGuid(), session.Id, account.Id, austin.Id, ChangeRequestTypes.Change, "Austin request", null, now);
        db.Set<ChangeRequest>().AddRange(change, cancel, other);
        await db.SaveChangesAsync();
        return new World(app, plano, austin, account.Id, session.Id, change, cancel, other);
    }

    private static (HttpClient Client, Guid StaffId) Staff(World w, StaffRole role, Location? location = null)
    {
        var email = $"staff-{Guid.NewGuid():N}@spark.example";
        Guid id;
        using (var scope = w.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SparkDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var user = StaffUser.Create(email, "Maria Lopez", hasher.Hash(Password), role, role == StaffRole.CentralAdmin ? [] : [(location ?? w.Plano).Id]);
            db.Set<StaffUser>().Add(user);
            db.SaveChanges();
            id = user.Id;
        }
        var c = w.App.CreateClient();
        var res = c.PostAsJsonAsync("/api/v1/staff/auth/signin", new { email, password = Password }).GetAwaiter().GetResult();
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = JsonDocument.Parse(res.Content.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (c, id);
    }

    private static async Task<T> Db<T>(World w, Func<SparkDbContext, Task<T>> read)
    {
        using var scope = w.App.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<SparkDbContext>());
    }

    // ---- auth floor ----
    [Fact]
    public async Task Endpoints_WhenSignedOut_ShouldBeUnauthorized()
    {
        var w = await Seed();
        using var _ = w.App;
        var anon = w.App.CreateClient();

        (await anon.GetAsync("/api/v1/staff/accounts")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PostAsJsonAsync("/api/v1/staff/accounts", new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.GetAsync("/api/v1/staff/change-requests")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- AC-106 ----
    [Fact]
    public async Task CreateAccount_WhenLocationAdmin_ShouldSaveAuditAndAllowSignIn()
    {
        var w = await Seed();
        using var _ = w.App;
        var (admin, adminId) = Staff(w, StaffRole.LocationAdmin);

        var res = await admin.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "Riley Gomez", email = "riley@spark.example", role = "LOCATION_CREW_MANAGER" });

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await Json(res);
        body.GetProperty("account").GetProperty("role").GetString().Should().Be("LOCATION_CREW_MANAGER");
        body.GetProperty("account").GetProperty("locations")[0].GetProperty("name").GetString().Should().Be("Plano");
        body.GetProperty("audited").GetBoolean().Should().BeTrue();
        var temp = body.GetProperty("temporaryPassword").GetString()!;
        var user = await Db(w, d => d.Set<StaffUser>().FirstAsync(u => u.NormalizedEmail == "riley@spark.example"));
        user.PasswordHash.Should().NotContain(temp);
        user.LocationIds.Should().Equal(w.Plano.Id);
        (await Db(w, d => d.Set<StaffAccountEvent>().ToListAsync())).Should().ContainSingle(e => e.Action == StaffAccountEvent.Created && e.ActorId == adminId && e.TargetStaffId == user.Id);
        var signIn = await w.App.CreateClient().PostAsJsonAsync("/api/v1/staff/auth/signin", new { email = "riley@spark.example", password = temp });
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreateAccount_WhenLocationAdminAsksForCentralAdminOrOtherLocation_ShouldReturn403AndSaveNothing()
    {
        var w = await Seed();
        using var _ = w.App;
        var (admin, _) = Staff(w, StaffRole.LocationAdmin);

        var central = await admin.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "Eve", email = "eve@spark.example", role = "CENTRAL_ADMIN" });
        var otherLoc = await admin.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "Eve", email = "eve2@spark.example", role = "LOCATION_CREW_MANAGER", locationId = w.Austin.Id });
        var peerAdmin = await admin.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "Eve", email = "eve3@spark.example", role = "LOCATION_ADMIN" });

        central.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        otherLoc.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        peerAdmin.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Db(w, d => d.Set<StaffUser>().CountAsync(u => u.NormalizedEmail.StartsWith("eve")))).Should().Be(0);
        (await Db(w, d => d.Set<StaffAccountEvent>().CountAsync())).Should().Be(0);
    }

    [Fact]
    public async Task CreateAccount_WhenCrewManagerOrBadInput_ShouldBeForbiddenOr400()
    {
        var w = await Seed();
        using var _ = w.App;
        var (crew, _) = Staff(w, StaffRole.LocationCrewManager);
        var (admin, _) = Staff(w, StaffRole.LocationAdmin);

        (await crew.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "Eve", email = "eve@spark.example" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.GetAsync("/api/v1/staff/accounts")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var bad = await admin.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "", email = "nope" });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(bad)).GetProperty("errors").GetProperty("email").GetString().Should().NotBeNullOrEmpty();
        (await admin.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "A", email = "a@spark.example" })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await admin.PostAsJsonAsync("/api/v1/staff/accounts", new { name = "A", email = "A@spark.example" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ListAndDeactivate_ShouldStayInTheAdminsLocation()
    {
        var w = await Seed();
        using var _ = w.App;
        var (admin, adminId) = Staff(w, StaffRole.LocationAdmin);
        var (_, planoCrewId) = Staff(w, StaffRole.LocationCrewManager);
        var (_, austinCrewId) = Staff(w, StaffRole.LocationCrewManager, w.Austin);

        var list = await Json(await admin.GetAsync("/api/v1/staff/accounts"));
        var ids = list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        ids.Should().Contain([adminId, planoCrewId]).And.NotContain(austinCrewId);
        list.GetProperty("scope")[0].GetProperty("name").GetString().Should().Be("Plano");
        (await admin.GetAsync($"/api/v1/staff/accounts?locationId={w.Austin.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await admin.PostAsync($"/api/v1/staff/accounts/{austinCrewId}/deactivate", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.PostAsync($"/api/v1/staff/accounts/{adminId}/deactivate", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.PostAsync($"/api/v1/staff/accounts/{Guid.NewGuid()}/deactivate", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var ok = await admin.PostAsync($"/api/v1/staff/accounts/{planoCrewId}/deactivate", null);
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(ok)).GetProperty("account").GetProperty("active").GetBoolean().Should().BeFalse();
        (await Db(w, d => d.Set<StaffUser>().FirstAsync(u => u.Id == planoCrewId))).Active.Should().BeFalse();
        (await Db(w, d => d.Set<StaffAccountEvent>().ToListAsync())).Should().ContainSingle(e => e.Action == StaffAccountEvent.Deactivated && e.TargetStaffId == planoCrewId);
    }

    // ---- AC-107 ----
    [Fact]
    public async Task Decide_WhenOwnLocationAdminApproves_ShouldAuditEmailAndShowCustomerTheOutcome()
    {
        var w = await Seed();
        using var _ = w.App;
        var (admin, adminId) = Staff(w, StaffRole.LocationAdmin);

        var queue = await Json(await admin.GetAsync("/api/v1/staff/change-requests"));
        queue.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("number").GetString()).Should().Equal(w.Change.Number, w.Cancel.Number);
        queue.GetProperty("items")[0].GetProperty("customerName").GetString().Should().Be("Jordan Rivera");

        var res = await admin.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { decision = "APPROVE", reason = "Dec 16 is available." });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Json(res);
        body.GetProperty("request").GetProperty("status").GetString().Should().Be("APPROVED");
        body.GetProperty("customerEmailed").GetBoolean().Should().BeTrue();
        var auditId = body.GetProperty("auditEntryId").GetGuid();
        var audit = await Db(w, d => d.Set<AuditEntry>().FirstAsync(a => a.Id == auditId));
        (audit.ActorId, audit.Area).Should().Be((adminId, AuditEntry.AreaRefund));
        audit.Action.Should().Contain(w.Change.Number);
        audit.After.Should().Contain("Dec 16 is available.");
        (await Db(w, d => d.Set<ChangeRequestDecision>().SingleAsync())).Should().Match<ChangeRequestDecision>(x => x.Outcome == "APPROVED" && x.DecidedBy == adminId && x.AuditEntryId == auditId);
        (await Db(w, d => d.Set<ChangeRequest>().FirstAsync(r => r.Id == w.Change.Id))).Status.Should().Be("APPROVED");

        // the customer's own order view shows the outcome
        using var scope = w.App.Services.CreateScope();
        var detail = await scope.ServiceProvider.GetRequiredService<IOrderService>().GetAsync(w.AccountId, w.OrderId);
        detail.Value!.Requests.Single(r => r.Id == w.Change.Id).Status.Should().Be("APPROVED");

        var open = await Json(await admin.GetAsync("/api/v1/staff/change-requests"));
        open.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("number").GetString()).Should().Equal(w.Cancel.Number);
    }

    [Fact]
    public async Task Decide_WhenDenied_ShouldStoreReasonAndRejectASecondDecision()
    {
        var w = await Seed();
        using var _ = w.App;
        var (admin, _) = Staff(w, StaffRole.LocationAdmin);

        (await admin.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { decision = "APPROVE", reason = " " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { decision = "MAYBE", reason = "x" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var denied = await admin.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { decision = "DENY", reason = "Fully booked." });
        denied.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(denied)).GetProperty("request").GetProperty("status").GetString().Should().Be("DENIED");
        var again = await admin.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { decision = "APPROVE", reason = "x" });
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Json(again)).GetProperty("code").GetString().Should().Be("ALREADY_DECIDED");
        (await admin.PostAsJsonAsync($"/api/v1/staff/change-requests/{Guid.NewGuid()}/decide", new { decision = "DENY", reason = "x" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var all = await Json(await admin.GetAsync("/api/v1/staff/change-requests?status=DENIED"));
        all.GetProperty("items")[0].GetProperty("decisionReason").GetString().Should().Be("Fully booked.");
    }

    [Fact]
    public async Task Decide_WhenAdminOfAnotherLocationOrCrew_ShouldReturn403AndLeaveRequestOpen()
    {
        var w = await Seed();
        using var _ = w.App;
        var (austinAdmin, _) = Staff(w, StaffRole.LocationAdmin, w.Austin);
        var (crew, _) = Staff(w, StaffRole.LocationCrewManager);

        (await austinAdmin.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { decision = "APPROVE", reason = "OK" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Change.Id}/decide", new { decision = "APPROVE", reason = "OK" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.GetAsync("/api/v1/staff/change-requests")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await austinAdmin.GetAsync($"/api/v1/staff/change-requests?locationId={w.Plano.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await Db(w, d => d.Set<ChangeRequest>().FirstAsync(r => r.Id == w.Change.Id))).Status.Should().Be("OPEN");
        (await Db(w, d => d.Set<ChangeRequestDecision>().CountAsync())).Should().Be(0);
        var austinQueue = await Json(await austinAdmin.GetAsync("/api/v1/staff/change-requests"));
        austinQueue.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("number").GetString()).Should().Equal(w.AustinRequest.Number);
    }

    [Fact]
    public async Task Decide_WhenCentralAdmin_ShouldDecideAnyLocation()
    {
        var w = await Seed();
        using var _ = w.App;
        var (central, _) = Staff(w, StaffRole.CentralAdmin);

        var all = await Json(await central.GetAsync("/api/v1/staff/change-requests"));
        all.GetProperty("items").GetArrayLength().Should().Be(3);
        (await central.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.AustinRequest.Id}/decide", new { decision = "APPROVE", reason = "OK" })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- AC-108 ----
    [Fact]
    public async Task Decide_WhenApprovingACancellation_ShouldCreateNoRefundAndFlagTheOrderForAdminsOnly()
    {
        var w = await Seed();
        using var _ = w.App;
        var (admin, _) = Staff(w, StaffRole.LocationAdmin);
        var (crew, _) = Staff(w, StaffRole.LocationCrewManager);
        var (austinAdmin, _) = Staff(w, StaffRole.LocationAdmin, w.Austin);
        (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/staff/orders/{w.OrderId}/refund-flag")).GetProperty("refundPending").GetBoolean().Should().BeFalse();

        var res = await admin.PostAsJsonAsync($"/api/v1/staff/change-requests/{w.Cancel.Id}/decide", new { decision = "APPROVE", reason = "Cancelled per policy." });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Json(res);
        body.GetProperty("refundCreated").GetBoolean().Should().BeFalse();
        body.GetProperty("request").GetProperty("refundPending").GetBoolean().Should().BeTrue();
        (await Db(w, d => d.Set<OrderRefund>().CountAsync())).Should().Be(0);
        var flag = await Json(await admin.GetAsync($"/api/v1/staff/orders/{w.OrderId}/refund-flag"));
        flag.GetProperty("refundPending").GetBoolean().Should().BeTrue();
        flag.GetProperty("label").GetString().Should().Be("Refund pending admin review");
        flag.GetProperty("requestNumber").GetString().Should().Be(w.Cancel.Number);
        (await crew.GetAsync($"/api/v1/staff/orders/{w.OrderId}/refund-flag")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var other = await Json(await austinAdmin.GetAsync($"/api/v1/staff/orders/{w.OrderId}/refund-flag"));
        other.GetProperty("refundPending").GetBoolean().Should().BeFalse(); // Austin sees only its own request on that order, never Plano's flag
    }
}
