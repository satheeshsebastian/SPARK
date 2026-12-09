namespace Spark.Domain.Packages;

/// <summary>One catalog item with its quantity and quality note for one tier inside a package scope (AC-021).</summary>
public sealed class PackageItem
{
    public const int MaxQuantity = 99;
    public const int MaxNoteLength = 200;

    private PackageItem() { }

    public Guid Id { get; private set; }
    public Guid ScopeId { get; private set; }
    public Guid CatalogItemId { get; private set; }
    public Guid TierId { get; private set; }
    public int Quantity { get; private set; }
    public string? QualityNote { get; private set; }

    internal static PackageItem For(Guid scopeId, Guid catalogItemId, TierContentDraft c) => new()
    {
        Id = Guid.NewGuid(), ScopeId = scopeId, CatalogItemId = catalogItemId, TierId = c.TierId, Quantity = c.Quantity,
        QualityNote = string.IsNullOrWhiteSpace(c.QualityNote) ? null : c.QualityNote.Trim(),
    };
}
