namespace Spark.Api.Endpoints;

/// <summary>Implement in any Api class to be auto-mapped by <see cref="EndpointModuleExtensions.MapEndpointModules"/>.</summary>
public interface IEndpointModule
{
    void MapEndpoints(IEndpointRouteBuilder app);
}

public static class EndpointModuleExtensions
{
    /// <summary>Maps every public non-abstract IEndpointModule in the Api assembly under <c>/api/v1</c>.</summary>
    public static IEndpointRouteBuilder MapEndpointModules(this IEndpointRouteBuilder app)
    {
        var v1 = app.MapGroup("/api/v1");
        var modules = typeof(IEndpointModule).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IEndpointModule).IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);
        foreach (var t in modules)
            ((IEndpointModule)Activator.CreateInstance(t)!).MapEndpoints(v1);
        return app;
    }
}
