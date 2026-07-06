namespace InventoMIS.Core.Common;

/// <summary>Replaces legacy accategory rows 1-4; Equity promoted out of Liabilities (D-3).</summary>
public enum AccountType
{
    Assets = 1,
    Liabilities = 2,
    Income = 3,
    Expenses = 4,
    Equity = 5,
}

/// <summary>Legacy voucher prefixes J / P / R / O (legacy-analysis §4.12).</summary>
public enum VoucherType
{
    Journal = 1,
    Payment = 2,
    Receipt = 3,
    OpeningBalance = 4,
}

/// <summary>Movement types of the stock ledger (D-1). Sign is defined per type.</summary>
public enum StockMovementType
{
    OpeningStock = 1,
    PurchaseIn = 2,
    SaleOut = 3,
    SaleReturnIn = 4,
    DamageOut = 5,
    TransferOut = 6,
    TransferIn = 7,
    IssueOut = 8,
    Adjustment = 9,
}

public enum PaymentMethod
{
    Cash = 1,
    Bank = 2,
    Cheque = 3,
}

/// <summary>Money received from a party (In) or paid to a party (Out).</summary>
public enum PaymentDirection
{
    In = 1,
    Out = 2,
}

public enum PartyKind
{
    Customer = 1,
    Supplier = 2,
}

/// <summary>PO lifecycle replacing legacy HasArrived flags (D-5).</summary>
public enum PurchaseOrderStatus
{
    Draft = 1,
    Ordered = 2,
    PartiallyReceived = 3,
    Received = 4,
    Closed = 5,
    Cancelled = 6,
}

/// <summary>
/// Legacy companyinfo.inventorytype. Medical mode is out of scope (A-7); the enum only affects
/// which variant fields the UI surfaces, not the schema (D-14).
/// </summary>
public enum InventoryMode
{
    General = 1,
    Shoe = 2,
}

/// <summary>What to do when a sale would exceed the customer's credit limit (D-8).</summary>
public enum CreditLimitPolicy
{
    Ignore = 0,
    Warn = 1,
    Block = 2,
}
