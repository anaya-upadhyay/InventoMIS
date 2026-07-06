using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Data;
using InventoMIS.Data.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Api.Endpoints;

/// <summary>
/// Company settings (legacy Options.cs / companyinfo) and user management (legacy
/// UserManagement.cs) — Admin-only, unlike legacy where role gating was never enforced (L-3).
/// </summary>
public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var company = app.MapGroup("/api/admin/company").RequireAuthorization("AdminOnly");

        company.MapGet("/", async (AppDbContext db) =>
        {
            var s = await db.CompanySettings.AsNoTracking().FirstAsync();
            return new CompanySettingsDto(
                s.CompanyName, s.Address, s.PanNo, s.VatNo, s.DefaultVatPercent,
                s.ContactDetails, s.InventoryMode.ToString(), s.CurrentGodownId,
                s.CreditLimitPolicy.ToString());
        });

        company.MapPut("/", async (CompanySettingsDto dto, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(dto.CompanyName))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["CompanyName"] = ["Company name is required."] });
            if (!Enum.TryParse<InventoryMode>(dto.InventoryMode, out var mode))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["InventoryMode"] = ["Must be General or Shoe."] });
            if (!Enum.TryParse<CreditLimitPolicy>(dto.CreditLimitPolicy, out var policy))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["CreditLimitPolicy"] = ["Must be Ignore, Warn or Block."] });

            var s = await db.CompanySettings.FirstAsync();
            s.CompanyName = dto.CompanyName.Trim();
            s.Address = dto.Address;
            s.PanNo = dto.PanNo;
            s.VatNo = dto.VatNo;
            s.DefaultVatPercent = dto.DefaultVatPercent;
            s.ContactDetails = dto.ContactDetails;
            s.InventoryMode = mode;
            s.CurrentGodownId = dto.CurrentGodownId;
            s.CreditLimitPolicy = policy;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        var users = app.MapGroup("/api/admin/users").RequireAuthorization("AdminOnly");

        users.MapGet("/", async (UserManager<AppUser> userManager) =>
        {
            var list = new List<UserDto>();
            foreach (var user in await userManager.Users.AsNoTracking().ToListAsync())
            {
                var roles = await userManager.GetRolesAsync(user);
                list.Add(new UserDto(
                    user.Id, user.UserName!, user.FullName, user.Email, user.IsActive,
                    roles.ToArray()));
            }
            return list;
        });

        users.MapPost("/", async (CreateUserRequest request, UserManager<AppUser> userManager) =>
        {
            if (!AppRoles.All.Contains(request.Role))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Role"] = [$"Role must be one of: {string.Join(", ", AppRoles.All)}."] });

            var user = new AppUser
            {
                UserName = request.UserName,
                FullName = request.FullName,
                Email = request.Email,
                EmailConfirmed = true,
                // The admin chose this password — the user must set their own at first login.
                MustChangePassword = true,
            };
            var result = await userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Password"] = result.Errors.Select(e => e.Description).ToArray() });

            await userManager.AddToRoleAsync(user, request.Role);
            return Results.Created($"/api/admin/users/{user.Id}", new UserDto(
                user.Id, user.UserName!, user.FullName, user.Email, user.IsActive, [request.Role]));
        });

        users.MapPost("/{id:int}/reset-password", async (
            int id, ResetPasswordRequest request, UserManager<AppUser> userManager) =>
        {
            var user = await userManager.FindByIdAsync(id.ToString());
            if (user is null)
                return Results.NotFound();
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var result = await userManager.ResetPasswordAsync(user, token, request.NewPassword);
            if (!result.Succeeded)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["NewPassword"] = result.Errors.Select(e => e.Description).ToArray() });

            // The admin knows this password now — the user must pick their own at next login.
            user.MustChangePassword = true;
            await userManager.UpdateAsync(user);
            return Results.NoContent();
        });

        users.MapPost("/{id:int}/toggle-active", async (
            int id, UserManager<AppUser> userManager, HttpContext http) =>
        {
            var user = await userManager.FindByIdAsync(id.ToString());
            if (user is null)
                return Results.NotFound();
            if (user.Id == Infrastructure.EndpointHelpers.GetUserId(http.User))
                return Results.Conflict(new { detail = "You cannot deactivate your own account." });
            user.IsActive = !user.IsActive;
            await userManager.UpdateAsync(user);
            return Results.NoContent();
        });
    }
}
