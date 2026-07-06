using InventoMIS.Core.Common;
using InventoMIS.Core.Inventory;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// The single gateway for stock reads and writes over the StockTransaction ledger (D-1).
/// Replaces the legacy ad-hoc formula (legacy-analysis §4.3) with maintained movements;
/// availability is enforced here so stock can never go negative (L-9).
/// </summary>
public class StockService(AppDbContext db)
{
    public record StockBalance(
        int ItemId, int? ItemVariantId, int GodownId, decimal Quantity);

    /// <summary>Current balance for one (item, variant, godown) dimension.</summary>
    public async Task<decimal> GetBalanceAsync(
        int itemId, int? variantId, int godownId, CancellationToken ct = default)
    {
        var query = db.StockTransactions
            .Where(t => t.ItemId == itemId && t.GodownId == godownId);
        query = variantId is null
            ? query.Where(t => t.ItemVariantId == null)
            : query.Where(t => t.ItemVariantId == variantId);

        return await SumSignedAsync(query, ct);
    }

    /// <summary>All non-zero balances, optionally filtered by godown or item.</summary>
    public async Task<List<StockBalance>> GetBalancesAsync(
        int? godownId = null, int? itemId = null, CancellationToken ct = default)
    {
        var query = db.StockTransactions.AsQueryable();
        if (godownId is not null)
            query = query.Where(t => t.GodownId == godownId);
        if (itemId is not null)
            query = query.Where(t => t.ItemId == itemId);

        // SignedQuantity is computed in the entity; translate the sign into SQL here.
        var grouped = await query
            .GroupBy(t => new { t.ItemId, t.ItemVariantId, t.GodownId })
            .Select(g => new StockBalance(
                g.Key.ItemId,
                g.Key.ItemVariantId,
                g.Key.GodownId,
                g.Sum(t =>
                    t.MovementType == StockMovementType.SaleOut
                    || t.MovementType == StockMovementType.DamageOut
                    || t.MovementType == StockMovementType.TransferOut
                    || t.MovementType == StockMovementType.IssueOut
                        ? -t.Quantity
                        : t.Quantity)))
            .ToListAsync(ct);

        return grouped.Where(b => b.Quantity != 0).ToList();
    }

    /// <summary>
    /// Adds a movement, enforcing availability for outgoing types. Callers own the enclosing
    /// transaction: every document posts its stock movements and rows atomically.
    /// </summary>
    public async Task PostMovementAsync(StockTransaction movement, CancellationToken ct = default)
    {
        if (movement.SignedQuantity < 0)
        {
            var balance = await GetBalanceAsync(
                movement.ItemId, movement.ItemVariantId, movement.GodownId, ct);
            if (balance + movement.SignedQuantity < 0)
                throw new DomainRuleException(
                    $"Insufficient stock: item {movement.ItemId} " +
                    $"(variant {movement.ItemVariantId?.ToString() ?? "-"}) in godown " +
                    $"{movement.GodownId} has {balance}, requested {-movement.SignedQuantity}.");
        }

        db.StockTransactions.Add(movement);
        await db.SaveChangesAsync(ct);
    }

    private static async Task<decimal> SumSignedAsync(
        IQueryable<StockTransaction> query, CancellationToken ct)
    {
        return await query.SumAsync(t =>
            t.MovementType == StockMovementType.SaleOut
            || t.MovementType == StockMovementType.DamageOut
            || t.MovementType == StockMovementType.TransferOut
            || t.MovementType == StockMovementType.IssueOut
                ? -t.Quantity
                : t.Quantity, ct);
    }
}
