using InventoMIS.Core.Common;

namespace InventoMIS.Core.Setups;

/// <summary>Legacy customercategory.</summary>
public class CustomerCategory : Entity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
}

/// <summary>Legacy customerrank.</summary>
public class CustomerRank : Entity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
}

/// <summary>
/// Legacy customers. Each customer owns a debtor ledger account (auto-created, §4.11).
/// CreditLimit replaces the code-only creditAmount column and is actually enforced (D-8).
/// </summary>
public class Customer : AuditableEntity
{
    public required string CompanyName { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Contact1 { get; set; }
    public string? Contact2 { get; set; }
    public string? Address { get; set; }
    public string? District { get; set; }
    public string? Email { get; set; }
    public string? PanNo { get; set; }
    public string? VatNo { get; set; }
    public string? PhotoPath { get; set; }
    public string? CitizenshipPhotoPath { get; set; }
    public int? CategoryId { get; set; }
    public CustomerCategory? Category { get; set; }
    public int? RankId { get; set; }
    public CustomerRank? Rank { get; set; }
    public decimal CreditLimit { get; set; }
    /// <summary>Debtor ledger account auto-created for this customer.</summary>
    public int AccountId { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Legacy suppliers. Owns a creditor ledger account (auto-created, §4.11).</summary>
public class Supplier : AuditableEntity
{
    public required string CompanyName { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? JobTitle { get; set; }
    public string? BusinessPhone { get; set; }
    public string? Mobile { get; set; }
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public string? PhotoPath { get; set; }
    /// <summary>Creditor ledger account auto-created for this supplier.</summary>
    public int AccountId { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Legacy employee. Owns a ledger account (auto-created, §4.11).</summary>
public class Employee : AuditableEntity
{
    public required string FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Contact1 { get; set; }
    public string? Contact2 { get; set; }
    public string? Address { get; set; }
    public string? Email { get; set; }
    public string? PhotoPath { get; set; }
    public int AccountId { get; set; }
    public bool IsActive { get; set; } = true;

    public string FullName => string.IsNullOrWhiteSpace(LastName) ? FirstName : $"{FirstName} {LastName}";
}
