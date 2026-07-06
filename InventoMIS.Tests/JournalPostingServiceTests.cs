using InventoMIS.Core.Common;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Tests;

public class JournalPostingServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly JournalPostingService _posting;
    private readonly int _bookId;
    private readonly int _cashId;
    private readonly int _salesId;
    private readonly int _customerId;
    private readonly DateTime _inBook = new(2026, 8, 1);

    public JournalPostingServiceTests()
    {
        var (book, cash, sales, customer) = _testDb.SeedAccounting();
        _bookId = book.Id;
        _cashId = cash.Id;
        _salesId = sales.Id;
        _customerId = customer.Id;
        _posting = new JournalPostingService(_testDb.Db, new DocumentNumberService(_testDb.Db));
    }

    [Fact]
    public async Task Posts_balanced_voucher_with_sequential_numbers()
    {
        var v1 = await _posting.PostAsync(VoucherType.Journal, _bookId, _inBook,
            [new(_customerId, 100m, 0), new(_salesId, 0, 100m)], userId: 1, "Sale on credit");
        var v2 = await _posting.PostAsync(VoucherType.Journal, _bookId, _inBook,
            [new(_cashId, 50m, 0), new(_customerId, 0, 50m)], userId: 1, "Part payment");

        Assert.Equal("J-2083-00001", v1.VoucherNumber);
        Assert.Equal("J-2083-00002", v2.VoucherNumber);
        Assert.Equal(2, await _testDb.Db.JournalVouchers.CountAsync());
    }

    [Fact]
    public async Task Voucher_types_use_independent_sequences()
    {
        var j = await _posting.PostAsync(VoucherType.Journal, _bookId, _inBook,
            [new(_cashId, 10m, 0), new(_salesId, 0, 10m)], 1);
        var r = await _posting.PostAsync(VoucherType.Receipt, _bookId, _inBook,
            [new(_cashId, 10m, 0), new(_customerId, 0, 10m)], 1);

        Assert.StartsWith("J-", j.VoucherNumber);
        Assert.Equal("R-2083-00001", r.VoucherNumber);
    }

    [Fact]
    public async Task Rejects_unbalanced_voucher()
    {
        await Assert.ThrowsAsync<DomainRuleException>(() => _posting.PostAsync(
            VoucherType.Journal, _bookId, _inBook,
            [new(_cashId, 100m, 0), new(_salesId, 0, 99.99m)], 1));
        Assert.Equal(0, await _testDb.Db.JournalVouchers.CountAsync());
    }

    [Fact]
    public async Task Rejects_posting_to_non_postable_parent_account()
    {
        var debtorsParent = await _testDb.Db.Accounts.FirstAsync(a => !a.IsPostable);
        await Assert.ThrowsAsync<DomainRuleException>(() => _posting.PostAsync(
            VoucherType.Journal, _bookId, _inBook,
            [new(debtorsParent.Id, 100m, 0), new(_salesId, 0, 100m)], 1));
    }

    [Fact]
    public async Task Rejects_date_outside_fiscal_book()
    {
        await Assert.ThrowsAsync<DomainRuleException>(() => _posting.PostAsync(
            VoucherType.Journal, _bookId, new DateTime(2026, 1, 1),
            [new(_cashId, 10m, 0), new(_salesId, 0, 10m)], 1));
    }

    [Fact]
    public async Task Rejects_posting_into_closed_book()
    {
        var book = await _testDb.Db.FiscalBooks.FindAsync(_bookId);
        book!.IsClosed = true;
        await _testDb.Db.SaveChangesAsync();

        await Assert.ThrowsAsync<DomainRuleException>(() => _posting.PostAsync(
            VoucherType.Journal, _bookId, _inBook,
            [new(_cashId, 10m, 0), new(_salesId, 0, 10m)], 1));
    }

    [Fact]
    public async Task Reversal_creates_opposite_lines_and_marks_original()
    {
        var original = await _posting.PostAsync(VoucherType.Journal, _bookId, _inBook,
            [new(_customerId, 100m, 0), new(_salesId, 0, 100m)], 1);

        // Reversal posts on today's date; widen the book so the test is date-independent.
        var book = await _testDb.Db.FiscalBooks.FindAsync(_bookId);
        book!.StartDate = DateTime.Today.AddYears(-1);
        book.EndDate = DateTime.Today.AddYears(1);
        await _testDb.Db.SaveChangesAsync();

        var reversal = await _posting.ReverseAsync(original.Id, userId: 1);

        Assert.Equal(original.Id, (await _testDb.Db.JournalVouchers.FindAsync(original.Id))!.Id);
        Assert.Equal(reversal.Id, original.ReversedByVoucherId);
        var reversedLines = reversal.Lines.OrderBy(l => l.AccountId).ToList();
        var originalLines = original.Lines.OrderBy(l => l.AccountId).ToList();
        Assert.Equal(originalLines.Select(l => l.Debit), reversedLines.Select(l => l.Credit));
        Assert.Equal(originalLines.Select(l => l.Credit), reversedLines.Select(l => l.Debit));

        await Assert.ThrowsAsync<DomainRuleException>(() => _posting.ReverseAsync(original.Id, 1));
    }

    public void Dispose() => _testDb.Dispose();
}
