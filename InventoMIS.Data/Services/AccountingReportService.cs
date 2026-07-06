using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Statement queries. Improvements over legacy (§4.14): everything is filtered by fiscal book
/// and as-of date (legacy trial balance/balance sheet summed all-time), income/expense sides
/// come from AccountType (legacy matched hierarchy strings), and the balance sheet includes
/// the current-period result so it balances without a manual closing entry (A-11).
/// </summary>
public class AccountingReportService(AppDbContext db)
{
    private record AccountSum(int AccountId, decimal Balance);

    /// <summary>Net (Dr − Cr) per account within a book and optional date range.</summary>
    private Task<List<AccountSum>> SumsAsync(
        int fiscalBookId, DateTime? fromDate, DateTime? toDate, CancellationToken ct)
    {
        return (from line in db.JournalLines
                join voucher in db.JournalVouchers on line.JournalVoucherId equals voucher.Id
                where voucher.FiscalBookId == fiscalBookId
                    && (fromDate == null || voucher.VoucherDate >= fromDate.Value.Date)
                    && (toDate == null || voucher.VoucherDate <= toDate.Value.Date)
                group line by line.AccountId into g
                select new AccountSum(g.Key, g.Sum(l => l.Debit - l.Credit)))
            .ToListAsync(ct);
    }

    public async Task<TrialBalanceDto> TrialBalanceAsync(
        int fiscalBookId, DateTime? asOf = null, CancellationToken ct = default)
    {
        var sums = (await SumsAsync(fiscalBookId, null, asOf, ct))
            .Where(x => x.Balance != 0)
            .ToList();
        var accounts = await db.Accounts.AsNoTracking()
            .ToDictionaryAsync(a => a.Id, ct);

        var rows = sums
            .Select(s =>
            {
                var account = accounts[s.AccountId];
                return new TrialBalanceRowDto(
                    s.AccountId, account.Code, account.Name,
                    s.Balance > 0 ? s.Balance : 0,
                    s.Balance < 0 ? -s.Balance : 0);
            })
            .OrderBy(r => r.Code)
            .ToList();
        return new TrialBalanceDto(rows, rows.Sum(r => r.Debit), rows.Sum(r => r.Credit));
    }

    public async Task<List<LedgerRowDto>> LedgerAsync(
        int accountId, int fiscalBookId, DateTime? fromDate, DateTime? toDate,
        CancellationToken ct = default)
    {
        var rows = await (
            from line in db.JournalLines
            join voucher in db.JournalVouchers on line.JournalVoucherId equals voucher.Id
            where line.AccountId == accountId && voucher.FiscalBookId == fiscalBookId
                && (fromDate == null || voucher.VoucherDate >= fromDate.Value.Date)
                && (toDate == null || voucher.VoucherDate <= toDate.Value.Date)
            orderby voucher.VoucherDate, voucher.Id
            select new { voucher.VoucherDate, voucher.VoucherNumber, line.Particulars, line.Debit, line.Credit })
            .ToListAsync(ct);

        // Running balance, legacy style: +Dr −Cr (§4.13).
        decimal balance = 0;
        return rows.Select(r =>
        {
            balance += r.Debit - r.Credit;
            return new LedgerRowDto(
                r.VoucherDate, r.VoucherNumber, r.Particulars, r.Debit, r.Credit, balance);
        }).ToList();
    }

    public async Task<ProfitAndLossDto> ProfitAndLossAsync(
        int fiscalBookId, DateTime? from = null, DateTime? to = null,
        CancellationToken ct = default)
    {
        var sums = await SumsAsync(fiscalBookId, from, to, ct);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, ct);

        List<StatementLineDto> Side(AccountType type, bool creditNormal) => sums
            .Where(s => accounts[s.AccountId].AccountType == type && s.Balance != 0)
            .Select(s => new StatementLineDto(
                s.AccountId, accounts[s.AccountId].Code, accounts[s.AccountId].Name,
                creditNormal ? -s.Balance : s.Balance))
            .OrderBy(l => l.Code)
            .ToList();

        // Income is credit-normal (shown positive); expenses debit-normal.
        var income = Side(AccountType.Income, creditNormal: true);
        var expenses = Side(AccountType.Expenses, creditNormal: false);
        var totalIncome = income.Sum(l => l.Amount);
        var totalExpenses = expenses.Sum(l => l.Amount);
        return new ProfitAndLossDto(
            income, expenses, totalIncome, totalExpenses, totalIncome - totalExpenses);
    }

    public async Task<BalanceSheetDto> BalanceSheetAsync(
        int fiscalBookId, DateTime? asOf = null, CancellationToken ct = default)
    {
        var sums = await SumsAsync(fiscalBookId, null, asOf, ct);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, ct);

        List<StatementLineDto> Side(AccountType type, bool creditNormal) => sums
            .Where(s => accounts[s.AccountId].AccountType == type && s.Balance != 0)
            .Select(s => new StatementLineDto(
                s.AccountId, accounts[s.AccountId].Code, accounts[s.AccountId].Name,
                creditNormal ? -s.Balance : s.Balance))
            .OrderBy(l => l.Code)
            .ToList();

        var assets = Side(AccountType.Assets, creditNormal: false);
        var liabilities = Side(AccountType.Liabilities, creditNormal: true);
        var equity = Side(AccountType.Equity, creditNormal: true);

        // Unclosed P&L result is shown as an equity line so the sheet balances (fixes legacy
        // §4.14 where Assets ≠ Liabilities until someone posted profit by hand).
        var pnl = await ProfitAndLossAsync(fiscalBookId, null, asOf, ct);

        return new BalanceSheetDto(
            assets, liabilities, equity,
            assets.Sum(l => l.Amount),
            liabilities.Sum(l => l.Amount),
            equity.Sum(l => l.Amount) + pnl.NetProfit,
            pnl.NetProfit);
    }
}
