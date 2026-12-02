namespace StockScribe.Api.Domain;

/// <summary>A supplier; one PO goes to exactly one supplier (BR-05).</summary>
public sealed class Supplier
{
    public const int NameMaxLength = 200;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    /// <summary>Minimum order before VAT (US-005 AC 7).</summary>
    public decimal MinOrderAmount { get; private set; }

    private Supplier() { } // EF Core

    public Supplier(string name, decimal minOrderAmount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, NameMaxLength, nameof(name));
        ArgumentOutOfRangeException.ThrowIfNegative(minOrderAmount);

        Id = Guid.CreateVersion7();
        Name = name;
        MinOrderAmount = minOrderAmount;
    }
}

/// <summary>
/// A product. The units table (docs/sa/erd.md `units`) arrives with US-004 in Slice 5;
/// until then a PO line stores its purchase unit name and factor to the base unit.
/// </summary>
public sealed class Product
{
    public const int SkuMaxLength = 30;
    public const int NameMaxLength = 200;

    public const int CategoryMaxLength = 50;
    public const int BaseUnitMaxLength = 20;

    public Guid Id { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    /// <summary>e.g. "นม &amp; ผลิตภัณฑ์นม" (receiving and expiry screens group by it).</summary>
    public string Category { get; private set; } = string.Empty;
    /// <summary>Unit stock is counted in, e.g. "กล่อง" (ADR-0005: integers in the base unit).</summary>
    public string BaseUnit { get; private set; } = string.Empty;
    /// <summary>True = an expiry date is required when receiving (US-001 AC 5).</summary>
    public bool HasExpiry { get; private set; }

    private Product() { } // EF Core

    public Product(string sku, string name, string category = "", string baseUnit = "", bool hasExpiry = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sku.Length, SkuMaxLength, nameof(sku));

        Id = Guid.CreateVersion7();
        Sku = sku;
        UpdateDetails(name, category, baseUnit, hasExpiry);
    }

    public void UpdateDetails(string name, string category, string baseUnit, bool hasExpiry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, NameMaxLength, nameof(name));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(category.Length, CategoryMaxLength, nameof(category));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(baseUnit.Length, BaseUnitMaxLength, nameof(baseUnit));

        Name = name;
        Category = category;
        BaseUnit = baseUnit;
        HasExpiry = hasExpiry;
    }
}
