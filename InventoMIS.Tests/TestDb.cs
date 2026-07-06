using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;
using InventoMIS.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Tests;

/// <summary>
/// In-memory SQLite database per test — same provider as production, so relational behavior
/// (FKs, unique indexes, translations) is exercised for real.
/// </summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection;

    public AppDbContext Db { get; }

    public TestDb()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;
        Db = new AppDbContext(options);
        Db.Database.EnsureCreated();
    }

    /// <summary>Minimal accounting scaffolding: one open fiscal book + a few postable accounts.</summary>
    public (FiscalBook Book, Account Cash, Account Sales, Account Customer) SeedAccounting()
    {
        var book = new FiscalBook
        {
            Name = "FY 2083/84",
            FiscalYearLabel = "2083/84",
            StartDate = new DateTime(2026, 7, 17),
            EndDate = new DateTime(2027, 7, 16),
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = 1,
        };
        var cash = NewAccount("1.1.1.1", "Cash In Hand", AccountType.Assets, SystemAccounts.CashInHand);
        var sales = NewAccount("3.1", "Sales", AccountType.Income, SystemAccounts.Sales);
        var debtors = NewAccount("1.1.7", "Debtors", AccountType.Assets, SystemAccounts.DebtorsParent);
        debtors.IsPostable = false;
        var customer = NewAccount("1.1.7.1", "Test Customer", AccountType.Assets, null);
        customer.Parent = debtors;

        Db.FiscalBooks.Add(book);
        Db.Accounts.AddRange(cash, sales, debtors, customer);
        Db.SaveChanges();
        return (book, cash, sales, customer);
    }

    /// <summary>
    /// Full trading scaffolding on top of <see cref="SeedAccounting"/>: remaining system
    /// accounts, company settings, a customer/supplier with ledger accounts, godowns, and an
    /// item with one variant. The fiscal book is widened to contain today so services that
    /// post on DateTime.Today work.
    /// </summary>
    public TradingSeed SeedTrading()
    {
        var (book, cash, sales, customerAccount) = SeedAccounting();
        book.StartDate = DateTime.Today.AddMonths(-6);
        book.EndDate = DateTime.Today.AddMonths(6);

        var purchases = NewAccount("4.1", "Purchases", AccountType.Expenses, SystemAccounts.Purchases);
        var salesReturns = NewAccount("3.2", "Sales Returns", AccountType.Income, SystemAccounts.SalesReturns);
        var creditors = NewAccount("2.1.1", "Creditors", AccountType.Liabilities, SystemAccounts.CreditorsParent);
        creditors.IsPostable = false;
        var supplierAccount = NewAccount("2.1.1.1", "Test Supplier", AccountType.Liabilities, null);
        supplierAccount.Parent = creditors;
        var banks = NewAccount("1.1.1.2", "Banks", AccountType.Assets, SystemAccounts.BanksParent);
        banks.IsPostable = false;
        var bankLedger = NewAccount("1.1.1.2.1", "Test Bank", AccountType.Assets, null);
        bankLedger.Parent = banks;
        Db.Accounts.AddRange(purchases, salesReturns, creditors, supplierAccount, banks, bankLedger);
        Db.SaveChanges();

        var settings = new CompanySettings
        {
            CompanyName = "Test Co",
            DefaultVatPercent = 13,
            CreditLimitPolicy = CreditLimitPolicy.Warn,
        };
        var godownA = new Godown { Name = "Main" };
        var godownB = new Godown { Name = "Branch" };
        var bank = new Bank { Name = "Test Bank", AccountId = bankLedger.Id };
        Db.AddRange(settings, godownA, godownB, bank);
        Db.SaveChanges();

        var customer = new Customer
        {
            CompanyName = "Test Customer",
            AccountId = customerAccount.Id,
            CreditLimit = 0,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = 1,
        };
        var supplier = new Supplier
        {
            CompanyName = "Test Supplier",
            AccountId = supplierAccount.Id,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = 1,
        };
        var item = new Item
        {
            Code = "SH-001",
            Name = "Test Shoe",
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = 1,
        };
        var variant = new ItemVariant { Item = item, ColorName = "Black" };
        Db.AddRange(customer, supplier, item, variant);
        Db.SaveChanges();

        return new TradingSeed(book, settings, customer, supplier, item, variant,
            godownA, godownB, bank, cash, sales, purchases, salesReturns);
    }

    public record TradingSeed(
        FiscalBook Book, CompanySettings Settings, Customer Customer, Supplier Supplier,
        Item Item, ItemVariant Variant, Godown GodownA, Godown GodownB, Bank Bank,
        Account Cash, Account Sales, Account Purchases, Account SalesReturns);

    private static Account NewAccount(string code, string name, AccountType type, string? key) => new()
    {
        Code = code,
        Name = name,
        AccountType = type,
        SystemKey = key,
        IsPostable = true,
        CreatedAtUtc = DateTime.UtcNow,
        CreatedByUserId = 1,
    };

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}
