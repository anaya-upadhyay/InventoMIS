using FluentValidation;
using InventoMIS.Api.Infrastructure;
using InventoMIS.Core.Accounting;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Setups;
using InventoMIS.Data;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Api.Endpoints;

/// <summary>
/// Customers, suppliers, employees. Creating a party also creates its ledger account under the
/// matching system parent, in one transaction (legacy behavior §4.11, done safely). Parties are
/// deactivated, never deleted — they may be referenced by postings.
/// </summary>
public static class PartyEndpoints
{
    public static void MapPartyEndpoints(this IEndpointRouteBuilder app)
    {
        MapCustomers(app.MapGroup("/api/setups/customers"));
        MapSuppliers(app.MapGroup("/api/setups/suppliers"));
        MapEmployees(app.MapGroup("/api/setups/employees"));
    }

    private static void MapCustomers(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db, string? search, bool includeInactive = false) =>
        {
            var query = db.Customers.AsNoTracking();
            if (!includeInactive)
                query = query.Where(c => c.IsActive);
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(c => c.CompanyName.Contains(search)
                    || (c.District != null && c.District.Contains(search)));
            var customers = await query.OrderBy(c => c.CompanyName).ToListAsync();
            return customers.Select(ToDto).ToList();
        });

        group.MapGet("/{id:int}", async (int id, AppDbContext db) =>
            await db.Customers.FindAsync(id) is { } c ? Results.Ok(ToDto(c)) : Results.NotFound());

        group.MapPost("/", async (
            CustomerDto dto, AppDbContext db, PartyAccountService accounts,
            IValidator<CustomerDto> validator, HttpContext http) =>
        {
            if (await validator.CheckAsync(dto) is { } invalid)
                return invalid;

            var userId = http.User.GetUserId();
            await using var tx = await db.Database.BeginTransactionAsync();
            var account = await accounts.CreateUnderAsync(
                SystemAccounts.DebtorsParent, dto.CompanyName.Trim(), userId);
            var entity = new Customer
            {
                CompanyName = dto.CompanyName.Trim(),
                AccountId = account.Id,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = userId,
                IsActive = true,
            };
            Apply(entity, dto);
            db.Customers.Add(entity);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/api/setups/customers/{entity.Id}", ToDto(entity));
        });

        group.MapPut("/{id:int}", async (
            int id, CustomerDto dto, AppDbContext db,
            IValidator<CustomerDto> validator, HttpContext http) =>
        {
            if (await validator.CheckAsync(dto) is { } invalid)
                return invalid;
            var entity = await db.Customers.FindAsync(id);
            if (entity is null)
                return Results.NotFound();

            entity.CompanyName = dto.CompanyName.Trim();
            entity.IsActive = dto.IsActive;
            Apply(entity, dto);
            entity.ModifiedAtUtc = DateTime.UtcNow;
            entity.ModifiedByUserId = http.User.GetUserId();

            // Keep the ledger account name in sync with the customer name.
            var account = await db.Accounts.FindAsync(entity.AccountId);
            if (account is not null)
                account.Name = entity.CompanyName;

            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        static void Apply(Customer entity, CustomerDto dto)
        {
            entity.FirstName = dto.FirstName;
            entity.LastName = dto.LastName;
            entity.Contact1 = dto.Contact1;
            entity.Contact2 = dto.Contact2;
            entity.Address = dto.Address;
            entity.District = dto.District;
            entity.Email = dto.Email;
            entity.PanNo = dto.PanNo;
            entity.VatNo = dto.VatNo;
            entity.CategoryId = dto.CategoryId;
            entity.RankId = dto.RankId;
            entity.CreditLimit = dto.CreditLimit;
        }

        static CustomerDto ToDto(Customer c) => new(
            c.Id, c.CompanyName, c.FirstName, c.LastName, c.Contact1, c.Contact2, c.Address,
            c.District, c.Email, c.PanNo, c.VatNo, c.CategoryId, c.RankId, c.CreditLimit,
            c.IsActive, c.AccountId);
    }

    private static void MapSuppliers(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db, string? search, bool includeInactive = false) =>
        {
            var query = db.Suppliers.AsNoTracking();
            if (!includeInactive)
                query = query.Where(s => s.IsActive);
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(s => s.CompanyName.Contains(search));
            var suppliers = await query.OrderBy(s => s.CompanyName).ToListAsync();
            return suppliers.Select(ToDto).ToList();
        });

        group.MapGet("/{id:int}", async (int id, AppDbContext db) =>
            await db.Suppliers.FindAsync(id) is { } s ? Results.Ok(ToDto(s)) : Results.NotFound());

        group.MapPost("/", async (
            SupplierDto dto, AppDbContext db, PartyAccountService accounts,
            IValidator<SupplierDto> validator, HttpContext http) =>
        {
            if (await validator.CheckAsync(dto) is { } invalid)
                return invalid;

            var userId = http.User.GetUserId();
            await using var tx = await db.Database.BeginTransactionAsync();
            var account = await accounts.CreateUnderAsync(
                SystemAccounts.CreditorsParent, dto.CompanyName.Trim(), userId);
            var entity = new Supplier
            {
                CompanyName = dto.CompanyName.Trim(),
                AccountId = account.Id,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = userId,
                IsActive = true,
            };
            Apply(entity, dto);
            db.Suppliers.Add(entity);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/api/setups/suppliers/{entity.Id}", ToDto(entity));
        });

        group.MapPut("/{id:int}", async (
            int id, SupplierDto dto, AppDbContext db,
            IValidator<SupplierDto> validator, HttpContext http) =>
        {
            if (await validator.CheckAsync(dto) is { } invalid)
                return invalid;
            var entity = await db.Suppliers.FindAsync(id);
            if (entity is null)
                return Results.NotFound();

            entity.CompanyName = dto.CompanyName.Trim();
            entity.IsActive = dto.IsActive;
            Apply(entity, dto);
            entity.ModifiedAtUtc = DateTime.UtcNow;
            entity.ModifiedByUserId = http.User.GetUserId();

            var account = await db.Accounts.FindAsync(entity.AccountId);
            if (account is not null)
                account.Name = entity.CompanyName;

            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        static void Apply(Supplier entity, SupplierDto dto)
        {
            entity.FirstName = dto.FirstName;
            entity.LastName = dto.LastName;
            entity.JobTitle = dto.JobTitle;
            entity.BusinessPhone = dto.BusinessPhone;
            entity.Mobile = dto.Mobile;
            entity.Street = dto.Street;
            entity.City = dto.City;
            entity.Country = dto.Country;
            entity.Email = dto.Email;
            entity.Notes = dto.Notes;
        }

        static SupplierDto ToDto(Supplier s) => new(
            s.Id, s.CompanyName, s.FirstName, s.LastName, s.JobTitle, s.BusinessPhone, s.Mobile,
            s.Street, s.City, s.Country, s.Email, s.Notes, s.IsActive, s.AccountId);
    }

    private static void MapEmployees(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db, bool includeInactive = false) =>
        {
            var query = db.Employees.AsNoTracking();
            if (!includeInactive)
                query = query.Where(e => e.IsActive);
            var employees = await query.OrderBy(e => e.FirstName).ToListAsync();
            return employees.Select(ToDto).ToList();
        });

        group.MapPost("/", async (
            EmployeeDto dto, AppDbContext db, PartyAccountService accounts, HttpContext http) =>
        {
            if (string.IsNullOrWhiteSpace(dto.FirstName))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["FirstName"] = ["First name is required."] });

            var userId = http.User.GetUserId();
            var fullName = string.IsNullOrWhiteSpace(dto.LastName)
                ? dto.FirstName.Trim()
                : $"{dto.FirstName.Trim()} {dto.LastName!.Trim()}";
            await using var tx = await db.Database.BeginTransactionAsync();
            var account = await accounts.CreateUnderAsync(
                SystemAccounts.EmployeesParent, fullName, userId);
            var entity = new Employee
            {
                FirstName = dto.FirstName.Trim(),
                LastName = dto.LastName,
                Contact1 = dto.Contact1,
                Contact2 = dto.Contact2,
                Address = dto.Address,
                Email = dto.Email,
                AccountId = account.Id,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = userId,
                IsActive = true,
            };
            db.Employees.Add(entity);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/api/setups/employees/{entity.Id}", ToDto(entity));
        });

        group.MapPut("/{id:int}", async (int id, EmployeeDto dto, AppDbContext db, HttpContext http) =>
        {
            var entity = await db.Employees.FindAsync(id);
            if (entity is null)
                return Results.NotFound();
            entity.FirstName = dto.FirstName.Trim();
            entity.LastName = dto.LastName;
            entity.Contact1 = dto.Contact1;
            entity.Contact2 = dto.Contact2;
            entity.Address = dto.Address;
            entity.Email = dto.Email;
            entity.IsActive = dto.IsActive;
            entity.ModifiedAtUtc = DateTime.UtcNow;
            entity.ModifiedByUserId = http.User.GetUserId();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        static EmployeeDto ToDto(Employee e) => new(
            e.Id, e.FirstName, e.LastName, e.Contact1, e.Contact2, e.Address, e.Email,
            e.IsActive, e.AccountId);
    }
}
