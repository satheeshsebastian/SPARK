using FluentAssertions;
using Spark.Application.Privacy;
using Spark.Domain.Privacy;

namespace Spark.Application.Tests.Privacy;

public class DataSubjectServiceTests
{
    private sealed class FakeRepo : IDataSubjectRepository
    {
        public List<DataSubjectRequest> Items { get; } = [];
        public Task AddAsync(DataSubjectRequest r, CancellationToken ct = default) { Items.Add(r); return Task.CompletedTask; }
        public Task<DataSubjectRequest?> FindAsync(Guid id, string key, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(r => r.Id == id && r.SubjectKey == key));
    }

    private sealed class FakeProvider(string section, int order, List<string> log, string? blocker = null) : IDataSubjectProvider
    {
        public Dictionary<Guid, string> Data { get; } = [];
        public string Section => section;
        public int ErasureOrder => order;
        public Task<object?> ExportAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult<object?>(Data.TryGetValue(accountId, out var v) ? v : null);
        public Task<string?> GetErasureBlockerAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(blocker);
        public Task EraseAsync(Guid accountId, CancellationToken ct = default) { log.Add(section); Data.Remove(accountId); return Task.CompletedTask; }
    }

    private readonly FakeRepo _repo = new();
    private readonly List<string> _log = [];
    private readonly Guid _me = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();

    private DataSubjectService Sut(params IDataSubjectProvider[] providers) => new(_repo, providers);

    [Fact]
    public async Task RequestExport_ShouldCreateReadyJobKeyedByPseudonymNotAccountId()
    {
        var dto = await Sut().RequestExportAsync(_me);
        dto.Kind.Should().Be("export");
        dto.Status.Should().Be("ready");
        _repo.Items.Single().SubjectKey.Should().NotContain(_me.ToString("N")).And.Be(DataSubjectRequest.KeyFor(_me));
    }

    [Fact]
    public async Task GetExport_ShouldIncludeEveryProviderSectionForOnlyTheCaller()
    {
        var a = new FakeProvider("a-section", 1, _log); a.Data[_me] = "mine"; a.Data[_other] = "theirs";
        var b = new FakeProvider("b-section", 2, _log); b.Data[_other] = "theirs-only";
        var sut = Sut(b, a);
        var job = await sut.RequestExportAsync(_me);

        var r = await sut.GetExportAsync(_me, job.Id);

        r.Outcome.Should().Be(PrivacyOutcome.Ok);
        r.Value!.Sections.Keys.Should().Equal("a-section", "b-section");
        r.Value.Sections["a-section"].Should().Be("mine");
        r.Value.Sections["b-section"].Should().BeNull();
        r.Value.Sections.Values.Should().NotContain("theirs");
    }

    [Fact]
    public async Task GetExport_WhenJobBelongsToAnotherCustomer_ShouldReturnNotFound()
    {
        var sut = Sut(new FakeProvider("x", 1, _log));
        var job = await sut.RequestExportAsync(_other);
        (await sut.GetExportAsync(_me, job.Id)).Outcome.Should().Be(PrivacyOutcome.NotFound);
    }

    [Fact]
    public async Task GetExport_WhenUnknownIdOrDeleteJob_ShouldReturnNotFound()
    {
        var sut = Sut(new FakeProvider("x", 1, _log));
        (await sut.GetExportAsync(_me, Guid.NewGuid())).Outcome.Should().Be(PrivacyOutcome.NotFound);
        var del = await sut.RequestDeleteAsync(_me, true);
        (await sut.GetExportAsync(_me, del.Value!.Id)).Outcome.Should().Be(PrivacyOutcome.NotFound);
    }

    [Fact]
    public async Task Delete_WhenNotConfirmed_ShouldBeInvalidAndEraseNothing()
    {
        var p = new FakeProvider("x", 1, _log);
        var r = await Sut(p).RequestDeleteAsync(_me, false);
        r.Outcome.Should().Be(PrivacyOutcome.Invalid);
        _log.Should().BeEmpty();
        _repo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_WhenConfirmed_ShouldEraseInOrderAndRecordCompletion()
    {
        var acct = new FakeProvider("account", 1000, _log);
        var home = new FakeProvider("homes", 100, _log);
        home.Data[_me] = "h"; home.Data[_other] = "keep";
        var r = await Sut(acct, home).RequestDeleteAsync(_me, true);

        r.Outcome.Should().Be(PrivacyOutcome.Ok);
        r.Value!.Status.Should().Be("completed");
        _log.Should().Equal("homes", "account");
        home.Data.Should().ContainKey(_other).And.NotContainKey(_me);
    }

    [Fact]
    public async Task Delete_WhenProviderBlocks_ShouldReturnBlockedAndEraseNothing()
    {
        var ok = new FakeProvider("a", 1, _log);
        var blocked = new FakeProvider("orders", 2, _log, "Open orders must be completed or cancelled first.");
        var r = await Sut(ok, blocked).RequestDeleteAsync(_me, true);
        r.Outcome.Should().Be(PrivacyOutcome.Blocked);
        r.Message.Should().Contain("Open orders");
        _log.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_WhenArgumentsNull_ShouldThrow()
    {
        Action a = () => _ = new DataSubjectService(null!, []);
        a.Should().Throw<ArgumentNullException>();
        Action b = () => _ = new DataSubjectService(_repo, null!);
        b.Should().Throw<ArgumentNullException>();
    }
}
