using InventoMIS.Core.Contracts;
using InventoMIS.Data.Services;

namespace InventoMIS.Tests;

public class ReportServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly TestDb.TradingSeed _seed;
    private readonly PurchaseService _purchases;
    private readonly SalesService _sales;
    private readonly PaymentService _payments;
    private readonly ReportService _reports;

    public ReportServiceTests()
    {
        _seed = _testDb.SeedTrading();
        var db = _testDb.Db;
        var numbers = new DocumentNumberService(db);
        var posting = new JournalPostingService(db, numbers);
        var books = new FiscalBookResolver(db);
        var stock = new StockService(db);
        _payments = new PaymentService(db, numbers, posting, books);
        _purchases = new PurchaseService(db, numbers, posting, stock, books, _payments);
        _sales = new SalesService(db, numbers, posting, stock, books, _payments);
        _reports = new ReportService(db, stock);
    }

    private async Task SellAsync(decimal qty, decimal price, DateTime date, decimal cash = 0) =>
        await _sales.CreateAsync(new CreateSalesRequest(
            date, _seed.Customer.Id, _seed.GodownA.Id, null, 0,
            [new SalesLineRequest(_seed.Item.Id, _seed.Variant.Id, qty, price, 0, 0, 0)],
            CashAmount: cash), 1);

    [Fact]
    public async Task Aging_report_buckets_outstanding_by_invoice_age()
    {
        // Widen the book so we can post dated invoices in the past.
        _seed.Book.StartDate = DateTime.Today.AddDays(-200);
        await _testDb.Db.SaveChangesAsync();

        await _purchases.CreateAsync(new CreatePurchaseRequest(
            DateTime.Today.AddDays(-150), _seed.Supplier.Id, _seed.GodownA.Id, 0,
            [new PurchaseLineRequest(_seed.Item.Id, _seed.Variant.Id, 100, null, null, 10, 0, 0, 0, 0)]), 1);

        await SellAsync(1, 100, DateTime.Today.AddDays(-10));           // 0–30 bucket
        await SellAsync(1, 200, DateTime.Today.AddDays(-45));           // 31–60
        await SellAsync(1, 400, DateTime.Today.AddDays(-70));           // 61–90
        await SellAsync(1, 800, DateTime.Today.AddDays(-120));          // 90+
        await SellAsync(1, 999, DateTime.Today.AddDays(-5), cash: 999); // fully paid → excluded

        var table = await _reports.BuildAsync(ReportKeys.Aging, new ReportFilter());

        var row = Assert.Single(table.Rows);
        Assert.Equal("Test Customer", row[0]);
        Assert.Equal("100.00", row[1]);
        Assert.Equal("200.00", row[2]);
        Assert.Equal("400.00", row[3]);
        Assert.Equal("800.00", row[4]);
        Assert.Equal("1,500.00", row[5]);
        Assert.Equal("1,500.00", table.TotalsRow![5]);
    }

    [Fact]
    public async Task Aging_report_for_suppliers_uses_purchase_outstanding()
    {
        await _purchases.CreateAsync(new CreatePurchaseRequest(
            DateTime.Today.AddDays(-40), _seed.Supplier.Id, _seed.GodownA.Id, 0,
            [new PurchaseLineRequest(_seed.Item.Id, _seed.Variant.Id, 10, null, null, 50, 0, 0, 0, 0)],
            PaidAmount: 100, PaymentMethod: "Cash"), 1);

        var table = await _reports.BuildAsync(
            ReportKeys.Aging, new ReportFilter(PartyKind: "Supplier"));

        var row = Assert.Single(table.Rows);
        Assert.Equal("Test Supplier", row[0]);
        Assert.Equal("400.00", row[2]); // 500 − 100 paid, in the 31–60 bucket
    }

    [Fact]
    public async Task Product_sales_report_aggregates_per_item_not_per_price()
    {
        await _purchases.CreateAsync(new CreatePurchaseRequest(
            DateTime.Today, _seed.Supplier.Id, _seed.GodownA.Id, 0,
            [new PurchaseLineRequest(_seed.Item.Id, _seed.Variant.Id, 30, null, null, 10, 0, 0, 0, 0)]), 1);
        // Same item sold at two different prices — legacy produced two rows (GROUP BY Price bug).
        await SellAsync(2, 100, DateTime.Today);
        await SellAsync(3, 150, DateTime.Today);

        var table = await _reports.BuildAsync(ReportKeys.ProductSales, new ReportFilter());

        var row = Assert.Single(table.Rows);
        Assert.Equal("SH-001", row[0]);
        Assert.Equal("5", row[2]);        // total qty
        Assert.Equal("650.00", row[3]);   // 200 + 450 revenue
    }

    [Fact]
    public async Task Stock_report_totals_match_ledger()
    {
        await _purchases.CreateAsync(new CreatePurchaseRequest(
            DateTime.Today, _seed.Supplier.Id, _seed.GodownA.Id, 0,
            [new PurchaseLineRequest(_seed.Item.Id, _seed.Variant.Id, 25, null, null, 10, 0, 0, 0, 0)]), 1);
        await SellAsync(7, 20, DateTime.Today);

        var table = await _reports.BuildAsync(ReportKeys.Stock, new ReportFilter());
        var row = Assert.Single(table.Rows);
        Assert.Equal("18", row[4]);
        Assert.Equal("18", table.TotalsRow![4]);
    }

    [Fact]
    public async Task Unknown_report_key_throws()
    {
        await Assert.ThrowsAsync<InventoMIS.Core.Common.DomainRuleException>(() =>
            _reports.BuildAsync("nope", new ReportFilter()));
    }

    public void Dispose() => _testDb.Dispose();
}
