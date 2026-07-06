using InventoMIS.Api.Infrastructure;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Setups;
using InventoMIS.Data;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Api.Endpoints;

/// <summary>
/// CRUD for the simple master-data lookups (legacy Views\Setups single-field forms).
/// Deletion is refused with 409 when the row is referenced (FKs are Restrict by design).
/// </summary>
public static class LookupEndpoints
{
    public static void MapLookupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/setups");

        MapNameLookup<Category>(group, "categories",
            db => db.Categories, c => new Category { Name = "" });
        MapNameLookup<UnitOfMeasure>(group, "units",
            db => db.UnitsOfMeasure, c => new UnitOfMeasure { Name = "" });
        MapNameLookup<Color>(group, "colors",
            db => db.Colors, c => new Color { Name = "" });

        MapSubCategories(group);
        MapGodowns(group);
        MapManufacturers(group);
        MapDescribedLookups(group);
        MapBanks(group);
    }

    private static void MapNameLookup<TEntity>(
        RouteGroupBuilder group,
        string route,
        Func<AppDbContext, DbSet<TEntity>> set,
        Func<string, TEntity> factory)
        where TEntity : InventoMIS.Core.Common.Entity
    {
        // All three lookup entities expose a required Name property.
        var nameProp = typeof(TEntity).GetProperty("Name")!;

        group.MapGet($"/{route}", async (AppDbContext db) =>
            await set(db).OrderBy(e => EF.Property<string>(e, "Name"))
                .Select(e => new LookupDto(e.Id, EF.Property<string>(e, "Name")))
                .ToListAsync());

        group.MapPost($"/{route}", async (LookupDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name) || dto.Name.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Name"] = ["Name is required (max 100 chars)."] });
            var entity = factory(dto.Name);
            nameProp.SetValue(entity, dto.Name.Trim());
            set(db).Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/{route}/{entity.Id}", new LookupDto(entity.Id, dto.Name.Trim()));
        });

        group.MapPut($"/{route}/{{id:int}}", async (int id, LookupDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name) || dto.Name.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Name"] = ["Name is required (max 100 chars)."] });
            var entity = await set(db).FindAsync(id);
            if (entity is null)
                return Results.NotFound();
            nameProp.SetValue(entity, dto.Name.Trim());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        group.MapDelete($"/{route}/{{id:int}}", async (int id, AppDbContext db) =>
        {
            var entity = await set(db).FindAsync(id);
            if (entity is null)
                return Results.NotFound();
            set(db).Remove(entity);
            try
            {
                await db.SaveChangesAsync();
                return Results.NoContent();
            }
            catch (DbUpdateException)
            {
                return Results.Conflict(new { detail = "This record is in use and cannot be deleted." });
            }
        });
    }

    private static void MapSubCategories(RouteGroupBuilder group)
    {
        group.MapGet("/subcategories", async (AppDbContext db, int? categoryId) =>
        {
            var query = db.SubCategories.Include(s => s.Category).AsQueryable();
            if (categoryId is not null)
                query = query.Where(s => s.CategoryId == categoryId);
            return await query.OrderBy(s => s.Name)
                .Select(s => new SubCategoryDto(s.Id, s.Name, s.CategoryId, s.Category!.Name))
                .ToListAsync();
        });

        group.MapPost("/subcategories", async (SubCategoryDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Name"] = ["Name is required."] });
            if (!await db.Categories.AnyAsync(c => c.Id == dto.CategoryId))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["CategoryId"] = ["Category does not exist."] });
            var entity = new SubCategory { Name = dto.Name.Trim(), CategoryId = dto.CategoryId };
            db.SubCategories.Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/subcategories/{entity.Id}",
                dto with { Id = entity.Id });
        });

        group.MapPut("/subcategories/{id:int}", async (int id, SubCategoryDto dto, AppDbContext db) =>
        {
            var entity = await db.SubCategories.FindAsync(id);
            if (entity is null)
                return Results.NotFound();
            entity.Name = dto.Name.Trim();
            entity.CategoryId = dto.CategoryId;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        group.MapDelete("/subcategories/{id:int}", (int id, AppDbContext db) =>
            DeleteByIdAsync(db, db.SubCategories, id));
    }

    private static void MapGodowns(RouteGroupBuilder group)
    {
        group.MapGet("/godowns", async (AppDbContext db) =>
            await db.Godowns.OrderBy(g => g.Name)
                .Select(g => new GodownDto(g.Id, g.Name, g.Place, g.IsActive))
                .ToListAsync());

        group.MapPost("/godowns", async (GodownDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Name"] = ["Name is required."] });
            var entity = new Godown { Name = dto.Name.Trim(), Place = dto.Place, IsActive = true };
            db.Godowns.Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/godowns/{entity.Id}", dto with { Id = entity.Id });
        });

        group.MapPut("/godowns/{id:int}", async (int id, GodownDto dto, AppDbContext db) =>
        {
            var entity = await db.Godowns.FindAsync(id);
            if (entity is null)
                return Results.NotFound();
            entity.Name = dto.Name.Trim();
            entity.Place = dto.Place;
            entity.IsActive = dto.IsActive;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    private static void MapManufacturers(RouteGroupBuilder group)
    {
        group.MapGet("/manufacturers", async (AppDbContext db) =>
            await db.Manufacturers.OrderBy(m => m.Name)
                .Select(m => new ManufacturerDto(
                    m.Id, m.Name, m.Phone, m.Street, m.City, m.Country, m.Email))
                .ToListAsync());

        group.MapPost("/manufacturers", async (ManufacturerDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Name"] = ["Name is required."] });
            var entity = new Manufacturer
            {
                Name = dto.Name.Trim(),
                Phone = dto.Phone,
                Street = dto.Street,
                City = dto.City,
                Country = dto.Country,
                Email = dto.Email,
            };
            db.Manufacturers.Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/manufacturers/{entity.Id}", dto with { Id = entity.Id });
        });

        group.MapPut("/manufacturers/{id:int}", async (int id, ManufacturerDto dto, AppDbContext db) =>
        {
            var entity = await db.Manufacturers.FindAsync(id);
            if (entity is null)
                return Results.NotFound();
            entity.Name = dto.Name.Trim();
            entity.Phone = dto.Phone;
            entity.Street = dto.Street;
            entity.City = dto.City;
            entity.Country = dto.Country;
            entity.Email = dto.Email;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        group.MapDelete("/manufacturers/{id:int}", (int id, AppDbContext db) =>
            DeleteByIdAsync(db, db.Manufacturers, id));
    }

    private static void MapDescribedLookups(RouteGroupBuilder group)
    {
        group.MapGet("/customer-categories", async (AppDbContext db) =>
            await db.CustomerCategories.OrderBy(c => c.Name)
                .Select(c => new CustomerCategoryDto(c.Id, c.Name, c.Description))
                .ToListAsync());

        group.MapPost("/customer-categories", async (CustomerCategoryDto dto, AppDbContext db) =>
        {
            var entity = new CustomerCategory { Name = dto.Name.Trim(), Description = dto.Description };
            db.CustomerCategories.Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/customer-categories/{entity.Id}", dto with { Id = entity.Id });
        });

        group.MapGet("/customer-ranks", async (AppDbContext db) =>
            await db.CustomerRanks.OrderBy(c => c.Name)
                .Select(c => new CustomerRankDto(c.Id, c.Name, c.Description))
                .ToListAsync());

        group.MapPost("/customer-ranks", async (CustomerRankDto dto, AppDbContext db) =>
        {
            var entity = new CustomerRank { Name = dto.Name.Trim(), Description = dto.Description };
            db.CustomerRanks.Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/customer-ranks/{entity.Id}", dto with { Id = entity.Id });
        });
    }

    private static void MapBanks(RouteGroupBuilder group)
    {
        group.MapGet("/banks", async (AppDbContext db) =>
            await db.Banks.OrderBy(b => b.Name)
                .Select(b => new BankDto(b.Id, b.Name))
                .ToListAsync());

        // Legacy created an acheads row per bank (§4.11); same here, transactionally.
        group.MapPost("/banks", async (
            BankDto dto, AppDbContext db, PartyAccountService accounts, HttpContext http) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Name"] = ["Name is required."] });

            await using var tx = await db.Database.BeginTransactionAsync();
            var account = await accounts.CreateUnderAsync(
                InventoMIS.Core.Accounting.SystemAccounts.BanksParent,
                dto.Name.Trim(), http.User.GetUserId());
            var entity = new Bank { Name = dto.Name.Trim(), AccountId = account.Id };
            db.Banks.Add(entity);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/api/setups/banks/{entity.Id}", dto with { Id = entity.Id });
        });

        group.MapGet("/bank-accounts", async (AppDbContext db) =>
            await db.BankAccounts.Include(a => a.Bank).OrderBy(a => a.HolderName)
                .Select(a => new BankAccountDto(a.Id, a.BankId, a.HolderName, a.AccountNumber, a.Bank!.Name))
                .ToListAsync());

        group.MapPost("/bank-accounts", async (BankAccountDto dto, AppDbContext db) =>
        {
            if (!await db.Banks.AnyAsync(b => b.Id == dto.BankId))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["BankId"] = ["Bank does not exist."] });
            var entity = new BankAccount
            {
                BankId = dto.BankId,
                HolderName = dto.HolderName.Trim(),
                AccountNumber = dto.AccountNumber.Trim(),
            };
            db.BankAccounts.Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/bank-accounts/{entity.Id}", dto with { Id = entity.Id });
        });
    }

    private static async Task<IResult> DeleteByIdAsync<TEntity>(
        AppDbContext db, DbSet<TEntity> set, int id) where TEntity : class
    {
        var entity = await set.FindAsync(id);
        if (entity is null)
            return Results.NotFound();
        set.Remove(entity);
        try
        {
            await db.SaveChangesAsync();
            return Results.NoContent();
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { detail = "This record is in use and cannot be deleted." });
        }
    }
}
