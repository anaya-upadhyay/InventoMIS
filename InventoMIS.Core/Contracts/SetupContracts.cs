namespace InventoMIS.Core.Contracts;

/// <summary>
/// Wire contracts shared by the API and the Web client. Records double as create/update
/// payloads (Id = 0 on create) and list rows.
/// </summary>
public record LookupDto(int Id, string Name);

public record SubCategoryDto(int Id, string Name, int CategoryId, string? CategoryName = null);

public record GodownDto(int Id, string Name, string? Place, bool IsActive);

public record ManufacturerDto(
    int Id, string Name, string? Phone, string? Street, string? City, string? Country, string? Email);

public record BankDto(int Id, string Name);

public record BankAccountDto(
    int Id, int BankId, string HolderName, string AccountNumber, string? BankName = null);

public record CustomerCategoryDto(int Id, string Name, string? Description);

public record CustomerRankDto(int Id, string Name, string? Description);

public record CustomerDto(
    int Id,
    string CompanyName,
    string? FirstName,
    string? LastName,
    string? Contact1,
    string? Contact2,
    string? Address,
    string? District,
    string? Email,
    string? PanNo,
    string? VatNo,
    int? CategoryId,
    int? RankId,
    decimal CreditLimit,
    bool IsActive,
    int AccountId = 0);

public record SupplierDto(
    int Id,
    string CompanyName,
    string? FirstName,
    string? LastName,
    string? JobTitle,
    string? BusinessPhone,
    string? Mobile,
    string? Street,
    string? City,
    string? Country,
    string? Email,
    string? Notes,
    bool IsActive,
    int AccountId = 0);

public record EmployeeDto(
    int Id,
    string FirstName,
    string? LastName,
    string? Contact1,
    string? Contact2,
    string? Address,
    string? Email,
    bool IsActive,
    int AccountId = 0);

public record ItemVariantDto(int Id, string ColorName, string? SizeRange, bool IsActive);

public record ItemDto(
    int Id,
    string Code,
    string Name,
    string? GenericName,
    string? Description,
    int? CategoryId,
    int? SubCategoryId,
    int? ManufacturerId,
    int? UnitOfMeasureId,
    string? SizeRange,
    int? UnitsPerCarton,
    decimal DefaultCostPrice,
    decimal DefaultSellingPrice,
    bool IsDiscontinued,
    List<ItemVariantDto> Variants);

public record CompanySettingsDto(
    string CompanyName,
    string? Address,
    string? PanNo,
    string? VatNo,
    decimal DefaultVatPercent,
    string? ContactDetails,
    string InventoryMode,
    int? CurrentGodownId,
    string CreditLimitPolicy);

public record UserDto(
    int Id, string UserName, string? FullName, string? Email, bool IsActive, string[] Roles);

public record CreateUserRequest(
    string UserName, string? FullName, string? Email, string Password, string Role);

public record ResetPasswordRequest(string NewPassword);
