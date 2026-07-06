using InventoMIS.Core.Common;
using InventoMIS.Core.Setups;

namespace InventoMIS.Core.Inventory;

/// <summary>
/// Legacy items, unified across general/shoe modes (D-2). Unlike legacy, an item is
/// godown-independent (A-14): stock per godown lives in the stock ledger.
/// </summary>
public class Item : AuditableEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? GenericName { get; set; }
    public string? Description { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public int? SubCategoryId { get; set; }
    public SubCategory? SubCategory { get; set; }
    public int? ManufacturerId { get; set; }
    public Manufacturer? Manufacturer { get; set; }
    public int? UnitOfMeasureId { get; set; }
    public UnitOfMeasure? UnitOfMeasure { get; set; }
    /// <summary>Legacy items.SizeRange (shoe mode), e.g. "39-44".</summary>
    public string? SizeRange { get; set; }
    /// <summary>Legacy shoe-mode pairs-per-cartoon default for purchase lines.</summary>
    public int? UnitsPerCarton { get; set; }
    /// <summary>Legacy PurchaseCost — latest/default cost price.</summary>
    public decimal DefaultCostPrice { get; set; }
    /// <summary>Legacy ActualCost — default selling price.</summary>
    public decimal DefaultSellingPrice { get; set; }
    public string? PhotoPath { get; set; }
    /// <summary>Legacy Discountinued flag.</summary>
    public bool IsDiscontinued { get; set; }

    public List<ItemVariant> Variants { get; set; } = [];
}

/// <summary>
/// Legacy colordescription: a per-color (and optionally per-size) variant of an item.
/// Items without color tracking get a single implicit variant at the data layer.
/// </summary>
public class ItemVariant : Entity
{
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    /// <summary>Free-text color name as in legacy (colordescription.ItemColor).</summary>
    public required string ColorName { get; set; }
    public string? SizeRange { get; set; }
    public string? PhotoPath { get; set; }
    public bool IsActive { get; set; } = true;
}
