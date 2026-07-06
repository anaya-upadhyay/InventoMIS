using InventoMIS.Core.Accounting;
using InventoMIS.Core.Calendar;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;
using InventoMIS.Core.Trading;
using InventoMIS.Data.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, int>(options)
{
    // Setups
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<SubCategory> SubCategories => Set<SubCategory>();
    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();
    public DbSet<Color> Colors => Set<Color>();
    public DbSet<Godown> Godowns => Set<Godown>();
    public DbSet<Manufacturer> Manufacturers => Set<Manufacturer>();
    public DbSet<Bank> Banks => Set<Bank>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();
    public DbSet<CustomerCategory> CustomerCategories => Set<CustomerCategory>();
    public DbSet<CustomerRank> CustomerRanks => Set<CustomerRank>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Employee> Employees => Set<Employee>();

    // Inventory
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemVariant> ItemVariants => Set<ItemVariant>();
    public DbSet<StockTransaction> StockTransactions => Set<StockTransaction>();

    // Trading
    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();
    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnLine> SalesReturnLines => Set<SalesReturnLine>();
    public DbSet<GodownTransfer> GodownTransfers => Set<GodownTransfer>();
    public DbSet<GodownTransferLine> GodownTransferLines => Set<GodownTransferLine>();
    public DbSet<StockIssue> StockIssues => Set<StockIssue>();
    public DbSet<StockIssueLine> StockIssueLines => Set<StockIssueLine>();
    public DbSet<OpeningStockEntry> OpeningStockEntries => Set<OpeningStockEntry>();
    public DbSet<OpeningStockLine> OpeningStockLines => Set<OpeningStockLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();

    // Accounting
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<FiscalBook> FiscalBooks => Set<FiscalBook>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();
    public DbSet<JournalVoucher> JournalVouchers => Set<JournalVoucher>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Budget> Budgets => Set<Budget>();

    // Calendar
    public DbSet<NepaliCalendarYear> NepaliCalendarYears => Set<NepaliCalendarYear>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Money/quantity precision everywhere (L-5: legacy used float). SQLite ignores
        // precision but PostgreSQL will honor it, keeping the provider switch trivial.
        foreach (var property in builder.Model.GetEntityTypes()
                     .SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            property.SetPrecision(18);
            property.SetScale(2);
        }

        // Restrict is the safe default for a bookkeeping system: nothing referenced by a
        // posted document may be deleted. Exceptions: document lines/allocations die with
        // their parent document, and Identity's own join tables keep their defaults.
        var parentChildCascades = new HashSet<(Type Dependent, Type Principal)>
        {
            (typeof(SalesInvoiceLine), typeof(SalesInvoice)),
            (typeof(PurchaseInvoiceLine), typeof(PurchaseInvoice)),
            (typeof(PurchaseOrderLine), typeof(PurchaseOrder)),
            (typeof(SalesReturnLine), typeof(SalesReturn)),
            (typeof(GodownTransferLine), typeof(GodownTransfer)),
            (typeof(StockIssueLine), typeof(StockIssue)),
            (typeof(OpeningStockLine), typeof(OpeningStockEntry)),
            (typeof(PaymentAllocation), typeof(Payment)),
            (typeof(JournalLine), typeof(JournalVoucher)),
        };

        foreach (var fk in builder.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys())
                     .Where(fk => !fk.IsOwnership && fk.DeleteBehavior == DeleteBehavior.Cascade))
        {
            var pair = (fk.DeclaringEntityType.ClrType, fk.PrincipalEntityType.ClrType);
            var isIdentity = fk.DeclaringEntityType.ClrType.Namespace?
                .StartsWith("Microsoft.AspNetCore.Identity") == true;
            if (!isIdentity && !parentChildCascades.Contains(pair))
                fk.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}
