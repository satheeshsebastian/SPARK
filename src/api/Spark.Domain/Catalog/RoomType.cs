namespace Spark.Domain.Catalog;

/// <summary>Whether a <see cref="RoomType"/> is an interior room or an exterior area.</summary>
public enum AreaKind { Interior = 0, Exterior = 1 }

/// <summary>
/// A room type (living room, dining room...) or exterior area category (entryway, porch, yard...), AC-019.
/// Selectable in packages and the customer plan builder while <see cref="Active"/>.
/// </summary>
public sealed class RoomType
{
    public const int MaxNameLength = 60;

    private RoomType() { }

    public Guid Id { get; private set; }
    public AreaKind Kind { get; private set; }
    public string Name { get; private set; } = "";
    public bool Active { get; private set; } = true;
    public int Version { get; private set; }

    public static string? ValidateName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "Name is required."
        : name.Trim().Length > MaxNameLength ? $"Name must be at most {MaxNameLength} characters."
        : null;

    public static RoomType Create(AreaKind kind, string name)
    {
        var item = new RoomType { Id = Guid.NewGuid(), Kind = kind };
        item.Apply(name, true);
        return item;
    }

    public void Update(string name, bool active) => Apply(name, active);

    private void Apply(string name, bool active)
    {
        if (ValidateName(name) is { } error) throw new ArgumentException(error);
        Name = name.Trim();
        Active = active;
        Version++;
    }
}
