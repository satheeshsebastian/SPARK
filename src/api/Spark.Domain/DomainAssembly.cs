namespace Spark.Domain;

/// <summary>Marker for assembly scanning (domain entities and value objects live here, no framework dependencies).</summary>
public static class DomainAssembly
{
    public static System.Reflection.Assembly Assembly => typeof(DomainAssembly).Assembly;
}
