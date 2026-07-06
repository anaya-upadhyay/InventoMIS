using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Trading;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Sales returns per interpretation A-3/D-6 (legacy recorded returns with zero effect):
/// sellable quantity restocks (SaleReturnIn), damaged quantity is written off
/// (SaleReturnIn + DamageOut), and a reversal voucher posts
/// Dr Sales Returns / Cr Customer for the credited amount.
/// </summary>
public class SalesReturnService(
    AppDbContext db,
    DocumentNumberService numbers,
    JournalPostingService posting,
    StockService stock,
    FiscalBookResolver books)
{
    public async Task<SalesReturn> CreateAsync(
        CreateSalesReturnRequest request, int userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new DomainRuleException("A return needs at least one line.");

        var invoice = await db.SalesInvoices
            .Include(i => i.Lines)
            .Include(i => i.Customer)
            .FirstOrDefaultAsync(i => i.Id == request.SalesInvoiceId, ct)
            ?? throw new DomainRuleException("Sales invoice not found.");

        var book = await books.ResolveAsync(request.ReturnDate, ct);

        // Returned qty (incl. previous returns) must not exceed the sold qty per line dimension.
        var previousReturns = await db.SalesReturnLines
            .Where(l => l.Return!.SalesInvoiceId == invoice.Id)
            .GroupBy(l => new { l.ItemId, l.ItemVariantId })
            .Select(g => new
            {
                g.Key.ItemId,
                g.Key.ItemVariantId,
                Qty = g.Sum(l => l.ReturnQuantity + l.DamageQuantity),
            })
            .ToListAsync(ct);

        var entity = new SalesReturn
        {
            DocumentNumber = "",
            ReturnDate = request.ReturnDate.Date,
            SalesInvoiceId = invoice.Id,
            FiscalBookId = book.Id,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };

        foreach (var lineRequest in request.Lines)
        {
            var totalReturn = lineRequest.ReturnQuantity + lineRequest.DamageQuantity;
            if (totalReturn <= 0)
                throw new DomainRuleException("Return/damage quantity must be positive.");

            var soldQty = invoice.Lines
                .Where(l => l.ItemId == lineRequest.ItemId
                    && l.ItemVariantId == lineRequest.ItemVariantId)
                .Sum(l => l.Quantity);
            if (soldQty == 0)
                throw new DomainRuleException(
                    $"Item {lineRequest.ItemId} was not on invoice {invoice.DocumentNumber}.");
            var alreadyReturned = previousReturns
                .Where(p => p.ItemId == lineRequest.ItemId
                    && p.ItemVariantId == lineRequest.ItemVariantId)
                .Sum(p => p.Qty);
            if (alreadyReturned + totalReturn > soldQty)
                throw new DomainRuleException(
                    $"Return exceeds sold quantity for item {lineRequest.ItemId} " +
                    $"(sold {soldQty}, already returned {alreadyReturned}).");

            entity.Lines.Add(new SalesReturnLine
            {
                ItemId = lineRequest.ItemId,
                ItemVariantId = lineRequest.ItemVariantId,
                ReturnQuantity = lineRequest.ReturnQuantity,
                DamageQuantity = lineRequest.DamageQuantity,
                UnitPrice = lineRequest.UnitPrice,
            });
        }

        entity.TotalCreditAmount = Math.Round(
            entity.Lines.Sum(l => (l.ReturnQuantity + l.DamageQuantity) * l.UnitPrice), 2);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        entity.DocumentNumber = await numbers.NextAsync(
            DocumentNumberService.Prefixes.SalesReturn, book.Id, ct);
        db.SalesReturns.Add(entity);
        await db.SaveChangesAsync(ct);

        foreach (var line in entity.Lines)
        {
            var restockTotal = line.ReturnQuantity + line.DamageQuantity;
            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, invoice.GodownId,
                StockMovementType.SaleReturnIn, restockTotal, entity.ReturnDate, userId,
                entity.DocumentNumber), ct);
            if (line.DamageQuantity > 0)
            {
                await stock.PostMovementAsync(StockTransaction.Create(
                    line.ItemId, line.ItemVariantId, invoice.GodownId,
                    StockMovementType.DamageOut, line.DamageQuantity, entity.ReturnDate, userId,
                    entity.DocumentNumber), ct);
            }
        }

        var salesReturnsAccount = await db.Accounts
            .Where(a => a.SystemKey == SystemAccounts.SalesReturns)
            .Select(a => a.Id).FirstOrDefaultAsync(ct);
        if (salesReturnsAccount == 0)
            throw new DomainRuleException("System account 'SALES_RETURNS' is missing.");

        var voucher = await posting.PostAsync(
            VoucherType.Journal, book.Id, entity.ReturnDate,
            [
                new(salesReturnsAccount, entity.TotalCreditAmount, 0,
                    $"Return against {invoice.DocumentNumber}"),
                new(invoice.Customer!.AccountId, 0, entity.TotalCreditAmount,
                    $"Credit to {invoice.Customer.CompanyName}"),
            ],
            userId, $"Sales return {entity.DocumentNumber}",
            isSystemGenerated: true, sourceDocumentNumber: entity.DocumentNumber, ct: ct);
        entity.JournalVoucherId = voucher.Id;
        await db.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);
        return entity;
    }
}
