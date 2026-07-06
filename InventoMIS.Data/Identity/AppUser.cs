using Microsoft.AspNetCore.Identity;

namespace InventoMIS.Data.Identity;

/// <summary>
/// Application user. Replaces legacy users table (plaintext varchar(10) passwords, L-2) with
/// ASP.NET Core Identity hashing. Int keys keep parity with legacy integer user ids.
/// </summary>
public class AppUser : IdentityUser<int>
{
    public string? FullName { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Forces a password change at next login. Set for migrated legacy users (shared default
    /// password), freshly seeded admins, and after an admin password reset.
    /// </summary>
    public bool MustChangePassword { get; set; }
}

/// <summary>Roles replace the legacy authentication table (Administrator/SalesMan/Guest).</summary>
public class AppRole : IdentityRole<int>
{
    public AppRole()
    {
    }

    public AppRole(string name) : base(name)
    {
    }
}

/// <summary>Well-known role names, seeded at startup and enforced via policies (fixes L-3).</summary>
public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Salesman = "Salesman";

    public static readonly string[] All = [Admin, Salesman];
}
