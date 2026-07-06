using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Tests;

/// <summary>Statement math over posted trading documents, plus fiscal-year close (D-9).</summary>
public class AccountingReportTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly TestDb.TradingSeed _seed;
    private readonly AccountingReportService _reports;
    private readonly FiscalBookService _books;
    private readonly PurchaseService _purchases;
    private readonly SalesService _sales;
    private readonly JournalPostingService _posting;

    public AccountingReportTests()
    {
        _seed = _testDb.SeedTrading();
        var db = _testDb.Db;
        // Retained Earnings is needed for the year-end close.
        db.Accounts.Add(new InventoMIS.Core.Accounting.Account
        {
            Code = "5.1",
            Name = "Retained Earnings",
            AccountType = AccountType.Equity,
            IsPostable = true,
            SystemKey = InventoMIS.Core.Accounting.SystemAccounts.RetainedEarnings,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = 1,
        });
        db.SaveChanges();

        var numbers = new DocumentNumberService(db);
        _posting = new JournalPostingService(db, numbers);
        var bookResolver = new FiscalBookResolver(db);
        var stock = new StockService(db);
        var payments = new PaymentService(db, numbers, _posting, bookResolver);
        _purchases = new PurchaseService(db, numbers, _posting, stock, bookResolver, payments);
        _sales = new SalesService(db, numbers, _posting, stock, bookResolver, payments);
        _reports = new AccountingReportService(db);
        _books = new FiscalBookService(db, _reports, _posting);
    }

    private async Task TradeAsync()
    {
        // Purchase 10 @ 100 (=1000, unpaid); sell 4 @ 250 (=1000, 600 cash).
        await _purchases.CreateAsync(new CreatePurchaseRequest(
            DateTime.Today, _seed.Supplier.Id, _seed.GodownA.Id, 0,
            [new PurchaseLineRequest(_seed.Item.Id, _seed.Variant.Id, 10, null, null, 100, 0, 0, 0, 0)]), 1);
        await _sales.CreateAsync(new CreateSalesRequest(
            DateTime.Today, _seed.Customer.Id, _seed.GodownA.Id, null, 0,
            [new SalesLineRequest(_seed.Item.Id, _seed.Variant.Id, 4, 250, 0, 0, 0)],
            CashAmount: 600), 1);
    }

    [Fact]
    public async Task Trial_balance_balances_and_reflects_all_postings()
    {
        await TradeAsync();
        var tb = await _reports.TrialBalanceAsync(_seed.Book.Id);

        Assert.Equal(tb.TotalDebit, tb.TotalCredit);
        // Purchases Dr 1000; Sales Cr 1000; Cash Dr 600; Customer Dr 400; Supplier Cr 1000.
        Assert.Equal(1000m, tb.Rows.First(r => r.AccountId == _seed.Purchases.Id).Debit);
        Assert.Equal(1000m, tb.Rows.First(r => r.AccountId == _seed.Sales.Id).Credit);
        Assert.Equal(600m, tb.Rows.First(r => r.AccountId == _seed.Cash.Id).Debit);
        Assert.Equal(400m, tb.Rows.First(r => r.AccountId == _seed.Customer.AccountId).Debit);
        Assert.Equal(1000m, tb.Rows.First(r => r.AccountId == _seed.Supplier.AccountId).Credit);
    }

    [Fact]
    public async Task Ledger_running_balance_is_cumulative()
    {
        await TradeAsync();
        var ledger = await _reports.LedgerAsync(_seed.Customer.AccountId, _seed.Book.Id, null, null);

        Assert.Equal(2, ledger.Count);          // sale debit 1000, receipt credit 600
        Assert.Equal(1000m, ledger[0].RunningBalance);
        Assert.Equal(400m, ledger[1].RunningBalance);
    }

    [Fact]
    public async Task Profit_and_loss_nets_income_against_expenses()
    {
        await TradeAsync();
        var pnl = await _reports.ProfitAndLossAsync(_seed.Book.Id);

        Assert.Equal(1000m, pnl.TotalIncome);
        Assert.Equal(1000m, pnl.TotalExpenses); // purchases expensed as in legacy model
        Assert.Equal(0m, pnl.NetProfit);
    }

    [Fact]
    public async Task Balance_sheet_balances_including_current_period_result()
    {
        await TradeAsync();
        var bs = await _reports.BalanceSheetAsync(_seed.Book.Id);

        // Assets (cash 600 + debtor 400) = Liabilities (creditor 1000) + Equity (0 + result 0).
        Assert.Equal(1000m, bs.TotalAssets);
        Assert.Equal(bs.TotalAssets, bs.TotalLiabilities + bs.TotalEquity);
    }

    [Fact]
    public async Task Closing_a_book_posts_profit_and_carries_balances_forward()
    {
        await TradeAsync();
        // Extra sale to create profit: 2 @ 250 = 500 income, all credit.
        await _sales.CreateAsync(new CreateSalesRequest(
            DateTime.Today, _seed.Customer.Id, _seed.GodownA.Id, null, 0,
            [new SalesLineRequest(_seed.Item.Id, _seed.Variant.Id, 2, 250, 0, 0, 0)]), 1);

        var nextBook = new InventoMIS.Core.Accounting.FiscalBook
        {
            Name = "FY next",
            FiscalYearLabel = "2084/85",
            StartDate = DateTime.Today.AddMonths(7),
            EndDate = DateTime.Today.AddMonths(19),
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = 1,
        };
        _testDb.Db.FiscalBooks.Add(nextBook);
        await _testDb.Db.SaveChangesAsync();

        await _books.CloseAsync(_seed.Book.Id, nextBook.Id, userId: 1);

        // Old book: income/expense zeroed, still balanced.
        var oldTb = await _reports.TrialBalanceAsync(_seed.Book.Id);
        Assert.Equal(oldTb.TotalDebit, oldTb.TotalCredit);
        Assert.DoesNotContain(oldTb.Rows, r => r.AccountId == _seed.Sales.Id);
        Assert.DoesNotContain(oldTb.Rows, r => r.AccountId == _seed.Purchases.Id);

        // New book: opening voucher carries the balances; still balanced; posting into the
        // closed book is now rejected.
        var newTb = await _reports.TrialBalanceAsync(nextBook.Id);
        Assert.Equal(newTb.TotalDebit, newTb.TotalCredit);
        Assert.True(newTb.Rows.Count > 0);
        Assert.True((await _testDb.Db.FiscalBooks.FindAsync(_seed.Book.Id))!.IsClosed);
        await Assert.ThrowsAsync<DomainRuleException>(() => _posting.PostAsync(
            VoucherType.Journal, _seed.Book.Id, DateTime.Today,
            [new(_seed.Cash.Id, 1, 0), new(_seed.Customer.AccountId, 0, 1)], 1));
    }

    public void Dispose() => _testDb.Dispose();
}
