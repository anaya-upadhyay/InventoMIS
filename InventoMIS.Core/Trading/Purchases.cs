using InventoMIS.Core.Common;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;

namespace InventoMIS.Core.Trading;

/// <summary>
/// Legacy purchasemaster. Posting rule (§4.4): Dr Purchases / Cr Supplier for the grand total;
/// payments are separate <see cref="Payment"/> records, not hasPaid/paymentAmount fields (D-7).
/// Every line produces a PurchaseIn stock movement (unlike legacy, L-9).
/// </summary>
public class PurchaseInvoice : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    public DateTime InvoiceDate { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int GodownId { get; set; }
    public Godown? Godown { get; set; }
    public int FiscalBookId { get; set; }
    /// <summary>Bill-level flat discount, applied after line totals as in legacy.</summary>
    public decimal BillDiscount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal GrandTotal { get; set; }
    /// <summary>Voucher generated for this purchase (legacy voucherNos comma list).</summary>
    public int? JournalVoucherId { get; set; }
    /// <summary>PO this invoice was converted from, if any (D-5).</summary>
    public int? PurchaseOrderId { get; set; }

    public List<PurchaseInvoiceLine> Lines { get; set; } = [];
}

/// <summary>
/// Legacy purchasedetail. Line math per legacy §4.4/§4.5: subtotal = unit cost × total units,
/// + carrying-cost % − discount % + tax %.
/// </summary>
public class PurchaseInvoiceLine : Entity
{
    public int PurchaseInvoiceId { get; set; }
    public PurchaseInvoice? Invoice { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public int? ItemVariantId { get; set; }
    public ItemVariant? Variant { get; set; }
    public string? Description { get; set; }
    /// <summary>Total units (legacy shoe mode stored cartoons × pairs-per-cartoon; A-2).</summary>
    public decimal Quantity { get; set; }
    public int? CartonCount { get; set; }
    public int? UnitsPerCarton { get; set; }
    public decimal CostPrice { get; set; }
    public decimal SellPrice { get; set; }
    public decimal CarryingCostPercent { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal LineTotal { get; set; }

    /// <summary>Legacy order of operations (§4.5): +carrying, −discount, +tax, rounded at each step.</summary>
    public decimal ComputeLineTotal()
    {
        var total = Math.Round(CostPrice * Quantity, 2);
        total = Math.Round(total + total * CarryingCostPercent / 100m, 2);
        total = Math.Round(total - total * DiscountPercent / 100m, 2);
        total = Math.Round(total + total * TaxPercent / 100m, 2);
        return total;
    }
}

/// <summary>Legacy ordermaster/orderdetail with a real lifecycle (D-5).</summary>
public class PurchaseOrder : AuditableEntity
{
    public required string DocumentNumber { get; set; }
    public DateTime OrderDate { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int? OrderedByEmployeeId { get; set; }
    public Employee? OrderedByEmployee { get; set; }
    public int FiscalBookId { get; set; }
    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;

    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

public class PurchaseOrderLine : Entity
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? Order { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public int? ItemVariantId { get; set; }
    public decimal Quantity { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal CostPrice { get; set; }
    public DateTime? ExpectedDeliveryDate { get; set; }
    public DateTime? ArrivalDate { get; set; }
}
