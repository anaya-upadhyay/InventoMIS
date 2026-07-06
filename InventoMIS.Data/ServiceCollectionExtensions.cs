using InventoMIS.Data.Identity;
using InventoMIS.Data.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace InventoMIS.Data;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite DbContext. Both hosts (Api and Web) must open the same database
    /// file, so the path is derived from "Data:Directory" (relative to the host's content
    /// root, default "../data") unless an explicit "ConnectionStrings:Default" is configured.
    /// No absolute paths are hardcoded.
    /// </summary>
    public static IServiceCollection AddInventoMisData(
        this IServiceCollection services, IConfiguration configuration, string contentRootPath)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrEmpty(connectionString))
        {
            var dataDirectory = Path.GetFullPath(
                Path.Combine(contentRootPath, configuration["Data:Directory"] ?? "../data"));
            Directory.CreateDirectory(dataDirectory);
            connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(dataDirectory, "inventomis.db"),
            }.ToString();
        }

        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));
        services.AddInventoMisDomainServices();
        return services;
    }

    /// <summary>Domain/application services shared by both hosts and by tests.</summary>
    public static IServiceCollection AddInventoMisDomainServices(this IServiceCollection services)
    {
        services.AddScoped<Services.DocumentNumberService>();
        services.AddScoped<Services.StockService>();
        services.AddScoped<Services.PartyAccountService>();
        services.AddScoped<Services.JournalPostingService>();
        services.AddScoped<Services.FiscalBookResolver>();
        services.AddScoped<Services.PaymentService>();
        services.AddScoped<Services.PurchaseService>();
        services.AddScoped<Services.SalesService>();
        services.AddScoped<Services.SalesReturnService>();
        services.AddScoped<Services.GodownTransferService>();
        services.AddScoped<Services.StockIssueService>();
        services.AddScoped<Services.OpeningStockService>();
        services.AddScoped<Services.PurchaseOrderService>();
        services.AddScoped<Services.ReportService>();
        services.AddScoped<Services.NepaliDateService>();
        services.AddScoped<Services.AccountingReportService>();
        services.AddScoped<Services.FiscalBookService>();
        return services;
    }

    public static IdentityBuilder AddInventoMisIdentityCore(this IServiceCollection services)
    {
        return services
            .AddIdentityCore<AppUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<AppDbContext>();
    }

    /// <summary>
    /// Applies pending migrations, switches SQLite to WAL mode (persistent, per-database),
    /// and runs idempotent seeding. Called from both hosts at startup.
    /// </summary>
    public static async Task InitializeInventoMisDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("InventoMIS.Data.Init");

        await db.Database.MigrateAsync();

        // WAL improves concurrent read/write behavior; journal_mode is persisted in the file.
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        await connection.OpenAsync();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;";
            await cmd.ExecuteNonQueryAsync();
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<AppRole>>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        await DbSeeder.SeedAsync(db, userManager, roleManager, configuration, logger);
    }
}
