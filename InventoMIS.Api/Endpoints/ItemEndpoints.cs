using FluentValidation;
using InventoMIS.Api.Infrastructure;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Inventory;
using InventoMIS.Data;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Api.Endpoints;

/// <summary>
/// Items with per-color/size variants (unified legacy general/shoe model, D-2).
/// Variants referenced by stock are deactivated, not removed.
/// </summary>
public static class ItemEndpoints
{
    public static void MapItemEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/setups/items");

        group.MapGet("/", async (AppDbContext db, string? search, bool includeDiscontinued = false) =>
        {
            var query = db.Items.Include(i => i.Variants).AsNoTracking();
            if (!includeDiscontinued)
                query = query.Where(i => !i.IsDiscontinued);
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(i => i.Code.Contains(search) || i.Name.Contains(search));
            var items = await query.OrderBy(i => i.Code).ToListAsync();
            return items.Select(ToDto).ToList();
        });

        group.MapGet("/{id:int}", async (int id, AppDbContext db) =>
            await db.Items.Include(i => i.Variants).FirstOrDefaultAsync(i => i.Id == id)
                is { } item ? Results.Ok(ToDto(item)) : Results.NotFound());

        group.MapPost("/", async (
            ItemDto dto, AppDbContext db, IValidator<ItemDto> validator, HttpContext http) =>
        {
            if (await validator.CheckAsync(dto) is { } invalid)
                return invalid;
            if (await db.Items.AnyAsync(i => i.Code == dto.Code.Trim()))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Code"] = [$"Item code '{dto.Code}' already exists."] });

            var entity = new Item
            {
                Code = dto.Code.Trim(),
                Name = dto.Name.Trim(),
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = http.User.GetUserId(),
            };
            Apply(entity, dto);
            entity.Variants.AddRange(dto.Variants.Select(v => new ItemVariant
            {
                ColorName = v.ColorName.Trim(),
                SizeRange = v.SizeRange,
                IsActive = true,
            }));
            db.Items.Add(entity);
            await db.SaveChangesAsync();
            return Results.Created($"/api/setups/items/{entity.Id}", ToDto(entity));
        });

        group.MapPut("/{id:int}", async (
            int id, ItemDto dto, AppDbContext db, IValidator<ItemDto> validator, HttpContext http) =>
        {
            if (await validator.CheckAsync(dto) is { } invalid)
                return invalid;
            var entity = await db.Items.Include(i => i.Variants)
                .FirstOrDefaultAsync(i => i.Id == id);
            if (entity is null)
                return Results.NotFound();
            if (await db.Items.AnyAsync(i => i.Code == dto.Code.Trim() && i.Id != id))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Code"] = [$"Item code '{dto.Code}' already exists."] });

            entity.Code = dto.Code.Trim();
            entity.Name = dto.Name.Trim();
            Apply(entity, dto);
            entity.ModifiedAtUtc = DateTime.UtcNow;
            entity.ModifiedByUserId = http.User.GetUserId();

            // Reconcile variants: update matching ids, add new, deactivate missing (stock may
            // reference them — never hard-delete a variant that has movements).
            var incomingIds = dto.Variants.Where(v => v.Id > 0).Select(v => v.Id).ToHashSet();
            foreach (var existing in entity.Variants)
            {
                var incoming = dto.Variants.FirstOrDefault(v => v.Id == existing.Id);
                if (incoming is null)
                {
                    var hasStock = await db.StockTransactions.AnyAsync(t => t.ItemVariantId == existing.Id);
                    if (hasStock)
                        existing.IsActive = false;
                    else
                        db.ItemVariants.Remove(existing);
                }
                else
                {
                    existing.ColorName = incoming.ColorName.Trim();
                    existing.SizeRange = incoming.SizeRange;
                    existing.IsActive = incoming.IsActive;
                }
            }
            entity.Variants.AddRange(dto.Variants
                .Where(v => v.Id == 0)
                .Select(v => new ItemVariant
                {
                    ColorName = v.ColorName.Trim(),
                    SizeRange = v.SizeRange,
                    IsActive = true,
                }));

            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        static void Apply(Item entity, ItemDto dto)
        {
            entity.GenericName = dto.GenericName;
            entity.Description = dto.Description;
            entity.CategoryId = dto.CategoryId;
            entity.SubCategoryId = dto.SubCategoryId;
            entity.ManufacturerId = dto.ManufacturerId;
            entity.UnitOfMeasureId = dto.UnitOfMeasureId;
            entity.SizeRange = dto.SizeRange;
            entity.UnitsPerCarton = dto.UnitsPerCarton;
            entity.DefaultCostPrice = dto.DefaultCostPrice;
            entity.DefaultSellingPrice = dto.DefaultSellingPrice;
            entity.IsDiscontinued = dto.IsDiscontinued;
        }

        static ItemDto ToDto(Item i) => new(
            i.Id, i.Code, i.Name, i.GenericName, i.Description, i.CategoryId, i.SubCategoryId,
            i.ManufacturerId, i.UnitOfMeasureId, i.SizeRange, i.UnitsPerCarton,
            i.DefaultCostPrice, i.DefaultSellingPrice, i.IsDiscontinued,
            i.Variants.Select(v => new ItemVariantDto(v.Id, v.ColorName, v.SizeRange, v.IsActive))
                .ToList());
    }
}
