using InventoMIS.Core.Accounting;
using InventoMIS.Core.Calendar;
using InventoMIS.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Fiscal-year books done properly (D-9). Legacy acbook creation was commented out and there
/// was no carry-forward; closing here posts net profit to Retained Earnings in the old book
/// and opens the next book with an Opening Balance voucher carrying real-account balances.
/// </summary>
public class FiscalBookService(
    AppDbContext db,
    AccountingReportService reports,
    JournalPostingService posting)
{
    /// <summary>Creates the book for the BS fiscal year starting Shrawan 1 of the given year.</summary>
    public async Task<FiscalBook> CreateAsync(
        int nepaliStartYear, int userId, CancellationToken ct = default)
    {
        var label = $"{nepaliStartYear}/{(nepaliStartYear + 1) % 100:00}";
        if (await db.FiscalBooks.AnyAsync(b => b.FiscalYearLabel == label, ct))
            throw new DomainRuleException($"Fiscal book {label} already exists.");

        var converter = new NepaliCalendarConverter(await db.NepaliCalendarYears.ToListAsync(ct));
        var start = converter.ToAd(new NepaliDate(nepaliStartYear, 4, 1));
        var end = converter.ToAd(new NepaliDate(nepaliStartYear + 1, 4, 1)).AddDays(-1);

        var book = new FiscalBook
        {
            Name = $"FY {label}",
            FiscalYearLabel = label,
            StartDate = start,
            EndDate = end,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        db.FiscalBooks.Add(book);
        await db.SaveChangesAsync(ct);
        return book;
    }

    /// <summary>
    /// Closes a book: posts net profit to Retained Earnings (zeroing income/expenses), then
    /// carries every real-account balance into the target book as an Opening Balance voucher.
    /// </summary>
    public async Task CloseAsync(
        int bookId, int targetBookId, int userId, CancellationToken ct = default)
    {
        var book = await db.FiscalBooks.FirstOrDefaultAsync(b => b.Id == bookId, ct)
            ?? throw new DomainRuleException("Fiscal book not found.");
        if (book.IsClosed)
            throw new DomainRuleException($"Book {book.FiscalYearLabel} is already closed.");
        var target = await db.FiscalBooks.FirstOrDefaultAsync(b => b.Id == targetBookId, ct)
            ?? throw new DomainRuleException("Target fiscal book not found.");
        if (target.IsClosed || target.Id == book.Id)
            throw new DomainRuleException("Target book must be a different, open book.");

        var retainedEarnings = await db.Accounts
            .FirstOrDefaultAsync(a => a.SystemKey == SystemAccounts.RetainedEarnings, ct)
            ?? throw new DomainRuleException("Retained Earnings system account is missing.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // 1. Closing entry: zero every income/expense balance against Retained Earnings.
        var trialBalance = await reports.TrialBalanceAsync(book.Id, ct: ct);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, ct);
        var closingLines = new List<JournalPostingService.LineSpec>();
        foreach (var row in trialBalance.Rows)
        {
            var type = accounts[row.AccountId].AccountType;
            if (type is not (AccountType.Income or AccountType.Expenses))
                continue;
            // Reverse the balance: debit-balance accounts get credited and vice versa.
            closingLines.Add(new(row.AccountId, row.Credit, row.Debit, "Year-end closing"));
        }
        if (closingLines.Count > 0)
        {
            var profit = closingLines.Sum(l => l.Debit) - closingLines.Sum(l => l.Credit);
            // profit > 0 means income exceeded expenses; credit Retained Earnings.
            closingLines.Add(profit >= 0
                ? new(retainedEarnings.Id, 0, profit, "Net profit for the year")
                : new(retainedEarnings.Id, -profit, 0, "Net loss for the year"));
            await posting.PostAsync(VoucherType.Journal, book.Id, book.EndDate, closingLines,
                userId, $"Closing entries FY {book.FiscalYearLabel}",
                isSystemGenerated: true, ct: ct);
        }

        // 2. Carry-forward: post remaining (real-account) balances as the target book's
        //    Opening Balance voucher.
        var closingBalance = await reports.TrialBalanceAsync(book.Id, ct: ct);
        var openingLines = closingBalance.Rows
            .Where(r => r.Debit != 0 || r.Credit != 0)
            .Select(r => new JournalPostingService.LineSpec(
                r.AccountId, r.Debit, r.Credit, $"Opening balance from FY {book.FiscalYearLabel}"))
            .ToList();
        if (openingLines.Count > 0)
        {
            await posting.PostAsync(VoucherType.OpeningBalance, target.Id, target.StartDate,
                openingLines, userId, $"Carried forward from FY {book.FiscalYearLabel}",
                isSystemGenerated: true, ct: ct);
        }

        book.IsClosed = true;
        book.ClosedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
