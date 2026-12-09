using FluentAssertions;
using Spark.Application.Plans;
using Spark.Domain.Plans;

namespace Spark.Application.Tests.Plans;

public class SpecialtyRequestServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);
    private const string Desc = "12-ft tree in the entry hall, plus ribbon on the stair railing.";

    private sealed class FakeRepo : ISpecialtyRequestRepository
    {
        public List<PlanLine> Lines { get; } = [];
        public List<SpecialtyRequest> Items { get; } = [];
        public Task<PlanLine?> FindOwnedLineAsync(Guid accountId, Guid planLineId, CancellationToken ct = default) =>
            Task.FromResult(Lines.FirstOrDefault(l => l.Id == planLineId && l.AccountId == accountId));
        public Task AddAsync(SpecialtyRequest request, CancellationToken ct = default) { Items.Add(request); return Task.CompletedTask; }
        public Task<IReadOnlyList<SpecialtyRequest>> ListAsync(Guid accountId, Guid planId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SpecialtyRequest>>(Items.Where(r => r.AccountId == accountId && r.PlanId == planId).ToList());
    }

    private sealed class Fixture
    {
        public Guid Account { get; } = Guid.NewGuid();
        public Guid Plan { get; } = Guid.NewGuid();
        public FakeRepo Repo { get; } = new();
        public PlanLine Line { get; }
        public SpecialtyRequestService Svc { get; }

        public Fixture()
        {
            Line = PlanLine.Create(Plan, Account, Guid.NewGuid(), "Fall", 2026, Guid.NewGuid(), "Fall Cozy Home", Now);
            Repo.Lines.Add(Line);
            Svc = new SpecialtyRequestService(Repo, new FixedTime(Now));
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // ---- AC-044 ----
    [Fact]
    public async Task Submit_WhenValid_ShouldAttachRequestToLineFlaggedCustomQuote()
    {
        var f = new Fixture();

        var r = await f.Svc.SubmitAsync(f.Account, f.Line.Id, "Tall tree (over 9 ft)", "  " + Desc + "  ", true);

        r.Outcome.Should().Be(SpecialtyOutcome.Ok);
        r.Request!.PlanLineId.Should().Be(f.Line.Id);
        r.Request.PlanId.Should().Be(f.Plan);
        r.Request.Status.Should().Be("CUSTOM_QUOTE");
        r.Request.Description.Should().Be(Desc);
        r.Request.CreatedUtc.Should().Be(Now);
        f.Repo.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Submit_WhenTypeMissing_ShouldDefaultToOther()
    {
        var f = new Fixture();
        var r = await f.Svc.SubmitAsync(f.Account, f.Line.Id, null, Desc, true);
        r.Request!.RequestType.Should().Be("Other");
    }

    [Theory]
    [InlineData("")]
    [InlineData("too short")]
    [InlineData(null)]
    public async Task Submit_WhenDescriptionTooShort_ShouldBeInvalidAndNotSaved(string? description)
    {
        var f = new Fixture();
        var r = await f.Svc.SubmitAsync(f.Account, f.Line.Id, null, description, true);
        r.Outcome.Should().Be(SpecialtyOutcome.Invalid);
        r.Errors.Should().ContainKey("description");
        f.Repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Submit_WhenDescriptionTooLong_ShouldBeInvalid()
    {
        var f = new Fixture();
        var r = await f.Svc.SubmitAsync(f.Account, f.Line.Id, null, new string('x', SpecialtyRequest.MaxDescriptionLength + 1), true);
        r.Outcome.Should().Be(SpecialtyOutcome.Invalid);
        r.Errors.Should().ContainKey("description");
    }

    [Fact]
    public async Task Submit_WhenTypeUnknown_ShouldBeInvalid()
    {
        var f = new Fixture();
        var r = await f.Svc.SubmitAsync(f.Account, f.Line.Id, "Something else", Desc, true);
        r.Errors.Should().ContainKey("requestType");
    }

    [Fact]
    public async Task Submit_WhenNoLineChosen_ShouldBeInvalid()
    {
        var f = new Fixture();
        var r = await f.Svc.SubmitAsync(f.Account, null, null, Desc, true);
        r.Outcome.Should().Be(SpecialtyOutcome.Invalid);
        r.Errors.Should().ContainKey("planLineId");
    }

    [Fact]
    public async Task Submit_WhenLineBelongsToAnotherAccount_ShouldBeNotFoundAndNotSaved()
    {
        var f = new Fixture();
        var r = await f.Svc.SubmitAsync(Guid.NewGuid(), f.Line.Id, null, Desc, true);
        r.Outcome.Should().Be(SpecialtyOutcome.NotFound);
        f.Repo.Items.Should().BeEmpty();
    }

    // ---- AC-045 ----
    [Fact]
    public async Task Submit_WhenCostNotAcknowledged_ShouldBeInvalidAndNotSaved()
    {
        var f = new Fixture();
        var r = await f.Svc.SubmitAsync(f.Account, f.Line.Id, null, Desc, false);
        r.Outcome.Should().Be(SpecialtyOutcome.Invalid);
        r.Errors.Should().ContainKey("acknowledged");
        f.Repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Unconfirmed_WhenLineHasSeveralRequests_ShouldListLineOnceLabelledToBeQuoted()
    {
        var f = new Fixture();
        await f.Svc.SubmitAsync(f.Account, f.Line.Id, null, Desc, true);
        await f.Svc.SubmitAsync(f.Account, f.Line.Id, "Other", Desc + " More.", true);

        var u = await f.Svc.UnconfirmedAsync(f.Account, f.Plan);

        u.Should().ContainSingle().Which.Should().Be(new UnconfirmedCost(f.Line.Id, "specialty", "custom quote"));
    }

    [Fact]
    public async Task Unconfirmed_WhenNoRequestsOrOtherAccount_ShouldBeEmpty()
    {
        var f = new Fixture();
        (await f.Svc.UnconfirmedAsync(f.Account, f.Plan)).Should().BeEmpty();
        await f.Svc.SubmitAsync(f.Account, f.Line.Id, null, Desc, true);
        (await f.Svc.UnconfirmedAsync(Guid.NewGuid(), f.Plan)).Should().BeEmpty();
    }
}
