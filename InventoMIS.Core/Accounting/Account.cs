using InventoMIS.Core.Common;

namespace InventoMIS.Core.Accounting;

/// <summary>
/// Chart of accounts as a single self-referencing tree (D-3), replacing the legacy 5-table
/// design (accategory → acsubcategory → groups → subgroups → acheads) and its computed
/// "hierarchy" strings. The legacy account code cat.subcat.group.subgroup.acId is preserved in
/// <see cref="Code"/> as dotted local sequence numbers so migrated codes stay recognizable.
/// </summary>
public class Account : AuditableEntity
{
    public required string Name { get; set; }
    /// <summary>Dotted hierarchical code, e.g. "1.1.1.1" = Assets > Current Assets > Cash group > Cash In Hand.</summary>
    public required string Code { get; set; }
    public AccountType AccountType { get; set; }
    public int? ParentId { get; set; }
    public Account? Parent { get; set; }
    public List<Account> Children { get; set; } = [];
    /// <summary>Only leaf/postable accounts may appear on journal lines.</summary>
    public bool IsPostable { get; set; } = true;
    /// <summary>
    /// System accounts (Cash In Hand, Sales, Purchases, Sales Returns, Retained Earnings, …) are
    /// referenced by <see cref="SystemKey"/> instead of by name (fixes L-11) and cannot be deleted.
    /// </summary>
    public string? SystemKey { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Well-known <see cref="Account.SystemKey"/> values seeded at install time.</summary>
public static class SystemAccounts
{
    public const string CashInHand = "CASH_IN_HAND";
    public const string Sales = "SALES";
    public const string Purchases = "PURCHASES";
    public const string SalesReturns = "SALES_RETURNS";
    public const string RetainedEarnings = "RETAINED_EARNINGS";
    public const string OpeningBalanceEquity = "OPENING_BALANCE_EQUITY";
    public const string InventoryDamage = "INVENTORY_DAMAGE";
    /// <summary>Parent under which customer (debtor) accounts are auto-created (§4.11).</summary>
    public const string DebtorsParent = "DEBTORS";
    /// <summary>Parent under which supplier (creditor) accounts are auto-created (§4.11).</summary>
    public const string CreditorsParent = "CREDITORS";
    /// <summary>Parent under which bank ledger accounts are auto-created (§4.11).</summary>
    public const string BanksParent = "BANKS";
    /// <summary>Parent under which employee accounts are auto-created (§4.11).</summary>
    public const string EmployeesParent = "EMPLOYEES";
}
