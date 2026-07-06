using InventoMIS.Core.Accounting;
using InventoMIS.Core.Calendar;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;
using InventoMIS.Core.Trading;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InventoMIS.Data.Configurations;

public class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> b)
    {
        b.Property(x => x.Code).HasMaxLength(50);
        b.Property(x => x.Name).HasMaxLength(200);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public class ItemVariantConfiguration : IEntityTypeConfiguration<ItemVariant>
{
    public void Configure(EntityTypeBuilder<ItemVariant> b)
    {
        b.Property(x => x.ColorName).HasMaxLength(100);
        b.HasIndex(x => new { x.ItemId, x.ColorName, x.SizeRange }).IsUnique();
        b.HasOne(x => x.Item).WithMany(x => x.Variants).OnDelete(DeleteBehavior.Cascade);
    }
}

public class StockTransactionConfiguration : IEntityTypeConfiguration<StockTransaction>
{
    public void Configure(EntityTypeBuilder<StockTransaction> b)
    {
        // The stock-balance query groups by these three dimensions constantly.
        b.HasIndex(x => new { x.ItemId, x.ItemVariantId, x.GodownId });
        b.HasIndex(x => x.TransactionDate);
        b.Property(x => x.DocumentNumber).HasMaxLength(50);
    }
}

public class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> b)
    {
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Code).HasMaxLength(50);
        b.Property(x => x.SystemKey).HasMaxLength(50);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.SystemKey).IsUnique();
        b.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class JournalVoucherConfiguration : IEntityTypeConfiguration<JournalVoucher>
{
    public void Configure(EntityTypeBuilder<JournalVoucher> b)
    {
        b.Property(x => x.VoucherNumber).HasMaxLength(30);
        b.HasIndex(x => x.VoucherNumber).IsUnique();
        b.HasIndex(x => x.VoucherDate);
        b.Property(x => x.Narration).HasMaxLength(500);
        b.Property(x => x.SourceDocumentNumber).HasMaxLength(50);
    }
}

public class JournalLineConfiguration : IEntityTypeConfiguration<JournalLine>
{
    public void Configure(EntityTypeBuilder<JournalLine> b)
    {
        b.Property(x => x.Particulars).HasMaxLength(200);
        b.HasIndex(x => x.AccountId);
    }
}

public class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> b)
    {
        b.Property(x => x.DocumentType).HasMaxLength(10);
        b.HasIndex(x => new { x.DocumentType, x.FiscalBookId }).IsUnique();
    }
}

public class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
        // Legacy enforced receiptNo uniqueness with a pre-insert SELECT (§4.5).
        b.Property(x => x.ReceiptNo).HasMaxLength(50);
        b.HasIndex(x => x.ReceiptNo).IsUnique();
        b.HasIndex(x => x.InvoiceDate);
    }
}

public class PurchaseInvoiceConfiguration : IEntityTypeConfiguration<PurchaseInvoice>
{
    public void Configure(EntityTypeBuilder<PurchaseInvoice> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
        b.HasIndex(x => x.InvoiceDate);
    }
}

public class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
    }
}

public class SalesReturnConfiguration : IEntityTypeConfiguration<SalesReturn>
{
    public void Configure(EntityTypeBuilder<SalesReturn> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
    }
}

public class GodownTransferConfiguration : IEntityTypeConfiguration<GodownTransfer>
{
    public void Configure(EntityTypeBuilder<GodownTransfer> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
        b.HasOne(x => x.FromGodown).WithMany().HasForeignKey(x => x.FromGodownId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ToGodown).WithMany().HasForeignKey(x => x.ToGodownId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockIssueConfiguration : IEntityTypeConfiguration<StockIssue>
{
    public void Configure(EntityTypeBuilder<StockIssue> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
    }
}

public class OpeningStockEntryConfiguration : IEntityTypeConfiguration<OpeningStockEntry>
{
    public void Configure(EntityTypeBuilder<OpeningStockEntry> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
    }
}

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.HasIndex(x => x.DocumentNumber).IsUnique();
        b.Property(x => x.ChequeNo).HasMaxLength(50);
        b.HasIndex(x => new { x.PartyKind, x.PartyId });
    }
}

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.Property(x => x.CompanyName).HasMaxLength(200);
        b.HasIndex(x => x.CompanyName);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.Property(x => x.CompanyName).HasMaxLength(200);
        b.HasIndex(x => x.CompanyName);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class BankConfiguration : IEntityTypeConfiguration<Bank>
{
    public void Configure(EntityTypeBuilder<Bank> b)
    {
        b.Property(x => x.Name).HasMaxLength(200);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

public class GodownConfiguration : IEntityTypeConfiguration<Godown>
{
    public void Configure(EntityTypeBuilder<Godown> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

public class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> b)
    {
        b.Property(x => x.Name).HasMaxLength(50);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

public class NepaliCalendarYearConfiguration : IEntityTypeConfiguration<NepaliCalendarYear>
{
    public void Configure(EntityTypeBuilder<NepaliCalendarYear> b)
    {
        b.HasIndex(x => x.NepaliYear).IsUnique();
    }
}

public class FiscalBookConfiguration : IEntityTypeConfiguration<FiscalBook>
{
    public void Configure(EntityTypeBuilder<FiscalBook> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.FiscalYearLabel).HasMaxLength(20);
        b.HasIndex(x => x.FiscalYearLabel).IsUnique();
    }
}
