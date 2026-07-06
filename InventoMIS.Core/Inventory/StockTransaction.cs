using InventoMIS.Core.Common;
using InventoMIS.Core.Setups;

namespace InventoMIS.Core.Inventory;

/// <summary>
/// The stock ledger (D-1). Legacy never maintained stock; it recomputed it ad-hoc and
/// inconsistently (legacy-analysis §4.3, L-9). Every document line that moves stock writes
/// exactly one row here, inside the same DB transaction as the document itself.
/// Current stock = SUM(SignedQuantity) per (Item, Variant, Godown).
/// </summary>
public class StockTransaction : Entity
{
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public int? ItemVariantId { get; set; }
    public ItemVariant? ItemVariant { get; set; }
    public int GodownId { get; set; }
    public Godown? Godown { get; set; }
    public StockMovementType MovementType { get; set; }
    /// <summary>Always positive; direction comes from <see cref="MovementType"/>.</summary>
    public decimal Quantity { get; set; }
    /// <summary>Unit cost at movement time where known (purchases/opening); for reporting only.</summary>
    public decimal? UnitCost { get; set; }
    /// <summary>Document that caused the movement, e.g. "SAL-2082-00001".</summary>
    public string? DocumentNumber { get; set; }
    public DateTime TransactionDate { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedByUserId { get; set; }

    /// <summary>Quantity with its sign applied — the value stock balances sum over.</summary>
    public decimal SignedQuantity => MovementType switch
    {
        StockMovementType.OpeningStock => Quantity,
        StockMovementType.PurchaseIn => Quantity,
        StockMovementType.SaleReturnIn => Quantity,
        StockMovementType.TransferIn => Quantity,
        StockMovementType.SaleOut => -Quantity,
        StockMovementType.DamageOut => -Quantity,
        StockMovementType.TransferOut => -Quantity,
        StockMovementType.IssueOut => -Quantity,
        // Adjustments may go either way; stored signed in Quantity by convention.
        StockMovementType.Adjustment => Quantity,
        _ => throw new DomainRuleException($"Unknown stock movement type {MovementType}"),
    };

    public static StockTransaction Create(
        int itemId, int? variantId, int godownId, StockMovementType type,
        decimal quantity, DateTime transactionDate, int userId,
        string? documentNumber = null, decimal? unitCost = null)
    {
        if (type != StockMovementType.Adjustment && quantity <= 0)
            throw new DomainRuleException("Stock movement quantity must be positive.");
        if (quantity == 0)
            throw new DomainRuleException("Stock movement quantity must not be zero.");

        return new StockTransaction
        {
            ItemId = itemId,
            ItemVariantId = variantId,
            GodownId = godownId,
            MovementType = type,
            Quantity = quantity,
            TransactionDate = transactionDate,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
            DocumentNumber = documentNumber,
            UnitCost = unitCost,
        };
    }
}
