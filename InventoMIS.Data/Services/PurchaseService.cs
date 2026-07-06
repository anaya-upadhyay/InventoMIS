using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Trading;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Purchase invoice posting (legacy PurchaseForm, §4.4) done right: one transaction covering
/// document rows, PurchaseIn stock movements per line (legacy never moved stock, L-9), the
/// Dr Purchases / Cr Supplier voucher, and the optional immediate payment (via PaymentService
/// rules): Dr Supplier / Cr Cash-or-Bank.
/// </summary>
public class PurchaseService(
    AppDbContext db,
    DocumentNumberService numbers,
    JournalPostingService posting,
    StockService stock,
    FiscalBookResolver books,
    PaymentService payments)
{
    public async Task<PurchaseInvoice> CreateAsync(
        CreatePurchaseRequest request, int userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new DomainRuleException("A purchase needs at least one line.");

        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == request.SupplierId, ct)
            ?? throw new DomainRuleException("Supplier not found.");
        if (!await db.Godowns.AnyAsync(g => g.Id == request.GodownId && g.IsActive, ct))
            throw new DomainRuleException("Godown not found or inactive.");

        var book = await books.ResolveAsync(request.InvoiceDate, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var invoice = new PurchaseInvoice
        {
            DocumentNumber = await numbers.NextAsync(
                DocumentNumberService.Prefixes.Purchase, book.Id, ct),
            InvoiceDate = request.InvoiceDate.Date,
            SupplierId = supplier.Id,
            GodownId = request.GodownId,
            FiscalBookId = book.Id,
            BillDiscount = request.BillDiscount,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };

        foreach (var lineRequest in request.Lines)
        {
            var line = new PurchaseInvoiceLine
            {
                ItemId = lineRequest.ItemId,
                ItemVariantId = lineRequest.ItemVariantId,
                Description = lineRequest.Description,
                Quantity = lineRequest.Quantity,
                CartonCount = lineRequest.CartonCount,
                UnitsPerCarton = lineRequest.UnitsPerCarton,
                CostPrice = lineRequest.CostPrice,
                SellPrice = lineRequest.SellPrice,
                CarryingCostPercent = lineRequest.CarryingCostPercent,
                DiscountPercent = lineRequest.DiscountPercent,
                TaxPercent = lineRequest.TaxPercent,
            };
            if (line.Quantity <= 0)
                throw new DomainRuleException("Line quantity must be positive.");
            line.LineTotal = line.ComputeLineTotal();
            invoice.Lines.Add(line);
        }

        invoice.TotalAmount = invoice.Lines.Sum(l => l.LineTotal);
        invoice.GrandTotal = Math.Round(invoice.TotalAmount - invoice.BillDiscount, 2);
        if (invoice.GrandTotal < 0)
            throw new DomainRuleException("Bill discount exceeds the total.");

        db.PurchaseInvoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        foreach (var line in invoice.Lines)
        {
            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, invoice.GodownId,
                StockMovementType.PurchaseIn, line.Quantity, invoice.InvoiceDate, userId,
                invoice.DocumentNumber, line.CostPrice), ct);
        }

        // Legacy voucherPurchase.txt: total -> purchase -> dr; total -> supplier -> cr.
        var purchasesAccount = await GetSystemAccountAsync(SystemAccounts.Purchases, ct);
        var voucher = await posting.PostAsync(
            VoucherType.Journal, book.Id, invoice.InvoiceDate,
            [
                new(purchasesAccount, invoice.GrandTotal, 0, $"Purchase {invoice.DocumentNumber}"),
                new(supplier.AccountId, 0, invoice.GrandTotal, $"Purchase from {supplier.CompanyName}"),
            ],
            userId, $"Purchase {invoice.DocumentNumber}",
            isSystemGenerated: true, sourceDocumentNumber: invoice.DocumentNumber, ct: ct);
        invoice.JournalVoucherId = voucher.Id;
        await db.SaveChangesAsync(ct);

        if (request.PaidAmount is > 0)
        {
            await payments.CreateInTransactionAsync(new CreatePaymentRequest(
                invoice.InvoiceDate, "Out", "Supplier", supplier.Id,
                request.PaymentMethod ?? "Cash", request.PaidAmount.Value,
                request.BankId, request.ChequeNo, $"Paid with {invoice.DocumentNumber}",
                [new PaymentAllocationRequest(null, invoice.Id, request.PaidAmount.Value)]),
                userId, ct);
        }

        await tx.CommitAsync(ct);
        return invoice;
    }

    private async Task<int> GetSystemAccountAsync(string key, CancellationToken ct)
    {
        return await db.Accounts.Where(a => a.SystemKey == key).Select(a => a.Id)
            .FirstOrDefaultAsync(ct) is var id && id != 0
            ? id
            : throw new DomainRuleException($"System account '{key}' is missing.");
    }
}
