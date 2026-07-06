using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Trading;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// First-class payments with invoice allocations (D-7). Posting rules per legacy
/// voucherPurchase.txt and Sales.cs (§4.4/§4.5):
///   Out (pay supplier): Dr Supplier / Cr Cash-or-Bank
///   In (receive from customer): Dr Cash-or-Bank / Cr Customer
/// </summary>
public class PaymentService(
    AppDbContext db,
    DocumentNumberService numbers,
    JournalPostingService posting,
    FiscalBookResolver books)
{
    public async Task<Payment> CreateAsync(
        CreatePaymentRequest request, int userId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var payment = await CreateInTransactionAsync(request, userId, ct);
        await tx.CommitAsync(ct);
        return payment;
    }

    /// <summary>Core logic without its own transaction, for callers already inside one.</summary>
    public async Task<Payment> CreateInTransactionAsync(
        CreatePaymentRequest request, int userId, CancellationToken ct = default)
    {
        if (!Enum.TryParse<PaymentDirection>(request.Direction, out var direction))
            throw new DomainRuleException("Direction must be In or Out.");
        if (!Enum.TryParse<PartyKind>(request.PartyKind, out var partyKind))
            throw new DomainRuleException("PartyKind must be Customer or Supplier.");
        if (!Enum.TryParse<PaymentMethod>(request.Method, out var method))
            throw new DomainRuleException("Method must be Cash, Bank or Cheque.");

        var (partyName, partyAccountId) = partyKind switch
        {
            PartyKind.Customer => await db.Customers.Where(c => c.Id == request.PartyId)
                    .Select(c => new ValueTuple<string, int>(c.CompanyName, c.AccountId))
                    .FirstOrDefaultAsync(ct),
            _ => await db.Suppliers.Where(s => s.Id == request.PartyId)
                    .Select(s => new ValueTuple<string, int>(s.CompanyName, s.AccountId))
                    .FirstOrDefaultAsync(ct),
        };
        if (partyAccountId == 0)
            throw new DomainRuleException($"{partyKind} {request.PartyId} not found.");

        var book = await books.ResolveAsync(request.PaymentDate, ct);

        var payment = new Payment
        {
            DocumentNumber = await numbers.NextAsync(
                direction == PaymentDirection.In
                    ? DocumentNumberService.Prefixes.PaymentIn
                    : DocumentNumberService.Prefixes.PaymentOut,
                book.Id, ct),
            PaymentDate = request.PaymentDate.Date,
            Direction = direction,
            PartyKind = partyKind,
            PartyId = request.PartyId,
            Method = method,
            BankId = request.BankId,
            ChequeNo = request.ChequeNo,
            Amount = request.Amount,
            FiscalBookId = book.Id,
            Notes = request.Notes,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };

        foreach (var allocation in request.Allocations)
        {
            if (allocation.Amount <= 0)
                throw new DomainRuleException("Allocation amounts must be positive.");
            if (allocation.SalesInvoiceId is not null == (allocation.PurchaseInvoiceId is not null))
                throw new DomainRuleException(
                    "Each allocation targets exactly one sales OR purchase invoice.");
            payment.Allocations.Add(new PaymentAllocation
            {
                SalesInvoiceId = allocation.SalesInvoiceId,
                PurchaseInvoiceId = allocation.PurchaseInvoiceId,
                Amount = allocation.Amount,
            });
        }

        payment.EnsureValid();
        await ValidateAllocationsAsync(payment, ct);

        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);

        // Money account: Cash for cash; the bank's ledger account otherwise.
        int moneyAccountId;
        if (method == PaymentMethod.Cash)
        {
            moneyAccountId = await GetSystemAccountAsync(SystemAccounts.CashInHand, ct);
        }
        else
        {
            var bankAccountId = await db.Banks.Where(b => b.Id == payment.BankId)
                .Select(b => b.AccountId).FirstOrDefaultAsync(ct);
            moneyAccountId = bankAccountId
                ?? throw new DomainRuleException("Selected bank has no ledger account.");
        }

        var particulars = method == PaymentMethod.Cheque
            ? $"Cheque {payment.ChequeNo}" : method.ToString();
        var lines = direction == PaymentDirection.In
            ? new List<JournalPostingService.LineSpec>
            {
                new(moneyAccountId, payment.Amount, 0, particulars),
                new(partyAccountId, 0, payment.Amount, $"Received from {partyName}"),
            }
            : [
                new(partyAccountId, payment.Amount, 0, $"Paid to {partyName}"),
                new(moneyAccountId, 0, payment.Amount, particulars),
            ];

        var voucher = await posting.PostAsync(
            direction == PaymentDirection.In ? VoucherType.Receipt : VoucherType.Payment,
            book.Id, payment.PaymentDate, lines, userId,
            $"{(direction == PaymentDirection.In ? "Receipt" : "Payment")} {payment.DocumentNumber}",
            isSystemGenerated: true, sourceDocumentNumber: payment.DocumentNumber, ct: ct);
        payment.JournalVoucherId = voucher.Id;
        await db.SaveChangesAsync(ct);
        return payment;
    }

    /// <summary>Allocations must reference the same party and not exceed invoice outstanding.</summary>
    private async Task ValidateAllocationsAsync(Payment payment, CancellationToken ct)
    {
        foreach (var allocation in payment.Allocations)
        {
            if (allocation.SalesInvoiceId is { } salesId)
            {
                if (payment.PartyKind != PartyKind.Customer || payment.Direction != PaymentDirection.In)
                    throw new DomainRuleException("Sales invoices can only be allocated on customer receipts.");
                var invoice = await db.SalesInvoices.FirstOrDefaultAsync(i => i.Id == salesId, ct)
                    ?? throw new DomainRuleException($"Sales invoice {salesId} not found.");
                if (invoice.CustomerId != payment.PartyId)
                    throw new DomainRuleException("Allocation invoice belongs to a different customer.");
                var alreadyPaid = await db.PaymentAllocations
                    .Where(a => a.SalesInvoiceId == salesId)
                    .SumAsync(a => a.Amount, ct);
                if (alreadyPaid + allocation.Amount > invoice.GrandTotal)
                    throw new DomainRuleException(
                        $"Allocation exceeds outstanding on {invoice.DocumentNumber}.");
            }
            else if (allocation.PurchaseInvoiceId is { } purchaseId)
            {
                if (payment.PartyKind != PartyKind.Supplier || payment.Direction != PaymentDirection.Out)
                    throw new DomainRuleException("Purchase invoices can only be allocated on supplier payments.");
                var invoice = await db.PurchaseInvoices.FirstOrDefaultAsync(i => i.Id == purchaseId, ct)
                    ?? throw new DomainRuleException($"Purchase invoice {purchaseId} not found.");
                if (invoice.SupplierId != payment.PartyId)
                    throw new DomainRuleException("Allocation invoice belongs to a different supplier.");
                var alreadyPaid = await db.PaymentAllocations
                    .Where(a => a.PurchaseInvoiceId == purchaseId)
                    .SumAsync(a => a.Amount, ct);
                if (alreadyPaid + allocation.Amount > invoice.GrandTotal)
                    throw new DomainRuleException(
                        $"Allocation exceeds outstanding on {invoice.DocumentNumber}.");
            }
        }
    }

    /// <summary>Customer outstanding = invoiced − returns credited − receipts allocated.</summary>
    public async Task<decimal> GetCustomerOutstandingAsync(int customerId, CancellationToken ct = default)
    {
        var invoiced = await db.SalesInvoices
            .Where(i => i.CustomerId == customerId)
            .SumAsync(i => i.GrandTotal, ct);
        var returned = await db.SalesReturns
            .Where(r => r.SalesInvoice!.CustomerId == customerId)
            .SumAsync(r => r.TotalCreditAmount, ct);
        var received = await db.PaymentAllocations
            .Where(a => a.SalesInvoice!.CustomerId == customerId)
            .SumAsync(a => a.Amount, ct);
        return invoiced - returned - received;
    }

    private async Task<int> GetSystemAccountAsync(string key, CancellationToken ct)
    {
        var id = await db.Accounts.Where(a => a.SystemKey == key)
            .Select(a => a.Id).FirstOrDefaultAsync(ct);
        return id != 0 ? id : throw new DomainRuleException($"System account '{key}' is missing.");
    }
}
