using InventoMIS.Core.Common;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;

namespace InventoMIS.Core.Trading;

/// <summary>
/// Legacy salesmaster. Posting rule (§4.5): Dr Customer / Cr Sales for the grand total; any
/// immediate cash/cheque payment is a <see cref="Payment"/> allocated to this invoice (D-7)
/// instead of legacy CashAmt/ChequeAmt columns and the constant PaymentType 'T O P' (A-8).
/// Every line produces a SaleOut stock movement checked against available stock.
/// </summary>
public class SalesInvoice : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    /// <summary>Legacy receiptNo — kept as an optional manual reference, unique when present.</summary>
    public string? ReceiptNo { get; set; }
    public DateTime InvoiceDate { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int GodownId { get; set; }
    public Godown? Godown { get; set; }
    public int FiscalBookId { get; set; }
    public int? SalesPersonUserId { get; set; }
    public decimal TotalAmount { get; set; }
    /// <summary>Bill-level flat discount (legacy behavior).</summary>
    public decimal BillDiscount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public int? JournalVoucherId { get; set; }

    public List<SalesInvoiceLine> Lines { get; set; } = [];
}

/// <summary>Legacy salesdetail with legacy line math (§4.5).</summary>
public class SalesInvoiceLine : Entity
{
    public int SalesInvoiceId { get; set; }
    public SalesInvoice? Invoice { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public int? ItemVariantId { get; set; }
    public ItemVariant? Variant { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal CarryingCostPercent { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal LineTotal { get; set; }

    /// <summary>Same operation order as legacy Sales.cs: +carrying, −discount, +tax.</summary>
    public decimal ComputeLineTotal()
    {
        var total = Math.Round(UnitPrice * Quantity, 2);
        total = Math.Round(total + total * CarryingCostPercent / 100m, 2);
        total = Math.Round(total - total * DiscountPercent / 100m, 2);
        total = Math.Round(total + total * TaxPercent / 100m, 2);
        return total;
    }
}

/// <summary>
/// Legacy salesreturnmaster/-detail. Deviation D-6/A-3: returns now restock the non-damaged
/// quantity, move damaged quantity to the damage bucket, and post a reversal voucher
/// (Dr Sales Returns / Cr Customer) — legacy recorded rows with no effect at all.
/// </summary>
public class SalesReturn : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    public DateTime ReturnDate { get; set; }
    public int SalesInvoiceId { get; set; }
    public SalesInvoice? SalesInvoice { get; set; }
    public int FiscalBookId { get; set; }
    public decimal TotalCreditAmount { get; set; }
    public int? JournalVoucherId { get; set; }

    public List<SalesReturnLine> Lines { get; set; } = [];
}

public class SalesReturnLine : Entity
{
    public int SalesReturnId { get; set; }
    public SalesReturn? Return { get; set; }
    public int ItemId { get; set; }
    public int? ItemVariantId { get; set; }
    /// <summary>Sellable quantity returned to stock.</summary>
    public decimal ReturnQuantity { get; set; }
    /// <summary>Legacy damageQty — written off to the damage bucket (A-6).</summary>
    public decimal DamageQuantity { get; set; }
    /// <summary>Unit price credited, defaulting to the original invoice line price.</summary>
    public decimal UnitPrice { get; set; }
}

/// <summary>
/// Legacy itemstransfermaster/-detail. Deviation: posts real TransferOut/TransferIn stock
/// movements with availability validation — legacy logged transfers without moving stock (§4.9).
/// </summary>
public class GodownTransfer : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    public DateTime TransferDate { get; set; }
    public int FromGodownId { get; set; }
    public Godown? FromGodown { get; set; }
    public int ToGodownId { get; set; }
    public Godown? ToGodown { get; set; }
    public int FiscalBookId { get; set; }

    public List<GodownTransferLine> Lines { get; set; } = [];
}

public class GodownTransferLine : Entity
{
    public int GodownTransferId { get; set; }
    public GodownTransfer? Transfer { get; set; }
    public int ItemId { get; set; }
    public int? ItemVariantId { get; set; }
    public decimal Quantity { get; set; }
}

/// <summary>
/// Stock issue (write-out without a sale). Legacy IssueForm was an empty stub whose comment said
/// "ISSUE is the term alternative of SALES"; modeled here as a plain stock-out document.
/// </summary>
public class StockIssue : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    public DateTime IssueDate { get; set; }
    public int GodownId { get; set; }
    public int FiscalBookId { get; set; }
    public int? IssuedToEmployeeId { get; set; }
    public string? Purpose { get; set; }

    public List<StockIssueLine> Lines { get; set; } = [];
}

public class StockIssueLine : Entity
{
    public int StockIssueId { get; set; }
    public StockIssue? Issue { get; set; }
    public int ItemId { get; set; }
    public int? ItemVariantId { get; set; }
    public decimal Quantity { get; set; }
}

/// <summary>
/// Opening stock entry (legacy OldStockEntryForm, which abused ordermaster/orderdetail — A-5).
/// Posts OpeningStock movements per line.
/// </summary>
public class OpeningStockEntry : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    public DateTime EntryDate { get; set; }
    public int FiscalBookId { get; set; }

    public List<OpeningStockLine> Lines { get; set; } = [];
}

public class OpeningStockLine : Entity
{
    public int OpeningStockEntryId { get; set; }
    public OpeningStockEntry? Entry { get; set; }
    public int ItemId { get; set; }
    public int? ItemVariantId { get; set; }
    public int GodownId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
}
