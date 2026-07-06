using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;
using InventoMIS.Core.Trading;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Sales invoice posting (legacy Sales.cs, §4.5), transactional: document + SaleOut stock
/// movements (availability enforced) + Dr Customer / Cr Sales voucher + optional immediate
/// cash/cheque receipt. The remainder is customer credit — checked against the credit limit
/// per company policy (D-8; legacy stored a limit but never used it).
/// </summary>
public class SalesService(
    AppDbContext db,
    DocumentNumberService numbers,
    JournalPostingService posting,
    StockService stock,
    FiscalBookResolver books,
    PaymentService payments)
{
    public record CreateResult(SalesInvoice Invoice, string? CreditWarning);

    public async Task<CreateResult> CreateAsync(
        CreateSalesRequest request, int userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new DomainRuleException("A sale needs at least one line.");
        if (request.CashAmount < 0 || request.ChequeAmount < 0)
            throw new DomainRuleException("Payment amounts must not be negative.");

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new DomainRuleException("Customer not found.");
        if (!customer.IsActive)
            throw new DomainRuleException($"Customer '{customer.CompanyName}' is inactive.");
        if (!await db.Godowns.AnyAsync(g => g.Id == request.GodownId && g.IsActive, ct))
            throw new DomainRuleException("Godown not found or inactive.");
        if (!string.IsNullOrWhiteSpace(request.ReceiptNo)
            && await db.SalesInvoices.AnyAsync(i => i.ReceiptNo == request.ReceiptNo, ct))
            throw new DomainRuleException($"Receipt no '{request.ReceiptNo}' is already used.");

        var book = await books.ResolveAsync(request.InvoiceDate, ct);

        var invoice = new SalesInvoice
        {
            DocumentNumber = "", // allocated inside the transaction below
            ReceiptNo = string.IsNullOrWhiteSpace(request.ReceiptNo) ? null : request.ReceiptNo.Trim(),
            InvoiceDate = request.InvoiceDate.Date,
            CustomerId = customer.Id,
            GodownId = request.GodownId,
            FiscalBookId = book.Id,
            SalesPersonUserId = userId,
            BillDiscount = request.BillDiscount,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };

        foreach (var lineRequest in request.Lines)
        {
            if (lineRequest.Quantity <= 0)
                throw new DomainRuleException("Line quantity must be positive.");
            var line = new SalesInvoiceLine
            {
                ItemId = lineRequest.ItemId,
                ItemVariantId = lineRequest.ItemVariantId,
                Quantity = lineRequest.Quantity,
                UnitPrice = lineRequest.UnitPrice,
                CarryingCostPercent = lineRequest.CarryingCostPercent,
                DiscountPercent = lineRequest.DiscountPercent,
                TaxPercent = lineRequest.TaxPercent,
            };
            line.LineTotal = line.ComputeLineTotal();
            invoice.Lines.Add(line);
        }

        invoice.TotalAmount = invoice.Lines.Sum(l => l.LineTotal);
        invoice.TaxAmount = 0; // line-level tax is already inside LineTotal, as in legacy
        invoice.GrandTotal = Math.Round(invoice.TotalAmount - invoice.BillDiscount, 2);
        if (invoice.GrandTotal < 0)
            throw new DomainRuleException("Bill discount exceeds the total.");

        var paidNow = Math.Round(request.CashAmount + request.ChequeAmount, 2);
        if (paidNow > invoice.GrandTotal)
            throw new DomainRuleException("Payment exceeds the invoice total.");
        var creditAmount = invoice.GrandTotal - paidNow;

        // Credit-limit policy (D-8): outstanding + new credit vs customer.CreditLimit.
        string? creditWarning = null;
        if (creditAmount > 0 && customer.CreditLimit > 0)
        {
            var settings = await db.CompanySettings.AsNoTracking().FirstAsync(ct);
            if (settings.CreditLimitPolicy != CreditLimitPolicy.Ignore)
            {
                var outstanding = await payments.GetCustomerOutstandingAsync(customer.Id, ct);
                if (outstanding + creditAmount > customer.CreditLimit)
                {
                    var message =
                        $"Credit limit exceeded for {customer.CompanyName}: outstanding " +
                        $"{outstanding:N2} + this sale {creditAmount:N2} > limit {customer.CreditLimit:N2}.";
                    if (settings.CreditLimitPolicy == CreditLimitPolicy.Block)
                        throw new DomainRuleException(message);
                    creditWarning = message;
                }
            }
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        invoice.DocumentNumber = await numbers.NextAsync(
            DocumentNumberService.Prefixes.Sale, book.Id, ct);
        db.SalesInvoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        foreach (var line in invoice.Lines)
        {
            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, invoice.GodownId,
                StockMovementType.SaleOut, line.Quantity, invoice.InvoiceDate, userId,
                invoice.DocumentNumber), ct);
        }

        // Legacy §4.5 voucher 1: Dr Customer / Cr Sales for the grand total.
        var salesAccount = await GetSystemAccountAsync(SystemAccounts.Sales, ct);
        var voucher = await posting.PostAsync(
            VoucherType.Journal, book.Id, invoice.InvoiceDate,
            [
                new(customer.AccountId, invoice.GrandTotal, 0, $"Sold to {customer.CompanyName}"),
                new(salesAccount, 0, invoice.GrandTotal, $"Sale {invoice.DocumentNumber}"),
            ],
            userId, $"Sale {invoice.DocumentNumber}",
            isSystemGenerated: true, sourceDocumentNumber: invoice.DocumentNumber, ct: ct);
        invoice.JournalVoucherId = voucher.Id;
        await db.SaveChangesAsync(ct);

        // Voucher 2 equivalent (legacy split cash/cheque receipt) via PaymentService.
        if (request.CashAmount > 0)
        {
            await payments.CreateInTransactionAsync(new CreatePaymentRequest(
                invoice.InvoiceDate, "In", "Customer", customer.Id, "Cash",
                request.CashAmount, null, null, $"Cash on sale {invoice.DocumentNumber}",
                [new PaymentAllocationRequest(invoice.Id, null, request.CashAmount)]),
                userId, ct);
        }
        if (request.ChequeAmount > 0)
        {
            await payments.CreateInTransactionAsync(new CreatePaymentRequest(
                invoice.InvoiceDate, "In", "Customer", customer.Id, "Cheque",
                request.ChequeAmount, request.BankId, request.ChequeNo,
                $"Cheque on sale {invoice.DocumentNumber}",
                [new PaymentAllocationRequest(invoice.Id, null, request.ChequeAmount)]),
                userId, ct);
        }

        await tx.CommitAsync(ct);
        return new CreateResult(invoice, creditWarning);
    }

    private async Task<int> GetSystemAccountAsync(string key, CancellationToken ct)
    {
        var id = await db.Accounts.Where(a => a.SystemKey == key)
            .Select(a => a.Id).FirstOrDefaultAsync(ct);
        return id != 0 ? id : throw new DomainRuleException($"System account '{key}' is missing.");
    }
}
