using InventoMIS.Core.Common;
using InventoMIS.Core.Setups;

namespace InventoMIS.Core.Trading;

/// <summary>
/// First-class payment (D-7), replacing legacy inline CashAmt/ChequeAmt on sales and
/// hasPaid/paymentAmount on purchases. Posting rules follow legacy voucherPurchase.txt:
///  - Out (to supplier): Dr Supplier / Cr Cash-or-Bank
///  - In (from customer): Dr Cash-or-Bank / Cr Customer
/// Partial payments are supported via allocations against invoices; unallocated remainder is
/// treated as on-account.
/// </summary>
public class Payment : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    public DateTime PaymentDate { get; set; }
    public PaymentDirection Direction { get; set; }
    public PartyKind PartyKind { get; set; }
    /// <summary>CustomerId or SupplierId depending on <see cref="PartyKind"/>.</summary>
    public int PartyId { get; set; }
    public PaymentMethod Method { get; set; }
    public int? BankId { get; set; }
    public Bank? Bank { get; set; }
    public string? ChequeNo { get; set; }
    public decimal Amount { get; set; }
    public int FiscalBookId { get; set; }
    public int? JournalVoucherId { get; set; }
    public string? Notes { get; set; }

    public List<PaymentAllocation> Allocations { get; set; } = [];

    public decimal AllocatedAmount => Allocations.Sum(a => a.Amount);

    public void EnsureValid()
    {
        if (Amount <= 0)
            throw new DomainRuleException("Payment amount must be positive.");
        if (AllocatedAmount > Amount)
            throw new DomainRuleException("Allocations exceed the payment amount.");
        if (Method == PaymentMethod.Cheque && string.IsNullOrWhiteSpace(ChequeNo))
            throw new DomainRuleException("Cheque payments require a cheque number.");
        if (Method != PaymentMethod.Cash && BankId is null)
            throw new DomainRuleException("Bank/cheque payments require a bank.");
    }
}

/// <summary>Portion of a payment applied to one invoice (sales or purchase by direction).</summary>
public class PaymentAllocation : Entity
{
    public int PaymentId { get; set; }
    public Payment? Payment { get; set; }
    public int? SalesInvoiceId { get; set; }
    public SalesInvoice? SalesInvoice { get; set; }
    public int? PurchaseInvoiceId { get; set; }
    public PurchaseInvoice? PurchaseInvoice { get; set; }
    public decimal Amount { get; set; }
}
