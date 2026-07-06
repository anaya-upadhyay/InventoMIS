using InventoMIS.Data;
using InventoMIS.Data.Identity;
using InventoMIS.Data.Services;
using InventoMIS.Migration;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

const string usage = """
    InventoMIS legacy migration — imports a legacy InventoryMIS (MySQL) database into a new
    InventoMIS SQLite database, per docs/legacy-analysis.md §8.

    Usage:
      InventoMIS.Migration --dump <path-to-legacy.sql> [options]
      InventoMIS.Migration --mysql "<connection-string>" [options]

    Source (exactly one):
      --dump <file>       Read a phpMyAdmin/mysqldump .sql file directly (no MySQL needed).
      --mysql <connstr>   Read a live MySQL database, e.g.
                          "Server=localhost;Database=inventory;Uid=root;Pwd=..."

    Options:
      --data-dir <dir>          Target data directory (default: ./data). The SQLite file
                                inventomis.db is created inside; it must not already contain
                                migrated data unless --force is given.
      --default-password <pwd>  Password assigned to every migrated user (default ChangeMe@123).
      --force                   Migrate even if the target database already has items/vouchers.
    """;

string? dumpPath = null;
string? mysqlConnectionString = null;
var dataDir = "./data";
var defaultPassword = "ChangeMe@123";
var force = false;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--dump":
            dumpPath = args[++i];
            break;
        case "--mysql":
            mysqlConnectionString = args[++i];
            break;
        case "--data-dir":
            dataDir = args[++i];
            break;
        case "--default-password":
            defaultPassword = args[++i];
            break;
        case "--force":
            force = true;
            break;
        default:
            Console.WriteLine(usage);
            return 1;
    }
}

if ((dumpPath is null) == (mysqlConnectionString is null))
{
    Console.WriteLine(usage);
    return 1;
}
if (dumpPath is not null && !File.Exists(dumpPath))
{
    Console.Error.WriteLine($"Dump file not found: {dumpPath}");
    return 1;
}

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Data:Directory"] = dataDir,
        ["Seed:AdminPassword"] = "Admin@123",
    })
    .Build();

var services = new ServiceCollection();
services.AddLogging(b => b
    .AddSimpleConsole(o => o.SingleLine = true)
    .SetMinimumLevel(LogLevel.Information)
    .AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning)
    .AddFilter("Microsoft.EntityFrameworkCore.Update", LogLevel.Critical));
services.AddSingleton<IConfiguration>(configuration);
services.AddInventoMisData(configuration, Directory.GetCurrentDirectory());
services.AddInventoMisIdentityCore();
await using var provider = services.BuildServiceProvider();

// Prepare the target: migrate + seed (roles, admin, system accounts, calendar, base data).
await provider.InitializeInventoMisDatabaseAsync();

using var scope = provider.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
var logger = scope.ServiceProvider.GetRequiredService<ILogger<MigrationRunner>>();

if (!force && (await db.Items.AnyAsync() || await db.JournalVouchers.AnyAsync()))
{
    Console.Error.WriteLine(
        "Target database already contains items or vouchers. Point --data-dir at a fresh " +
        "directory, or pass --force to migrate into it anyway.");
    return 2;
}

ILegacySource source = dumpPath is not null
    ? new SqlDumpLegacySource(dumpPath)
    : new MySqlLegacySource(mysqlConnectionString!);
logger.LogInformation("Source: {Source}", dumpPath ?? "MySQL");

var runner = new MigrationRunner(
    source,
    db,
    scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(),
    scope.ServiceProvider.GetRequiredService<PartyAccountService>(),
    logger)
{
    DefaultUserPassword = defaultPassword,
};

try
{
    var warnings = await runner.RunAsync();

    var reportPath = Path.Combine(dataDir, "migration-report.txt");
    Directory.CreateDirectory(dataDir);
    await File.WriteAllLinesAsync(reportPath,
    [
        $"InventoMIS migration report — {DateTime.Now:yyyy-MM-dd HH:mm}",
        $"Source: {dumpPath ?? "MySQL"}",
        $"Warnings: {warnings.Count}",
        "",
        .. warnings,
    ]);
    logger.LogInformation("Done. {Warnings} warning(s); report written to {Path}.",
        warnings.Count, reportPath);
    if (source is IAsyncDisposable disposable)
        await disposable.DisposeAsync();
    return 0;
}
catch (Exception ex)
{
    logger.LogError(ex, "Migration failed — the target database may be partially populated. " +
        "Delete the data directory and retry.");
    return 3;
}
