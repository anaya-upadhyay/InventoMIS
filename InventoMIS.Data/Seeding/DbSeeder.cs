using InventoMIS.Core.Accounting;
using InventoMIS.Core.Calendar;
using InventoMIS.Core.Common;
using InventoMIS.Core.Setups;
using InventoMIS.Data.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace InventoMIS.Data.Seeding;

/// <summary>
/// Idempotent startup seeding: roles, default admin, Nepali calendar, system chart of accounts,
/// base units, company settings, and the current fiscal book. Mirrors the legacy seed data
/// documented in legacy-analysis §2.2 with the system-account deviation D-3/A-12.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(
        AppDbContext db,
        UserManager<AppUser> userManager,
        RoleManager<AppRole> roleManager,
        IConfiguration configuration,
        ILogger logger)
    {
        foreach (var role in AppRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new AppRole(role));
        }

        if (await userManager.FindByNameAsync("admin") is null)
        {
            var admin = new AppUser
            {
                UserName = "admin",
                Email = configuration["Seed:AdminEmail"] ?? "admin@inventomis.local",
                FullName = "Administrator",
                EmailConfirmed = true,
                // Seeded with a well-known default password — force a change at first login.
                MustChangePassword = true,
            };
            var password = configuration["Seed:AdminPassword"] ?? "Admin@123";
            var result = await userManager.CreateAsync(admin, password);
            if (!result.Succeeded)
                throw new InvalidOperationException(
                    "Failed to create default admin user: " +
                    string.Join("; ", result.Errors.Select(e => e.Description)));
            await userManager.AddToRoleAsync(admin, AppRoles.Admin);
            logger.LogInformation("Seeded default admin user (username 'admin').");
        }

        if (!await db.NepaliCalendarYears.AnyAsync())
        {
            db.NepaliCalendarYears.AddRange(NepaliCalendarSeedData.GetYears());
            await db.SaveChangesAsync();
        }

        await SeedAccountsAsync(db);
        await SeedLookupsAsync(db);
        await SeedCompanyAndBookAsync(db);
    }

    /// <summary>System chart of accounts; legacy accategory/acsubcategory seed, restructured per D-3.</summary>
    private static async Task SeedAccountsAsync(AppDbContext db)
    {
        if (await db.Accounts.AnyAsync())
            return;

        var now = DateTime.UtcNow;
        Account New(string code, string name, AccountType type, Account? parent,
            bool postable = false, string? systemKey = null) => new()
        {
            Code = code,
            Name = name,
            AccountType = type,
            Parent = parent,
            IsPostable = postable,
            SystemKey = systemKey,
            CreatedAtUtc = now,
            CreatedByUserId = 1,
        };

        var assets = New("1", "Assets", AccountType.Assets, null);
        var currentAssets = New("1.1", "Current Assets", AccountType.Assets, assets);
        var cashAndBank = New("1.1.1", "Cash & Bank", AccountType.Assets, currentAssets);
        var cash = New("1.1.1.1", "Cash In Hand", AccountType.Assets, cashAndBank,
            postable: true, systemKey: SystemAccounts.CashInHand);
        var banks = New("1.1.1.2", "Banks", AccountType.Assets, cashAndBank,
            systemKey: SystemAccounts.BanksParent);
        var inventoryGoods = New("1.1.3", "Goods / Inventory", AccountType.Assets, currentAssets,
            postable: true);
        var debtors = New("1.1.7", "Debtors (Customers)", AccountType.Assets, currentAssets,
            systemKey: SystemAccounts.DebtorsParent);
        var employees = New("1.1.8", "Employee Advances", AccountType.Assets, currentAssets,
            systemKey: SystemAccounts.EmployeesParent);
        var fixedAssets = New("1.2", "Fixed Assets", AccountType.Assets, assets);

        var liabilities = New("2", "Liabilities", AccountType.Liabilities, null);
        var currentLiabilities = New("2.1", "Current Liabilities", AccountType.Liabilities, liabilities);
        var creditors = New("2.1.1", "Creditors (Suppliers)", AccountType.Liabilities, currentLiabilities,
            systemKey: SystemAccounts.CreditorsParent);
        var longTerm = New("2.2", "Long-term Liabilities", AccountType.Liabilities, liabilities);

        var income = New("3", "Income", AccountType.Income, null);
        var sales = New("3.1", "Sales", AccountType.Income, income,
            postable: true, systemKey: SystemAccounts.Sales);
        var salesReturns = New("3.2", "Sales Returns", AccountType.Income, income,
            postable: true, systemKey: SystemAccounts.SalesReturns);

        var expenses = New("4", "Expenses", AccountType.Expenses, null);
        var purchases = New("4.1", "Purchases", AccountType.Expenses, expenses,
            postable: true, systemKey: SystemAccounts.Purchases);
        var adminExpenses = New("4.2", "Administrative Expenses", AccountType.Expenses, expenses);
        var misc = New("4.3", "Miscellaneous", AccountType.Expenses, expenses, postable: true);
        var damage = New("4.4", "Inventory Damage / Write-off", AccountType.Expenses, expenses,
            postable: true, systemKey: SystemAccounts.InventoryDamage);

        var equity = New("5", "Equity", AccountType.Equity, null);
        var retained = New("5.1", "Retained Earnings", AccountType.Equity, equity,
            postable: true, systemKey: SystemAccounts.RetainedEarnings);
        var openingEquity = New("5.2", "Opening Balance Equity", AccountType.Equity, equity,
            postable: true, systemKey: SystemAccounts.OpeningBalanceEquity);

        db.Accounts.AddRange(assets, currentAssets, cashAndBank, cash, banks, inventoryGoods,
            debtors, employees, fixedAssets, liabilities, currentLiabilities, creditors, longTerm,
            income, sales, salesReturns, expenses, purchases, adminExpenses, misc, damage,
            equity, retained, openingEquity);
        await db.SaveChangesAsync();
    }

    private static async Task SeedLookupsAsync(AppDbContext db)
    {
        if (!await db.UnitsOfMeasure.AnyAsync())
        {
            db.UnitsOfMeasure.AddRange(
                new UnitOfMeasure { Name = "Pieces" },
                new UnitOfMeasure { Name = "Pairs" },
                new UnitOfMeasure { Name = "Cartons" },
                new UnitOfMeasure { Name = "Dozen" },
                new UnitOfMeasure { Name = "Sets" });
            await db.SaveChangesAsync();
        }

        if (!await db.Godowns.AnyAsync())
        {
            db.Godowns.Add(new Godown { Name = "Main Store", Place = "Head Office" });
            await db.SaveChangesAsync();
        }
    }

    private static async Task SeedCompanyAndBookAsync(AppDbContext db)
    {
        if (!await db.CompanySettings.AnyAsync())
        {
            var mainGodown = await db.Godowns.OrderBy(g => g.Id).FirstAsync();
            db.CompanySettings.Add(new CompanySettings
            {
                CompanyName = "InventoMIS",
                DefaultVatPercent = 13m, // Nepal VAT; legacy companyinfo.VATPer
                InventoryMode = InventoryMode.General,
                CurrentGodownId = mainGodown.Id,
            });
            await db.SaveChangesAsync();
        }

        if (!await db.FiscalBooks.AnyAsync())
        {
            // Nepali fiscal year runs Shrawan 1 (month 4) to Ashadh end (month 3).
            var converter = new NepaliCalendarConverter(await db.NepaliCalendarYears.ToListAsync());
            var todayBs = converter.ToNepali(DateTime.Today);
            var fyStartYear = todayBs.Month >= 4 ? todayBs.Year : todayBs.Year - 1;
            var start = converter.ToAd(new NepaliDate(fyStartYear, 4, 1));
            var end = converter.ToAd(new NepaliDate(fyStartYear + 1, 4, 1)).AddDays(-1);
            var label = $"{fyStartYear}/{(fyStartYear + 1) % 100:00}";

            db.FiscalBooks.Add(new FiscalBook
            {
                Name = $"FY {label}",
                FiscalYearLabel = label,
                StartDate = start,
                EndDate = end,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = 1,
            });
            await db.SaveChangesAsync();
        }
    }
}
