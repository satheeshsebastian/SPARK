using FluentAssertions;
using NSubstitute;
using Spark.Application.Health;

namespace Spark.Application.Tests.Health;

public class HealthServiceTests
{
    private readonly IDatabaseProbe _probe = Substitute.For<IDatabaseProbe>();

    [Fact]
    public async Task GetAsync_WhenProbeReachable_ShouldReportOk()
    {
        _probe.CheckAsync(Arg.Any<CancellationToken>()).Returns(new DatabaseProbeResult(true, 12));
        var r = await new HealthService(_probe).GetAsync(CancellationToken.None);
        r.IsHealthy.Should().BeTrue();
        r.Status.Should().Be("ok");
        r.Checks["sqlServer"].Should().Be("ok");
        r.DurationsMs["sqlServer"].Should().Be(12);
    }

    [Fact]
    public async Task GetAsync_WhenProbeUnreachable_ShouldReportDegraded()
    {
        _probe.CheckAsync(Arg.Any<CancellationToken>()).Returns(new DatabaseProbeResult(false, 3000));
        var r = await new HealthService(_probe).GetAsync(CancellationToken.None);
        r.IsHealthy.Should().BeFalse();
        r.Status.Should().Be("degraded");
        r.Checks["sqlServer"].Should().Be("failing");
    }

    [Fact]
    public async Task GetAsync_WhenProbeThrows_ShouldReportDegraded()
    {
        _probe.CheckAsync(Arg.Any<CancellationToken>()).Returns<Task<DatabaseProbeResult>>(_ => throw new InvalidOperationException());
        var r = await new HealthService(_probe).GetAsync(CancellationToken.None);
        r.Checks["sqlServer"].Should().Be("failing");
    }

    [Fact]
    public async Task GetAsync_WhenCallerCancels_ShouldPropagateCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _probe.CheckAsync(Arg.Any<CancellationToken>()).Returns<Task<DatabaseProbeResult>>(_ => throw new OperationCanceledException(cts.Token));
        var act = () => new HealthService(_probe).GetAsync(cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
