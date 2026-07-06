using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Trading;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Purchase orders with a real lifecycle (D-5). Legacy marked HasArrived without any stock
/// effect (§4.7); here receiving posts PurchaseIn movements per received quantity, supports
/// partial receipts, and tracks status.
/// </summary>
public class PurchaseOrderService(
    AppDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    FiscalBookResolver books)
{
    public async Task<PurchaseOrder> CreateAsync(
        CreatePurchaseOrderRequest request, int userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new DomainRuleException("An order needs at least one line.");
        if (!await db.Suppliers.AnyAsync(s => s.Id == request.SupplierId && s.IsActive, ct))
            throw new DomainRuleException("Supplier not found or inactive.");
        var book = await books.ResolveAsync(request.OrderDate, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var order = new PurchaseOrder
        {
            DocumentNumber = await numbers.NextAsync(
                DocumentNumberService.Prefixes.PurchaseOrder, book.Id, ct),
            OrderDate = request.OrderDate.Date,
            SupplierId = request.SupplierId,
            OrderedByEmployeeId = request.OrderedByEmployeeId,
            FiscalBookId = book.Id,
            Status = PurchaseOrderStatus.Ordered,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        foreach (var lineRequest in request.Lines)
        {
            if (lineRequest.Quantity <= 0)
                throw new DomainRuleException("Order line quantity must be positive.");
            order.Lines.Add(new PurchaseOrderLine
            {
                ItemId = lineRequest.ItemId,
                ItemVariantId = lineRequest.ItemVariantId,
                Quantity = lineRequest.Quantity,
                CostPrice = lineRequest.CostPrice,
                ExpectedDeliveryDate = lineRequest.ExpectedDeliveryDate,
            });
        }
        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return order;
    }

    /// <summary>Receive some or all outstanding quantities; stock enters the given godown.</summary>
    public async Task<PurchaseOrder> ReceiveAsync(
        int orderId, ReceivePurchaseOrderRequest request, int userId, CancellationToken ct = default)
    {
        var order = await db.PurchaseOrders
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new DomainRuleException("Purchase order not found.");
        if (order.Status is PurchaseOrderStatus.Closed or PurchaseOrderStatus.Cancelled)
            throw new DomainRuleException($"Order {order.DocumentNumber} is {order.Status}.");
        if (!await db.Godowns.AnyAsync(g => g.Id == request.GodownId && g.IsActive, ct))
            throw new DomainRuleException("Godown not found or inactive.");
        if (request.Lines.Count == 0)
            throw new DomainRuleException("Nothing to receive.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        foreach (var receive in request.Lines)
        {
            var line = order.Lines.FirstOrDefault(l => l.Id == receive.OrderLineId)
                ?? throw new DomainRuleException($"Order line {receive.OrderLineId} not found.");
            if (receive.ReceiveQuantity <= 0)
                throw new DomainRuleException("Receive quantity must be positive.");
            if (line.ReceivedQuantity + receive.ReceiveQuantity > line.Quantity)
                throw new DomainRuleException(
                    $"Receiving more than ordered on line {line.Id} " +
                    $"(ordered {line.Quantity}, already received {line.ReceivedQuantity}).");

            line.ReceivedQuantity += receive.ReceiveQuantity;
            line.ArrivalDate = DateTime.Today;

            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, request.GodownId,
                StockMovementType.PurchaseIn, receive.ReceiveQuantity, DateTime.Today, userId,
                order.DocumentNumber, line.CostPrice), ct);
        }

        order.Status = order.Lines.All(l => l.ReceivedQuantity >= l.Quantity)
            ? PurchaseOrderStatus.Received
            : PurchaseOrderStatus.PartiallyReceived;
        order.ModifiedAtUtc = DateTime.UtcNow;
        order.ModifiedByUserId = userId;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return order;
    }
}
