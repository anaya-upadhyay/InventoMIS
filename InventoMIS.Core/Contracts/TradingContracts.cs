namespace InventoMIS.Core.Contracts;

// ---- Purchases ----

public record PurchaseLineRequest(
    int ItemId,
    int? ItemVariantId,
    decimal Quantity,
    int? CartonCount,
    int? UnitsPerCarton,
    decimal CostPrice,
    decimal SellPrice,
    decimal CarryingCostPercent,
    decimal DiscountPercent,
    decimal TaxPercent,
    string? Description = null);

public record CreatePurchaseRequest(
    DateTime InvoiceDate,
    int SupplierId,
    int GodownId,
    decimal BillDiscount,
    List<PurchaseLineRequest> Lines,
    // Legacy "paid now" flow (§4.4): optional immediate payment posted with the invoice.
    decimal? PaidAmount = null,
    string? PaymentMethod = null,
    int? BankId = null,
    string? ChequeNo = null);

public record PurchaseSummaryDto(
    int Id, string DocumentNumber, DateTime InvoiceDate, string SupplierName,
    decimal GrandTotal, decimal PaidAmount, string? VoucherNumber);

public record PurchaseDetailDto(
    int Id, string DocumentNumber, DateTime InvoiceDate, int SupplierId, string SupplierName,
    int GodownId, decimal TotalAmount, decimal BillDiscount, decimal GrandTotal,
    string? VoucherNumber, List<PurchaseLineDto> Lines);

public record PurchaseLineDto(
    int ItemId, string ItemCode, string ItemName, int? ItemVariantId, string? VariantName,
    decimal Quantity, int? CartonCount, decimal CostPrice, decimal LineTotal);

// ---- Purchase orders ----

public record PurchaseOrderLineRequest(
    int ItemId, int? ItemVariantId, decimal Quantity, decimal CostPrice,
    DateTime? ExpectedDeliveryDate);

public record CreatePurchaseOrderRequest(
    DateTime OrderDate, int SupplierId, int? OrderedByEmployeeId,
    List<PurchaseOrderLineRequest> Lines);

public record ReceivePurchaseOrderRequest(
    int GodownId, List<ReceiveOrderLine> Lines);

public record ReceiveOrderLine(int OrderLineId, decimal ReceiveQuantity);

public record PurchaseOrderDto(
    int Id, string DocumentNumber, DateTime OrderDate, int SupplierId, string SupplierName,
    string Status, List<PurchaseOrderLineDto> Lines);

public record PurchaseOrderLineDto(
    int Id, int ItemId, string ItemCode, string ItemName, int? ItemVariantId,
    decimal Quantity, decimal ReceivedQuantity, decimal CostPrice);

// ---- Sales ----

public record SalesLineRequest(
    int ItemId,
    int? ItemVariantId,
    decimal Quantity,
    decimal UnitPrice,
    decimal CarryingCostPercent,
    decimal DiscountPercent,
    decimal TaxPercent);

public record CreateSalesRequest(
    DateTime InvoiceDate,
    int CustomerId,
    int GodownId,
    string? ReceiptNo,
    decimal BillDiscount,
    List<SalesLineRequest> Lines,
    // Immediate payment split, legacy Cash/Cheque with implicit credit (§4.5 / A-8).
    decimal CashAmount = 0,
    decimal ChequeAmount = 0,
    int? BankId = null,
    string? ChequeNo = null);

public record SalesSummaryDto(
    int Id, string DocumentNumber, string? ReceiptNo, DateTime InvoiceDate, string CustomerName,
    decimal GrandTotal, decimal PaidAmount, decimal CreditAmount, string? VoucherNumber);

public record SalesDetailDto(
    int Id, string DocumentNumber, string? ReceiptNo, DateTime InvoiceDate,
    int CustomerId, string CustomerName, int GodownId,
    decimal TotalAmount, decimal BillDiscount, decimal GrandTotal,
    string? VoucherNumber, List<SalesLineDto> Lines);

public record SalesLineDto(
    int ItemId, string ItemCode, string ItemName, int? ItemVariantId, string? VariantName,
    decimal Quantity, decimal UnitPrice, decimal LineTotal);

// ---- Sales returns ----

public record SalesReturnLineRequest(
    int ItemId, int? ItemVariantId, decimal ReturnQuantity, decimal DamageQuantity,
    decimal UnitPrice);

public record CreateSalesReturnRequest(
    DateTime ReturnDate, int SalesInvoiceId, List<SalesReturnLineRequest> Lines);

public record SalesReturnDto(
    int Id, string DocumentNumber, DateTime ReturnDate, string SalesDocumentNumber,
    decimal TotalCreditAmount, string? VoucherNumber);

// ---- Payments ----

public record PaymentAllocationRequest(int? SalesInvoiceId, int? PurchaseInvoiceId, decimal Amount);

public record CreatePaymentRequest(
    DateTime PaymentDate,
    string Direction,       // "In" | "Out"
    string PartyKind,       // "Customer" | "Supplier"
    int PartyId,
    string Method,          // "Cash" | "Bank" | "Cheque"
    decimal Amount,
    int? BankId,
    string? ChequeNo,
    string? Notes,
    List<PaymentAllocationRequest> Allocations);

public record PaymentDto(
    int Id, string DocumentNumber, DateTime PaymentDate, string Direction, string PartyKind,
    int PartyId, string PartyName, string Method, decimal Amount, decimal AllocatedAmount,
    string? VoucherNumber);

public record PartyOutstandingDto(
    int PartyId, string PartyName, decimal InvoicedTotal, decimal PaidTotal, decimal Outstanding);

/// <summary>An invoice a payment can be allocated against (outstanding &gt; 0).</summary>
public record OpenInvoiceDto(
    int InvoiceId, string DocumentNumber, DateTime Date, decimal GrandTotal,
    decimal Paid, decimal Outstanding);

// ---- Stock & movements ----

public record StockRowDto(
    int ItemId, string ItemCode, string ItemName, int? ItemVariantId, string? VariantName,
    int GodownId, string GodownName, decimal Quantity);

public record TransferLineRequest(int ItemId, int? ItemVariantId, decimal Quantity);

public record CreateTransferRequest(
    DateTime TransferDate, int FromGodownId, int ToGodownId, List<TransferLineRequest> Lines);

public record TransferDto(
    int Id, string DocumentNumber, DateTime TransferDate,
    string FromGodownName, string ToGodownName, int LineCount);

public record IssueLineRequest(int ItemId, int? ItemVariantId, decimal Quantity);

public record CreateIssueRequest(
    DateTime IssueDate, int GodownId, int? IssuedToEmployeeId, string? Purpose,
    List<IssueLineRequest> Lines);

public record OpeningStockLineRequest(
    int ItemId, int? ItemVariantId, int GodownId, decimal Quantity, decimal UnitCost);

public record CreateOpeningStockRequest(DateTime EntryDate, List<OpeningStockLineRequest> Lines);
