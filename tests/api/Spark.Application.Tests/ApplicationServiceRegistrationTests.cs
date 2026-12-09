using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Spark.Domain;

namespace Spark.Application.Tests;

public class ApplicationServiceRegistrationTests
{
    [Fact]
    public void AddApplicationServices_WhenScanned_ShouldRegisterHealthServiceByInterface()
    {
        var services = new ServiceCollection();
        services.AddApplicationServices();
        services.Should().Contain(d => d.ServiceType == typeof(Spark.Application.Health.IHealthService) && d.Lifetime == ServiceLifetime.Scoped);
    }

    [Fact]
    public void DomainAssembly_ShouldBeReferencedAndFrameworkFree()
    {
        DomainAssembly.Assembly.GetReferencedAssemblies().Select(a => a.Name)
            .Should().NotContain(n => n!.StartsWith("Microsoft.EntityFrameworkCore"));
    }
}

