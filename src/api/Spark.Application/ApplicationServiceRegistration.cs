using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Spark.Application;

/// <summary>Marker: implement on a concrete class to have it registered (scoped) by convention.</summary>
public interface IApplicationService { }

public static class ApplicationServiceRegistration
{
    /// <summary>
    /// Convention scan: every non-abstract class implementing <see cref="IApplicationService"/> is registered
    /// against each interface it implements (except the marker), scoped; with no other interface it registers as itself.
    /// Later stories only add classes; they never edit this file or Program.cs.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, params Assembly[] assemblies)
    {
        var scan = assemblies.Length == 0 ? [typeof(ApplicationServiceRegistration).Assembly] : assemblies;
        foreach (var type in scan.SelectMany(a => a.GetTypes())
                     .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IApplicationService).IsAssignableFrom(t)))
        {
            var interfaces = type.GetInterfaces().Where(i => i != typeof(IApplicationService)).ToList();
            if (interfaces.Count == 0) services.AddScoped(type);
            else foreach (var i in interfaces) services.AddScoped(i, type);
        }
        return services;
    }
}
