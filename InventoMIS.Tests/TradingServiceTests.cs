using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Tests;

/// <summary>
/// End-to-end trading rules over real (in-memory) SQLite: every document must leave stock,
/// vouchers, and payments consistent — the guarantees legacy never had (L-6/L-7/L-9).
/// </summary>
public class TradingServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly TestDb.TradingSeed _seed;
    private readonly PurchaseService _purchases;
    private readonly SalesService _sales;
    private readonly SalesReturnService _returns;
    private readonly PaymentService _payments;
    private readonly GodownTransferService _transfers;
    private readonly StockService _stock;

    public TradingServiceTests()
    {
        _seed = _testDb.SeedTrading();
        var db = _testDb.Db;
        var numbers = new DocumentNumberService(db);
        var posting = new JournalPostingService(db, numbers);
        var books = new FiscalBookResolver(db);
        _stock = new StockService(db);
        _payments = new PaymentService(db, numbers, posting, books);
        _purchases = new PurchaseService(db, numbers, posting, _stock, books, _payments);
        _sales = new SalesService(db, numbers, posting, _stock, books, _payments);
        _returns = new SalesReturnService(db, numbers, posting, _stock, books);
        _transfers = new GodownTransferService(db, numbers, _stock, books);
    }

    private CreatePurchaseRequest Purchase(decimal qty, decimal cost, decimal? paid = null) => new(
        DateTime.Today, _seed.Supplier.Id, _seed.GodownA.Id, 0,
        [new PurchaseLineRequest(_seed.Item.Id, _seed.Variant.Id, qty, null, null, cost, 0, 0, 0, 0)],
        paid);

    private CreateSalesRequest Sale(decimal qty, decimal price, decimal cash = 0) => new(
        DateTime.Today, _seed.Customer.Id, _seed.GodownA.Id, null, 0,
        [new SalesLineRequest(_seed.Item.Id, _seed.Variant.Id, qty, price, 0, 0, 0)],
        CashAmount: cash);

    [Fact]
    public async Task Purchase_posts_stock_and_balanced_voucher()
    {
        var invoice = await _purchases.CreateAsync(Purchase(30, 450), userId: 1);

        Assert.Equal(13500m, invoice.GrandTotal);
        Assert.Equal(30m, await _stock.GetBalanceAsync(_seed.Item.Id, _seed.Variant.Id, _seed.GodownA.Id));

        var voucher = await _testDb.Db.JournalVouchers.Include(v => v.Lines)
            .FirstAsync(v => v.Id == invoice.JournalVoucherId);
        Assert.Equal(13500m, voucher.TotalDebit);
        Assert.Equal(voucher.TotalDebit, voucher.TotalCredit);
        // Dr Purchases / Cr Supplier (legacy voucherPurchase.txt rule).
        Assert.Equal(13500m, voucher.Lines.First(l => l.AccountId == _seed.Purchases.Id).Debit);
        Assert.Equal(13500m, voucher.Lines.First(l => l.AccountId == _seed.Supplier.AccountId).Credit);
    }

    [Fact]
    public async Task Purchase_with_immediate_payment_creates_allocated_payment()
    {
        var invoice = await _purchases.CreateAsync(Purchase(10, 100, paid: 600), userId: 1);

        var payment = await _testDb.Db.Payments.Include(p => p.Allocations).SingleAsync();
        Assert.Equal(600m, payment.Amount);
        Assert.Equal(invoice.Id, payment.Allocations.Single().PurchaseInvoiceId);
        // Payment voucher: Dr Supplier / Cr Cash.
        var voucher = await _testDb.Db.JournalVouchers.Include(v => v.Lines)
            .FirstAsync(v => v.Id == payment.JournalVoucherId);
        Assert.Equal(600m, voucher.Lines.First(l => l.AccountId == _seed.Supplier.AccountId).Debit);
        Assert.Equal(600m, voucher.Lines.First(l => l.AccountId == _seed.Cash.Id).Credit);
    }

    [Fact]
    public async Task Sale_decrements_stock_and_posts_customer_voucher()
    {
        await _purchases.CreateAsync(Purchase(30, 450), 1);
        var result = await _sales.CreateAsync(Sale(12, 650, cash: 5000), 1);

        Assert.Equal(7800m, result.Invoice.GrandTotal);
        Assert.Equal(18m, await _stock.GetBalanceAsync(_seed.Item.Id, _seed.Variant.Id, _seed.GodownA.Id));

        // Voucher 1: Dr Customer / Cr Sales for the full amount.
        var saleVoucher = await _testDb.Db.JournalVouchers.Include(v => v.Lines)
            .FirstAsync(v => v.Id == result.Invoice.JournalVoucherId);
        Assert.Equal(7800m, saleVoucher.Lines.First(l => l.AccountId == _seed.Customer.AccountId).Debit);
        Assert.Equal(7800m, saleVoucher.Lines.First(l => l.AccountId == _seed.Sales.Id).Credit);

        // Cash receipt: Dr Cash / Cr Customer for the paid part; remainder is credit.
        var receipt = await _testDb.Db.Payments.SingleAsync();
        Assert.Equal(5000m, receipt.Amount);
        Assert.Equal(2800m, await _payments.GetCustomerOutstandingAsync(_seed.Customer.Id));
    }

    [Fact]
    public async Task Sale_beyond_stock_is_rejected_and_nothing_persists()
    {
        await _purchases.CreateAsync(Purchase(5, 100), 1);
        await Assert.ThrowsAsync<DomainRuleException>(() => _sales.CreateAsync(Sale(6, 200), 1));

        Assert.Equal(0, await _testDb.Db.SalesInvoices.CountAsync());
        Assert.Equal(5m, await _stock.GetBalanceAsync(_seed.Item.Id, _seed.Variant.Id, _seed.GodownA.Id));
        // Only the purchase voucher exists — the failed sale left no journal rows behind.
        Assert.Equal(1, await _testDb.Db.JournalVouchers.CountAsync());
    }

    [Fact]
    public async Task Credit_limit_block_policy_rejects_sale()
    {
        _seed.Settings.CreditLimitPolicy = CreditLimitPolicy.Block;
        _seed.Customer.CreditLimit = 1000;
        await _testDb.Db.SaveChangesAsync();
        await _purchases.CreateAsync(Purchase(30, 100), 1);

        await Assert.ThrowsAsync<DomainRuleException>(() => _sales.CreateAsync(Sale(10, 200), 1));

        _seed.Settings.CreditLimitPolicy = CreditLimitPolicy.Warn;
        await _testDb.Db.SaveChangesAsync();
        var result = await _sales.CreateAsync(Sale(10, 200), 1);
        Assert.NotNull(result.CreditWarning);
    }

    [Fact]
    public async Task Duplicate_receipt_no_is_rejected()
    {
        await _purchases.CreateAsync(Purchase(30, 100), 1);
        await _sales.CreateAsync(Sale(1, 100) with { ReceiptNo = "R-77" }, 1);
        await Assert.ThrowsAsync<DomainRuleException>(() =>
            _sales.CreateAsync(Sale(1, 100) with { ReceiptNo = "R-77" }, 1));
    }

    [Fact]
    public async Task Sales_return_restocks_writes_off_damage_and_credits_customer()
    {
        await _purchases.CreateAsync(Purchase(30, 450), 1);
        var sale = await _sales.CreateAsync(Sale(10, 650), 1);

        var salesReturn = await _returns.CreateAsync(new CreateSalesReturnRequest(
            DateTime.Today, sale.Invoice.Id,
            [new SalesReturnLineRequest(_seed.Item.Id, _seed.Variant.Id, 3, 1, 650)]), 1);

        // 20 left after sale + 3 restocked (+1 in, then 1 damaged out) = 23.
        Assert.Equal(23m, await _stock.GetBalanceAsync(_seed.Item.Id, _seed.Variant.Id, _seed.GodownA.Id));
        Assert.Equal(2600m, salesReturn.TotalCreditAmount);

        // Reversal voucher: Dr Sales Returns / Cr Customer.
        var voucher = await _testDb.Db.JournalVouchers.Include(v => v.Lines)
            .FirstAsync(v => v.Id == salesReturn.JournalVoucherId);
        Assert.Equal(2600m, voucher.Lines.First(l => l.AccountId == _seed.SalesReturns.Id).Debit);
        Assert.Equal(2600m, voucher.Lines.First(l => l.AccountId == _seed.Customer.AccountId).Credit);

        // Outstanding reflects the credit note.
        Assert.Equal(6500m - 2600m, await _payments.GetCustomerOutstandingAsync(_seed.Customer.Id));
    }

    [Fact]
    public async Task Return_beyond_sold_quantity_is_rejected()
    {
        await _purchases.CreateAsync(Purchase(30, 450), 1);
        var sale = await _sales.CreateAsync(Sale(5, 650), 1);

        await _returns.CreateAsync(new CreateSalesReturnRequest(
            DateTime.Today, sale.Invoice.Id,
            [new SalesReturnLineRequest(_seed.Item.Id, _seed.Variant.Id, 4, 0, 650)]), 1);
        await Assert.ThrowsAsync<DomainRuleException>(() => _returns.CreateAsync(
            new CreateSalesReturnRequest(DateTime.Today, sale.Invoice.Id,
                [new SalesReturnLineRequest(_seed.Item.Id, _seed.Variant.Id, 2, 0, 650)]), 1));
    }

    [Fact]
    public async Task Transfer_document_moves_stock_between_godowns()
    {
        await _purchases.CreateAsync(Purchase(20, 100), 1);
        await _transfers.CreateAsync(new CreateTransferRequest(
            DateTime.Today, _seed.GodownA.Id, _seed.GodownB.Id,
            [new TransferLineRequest(_seed.Item.Id, _seed.Variant.Id, 8)]), 1);

        Assert.Equal(12m, await _stock.GetBalanceAsync(_seed.Item.Id, _seed.Variant.Id, _seed.GodownA.Id));
        Assert.Equal(8m, await _stock.GetBalanceAsync(_seed.Item.Id, _seed.Variant.Id, _seed.GodownB.Id));
    }

    [Fact]
    public async Task Overallocation_of_payment_to_invoice_is_rejected()
    {
        await _purchases.CreateAsync(Purchase(10, 100), 1);
        var sale = await _sales.CreateAsync(Sale(2, 100), 1); // total 200

        await Assert.ThrowsAsync<DomainRuleException>(() => _payments.CreateAsync(
            new CreatePaymentRequest(DateTime.Today, "In", "Customer", _seed.Customer.Id,
                "Cash", 300, null, null, null,
                [new PaymentAllocationRequest(sale.Invoice.Id, null, 300)]), 1));
    }

    public void Dispose() => _testDb.Dispose();
}
