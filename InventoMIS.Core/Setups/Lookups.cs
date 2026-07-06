using InventoMIS.Core.Common;

namespace InventoMIS.Core.Setups;

/// <summary>Legacy category.</summary>
public class Category : Entity
{
    public required string Name { get; set; }
    public List<SubCategory> SubCategories { get; set; } = [];
}

/// <summary>Legacy subcategory.</summary>
public class SubCategory : Entity
{
    public required string Name { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
}

/// <summary>Legacy measurement (Unit).</summary>
public class UnitOfMeasure : Entity
{
    public required string Name { get; set; }
}

/// <summary>Legacy colors lookup.</summary>
public class Color : Entity
{
    public required string Name { get; set; }
}

/// <summary>Legacy godown (warehouse).</summary>
public class Godown : Entity
{
    public required string Name { get; set; }
    public string? Place { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Legacy manufacturer (code-only table, legacy-analysis §2.2).</summary>
public class Manufacturer : Entity
{
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
    public string? Email { get; set; }
}

/// <summary>Legacy bank. Creating one also creates its ledger account (legacy-analysis §4.11).</summary>
public class Bank : Entity
{
    public required string Name { get; set; }
    /// <summary>Ledger account auto-created under the Bank subgroup.</summary>
    public int? AccountId { get; set; }
}

/// <summary>Legacy bankdetails — the company's own bank accounts.</summary>
public class BankAccount : Entity
{
    public int BankId { get; set; }
    public Bank? Bank { get; set; }
    public required string HolderName { get; set; }
    public required string AccountNumber { get; set; }
}

/// <summary>
/// Legacy companyinfo (single row, D-14). VAT default, inventory mode and current godown drive
/// app behavior exactly as in legacy §4.2.
/// </summary>
public class CompanySettings : Entity
{
    public required string CompanyName { get; set; }
    public string? Address { get; set; }
    public string? PanNo { get; set; }
    public string? VatNo { get; set; }
    public decimal DefaultVatPercent { get; set; }
    public string? ContactDetails { get; set; }
    public string? LogoPath { get; set; }
    public InventoryMode InventoryMode { get; set; } = InventoryMode.General;
    public int? CurrentGodownId { get; set; }
    public CreditLimitPolicy CreditLimitPolicy { get; set; } = CreditLimitPolicy.Warn;
}
