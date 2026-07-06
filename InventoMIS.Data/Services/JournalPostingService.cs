using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// The only path by which journal vouchers are persisted. Enforces the debit=credit invariant
/// and postable-account rule server-side inside the caller's transaction — the checks legacy
/// only did client-side over floats (L-5/L-6/L-7).
/// </summary>
public class JournalPostingService(AppDbContext db, DocumentNumberService numbers)
{
    public record LineSpec(int AccountId, decimal Debit, decimal Credit, string? Particulars = null);

    public async Task<JournalVoucher> PostAsync(
        VoucherType type,
        int fiscalBookId,
        DateTime voucherDate,
        IReadOnlyList<LineSpec> lines,
        int userId,
        string? narration = null,
        bool isSystemGenerated = false,
        string? sourceDocumentNumber = null,
        CancellationToken ct = default)
    {
        var book = await db.FiscalBooks.FirstOrDefaultAsync(b => b.Id == fiscalBookId, ct)
            ?? throw new DomainRuleException("Fiscal book not found.");
        if (book.IsClosed)
            throw new DomainRuleException($"Fiscal book {book.FiscalYearLabel} is closed.");
        if (voucherDate.Date < book.StartDate.Date || voucherDate.Date > book.EndDate.Date)
            throw new DomainRuleException(
                $"Voucher date {voucherDate:yyyy-MM-dd} is outside fiscal book {book.FiscalYearLabel}.");

        var accountIds = lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await db.Accounts
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);
        foreach (var id in accountIds)
        {
            if (!accounts.TryGetValue(id, out var account))
                throw new DomainRuleException($"Account {id} does not exist.");
            if (!account.IsPostable || !account.IsActive)
                throw new DomainRuleException($"Account '{account.Name}' is not postable.");
        }

        var voucher = new JournalVoucher
        {
            VoucherNumber = await numbers.NextAsync(
                DocumentNumberService.VoucherPrefix(type), fiscalBookId, ct),
            VoucherType = type,
            FiscalBookId = fiscalBookId,
            VoucherDate = voucherDate.Date,
            Narration = narration,
            IsSystemGenerated = isSystemGenerated,
            SourceDocumentNumber = sourceDocumentNumber,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        voucher.Lines.AddRange(lines.Select(l => new JournalLine
        {
            AccountId = l.AccountId,
            Debit = l.Debit,
            Credit = l.Credit,
            Particulars = l.Particulars,
        }));

        voucher.EnsureBalanced();

        db.JournalVouchers.Add(voucher);
        await db.SaveChangesAsync(ct);
        return voucher;
    }

    /// <summary>
    /// Postings are immutable (D-10): corrections happen by posting an equal-and-opposite
    /// voucher linked back to the original, never by delete-and-reinsert as legacy did.
    /// </summary>
    public async Task<JournalVoucher> ReverseAsync(
        int voucherId, int userId, string? narration = null, CancellationToken ct = default)
    {
        var original = await db.JournalVouchers
            .Include(v => v.Lines)
            .FirstOrDefaultAsync(v => v.Id == voucherId, ct)
            ?? throw new DomainRuleException("Voucher not found.");
        if (original.ReversedByVoucherId is not null)
            throw new DomainRuleException(
                $"Voucher {original.VoucherNumber} has already been reversed.");

        var reversal = await PostAsync(
            original.VoucherType,
            original.FiscalBookId,
            DateTime.Today,
            original.Lines
                .Select(l => new LineSpec(l.AccountId, l.Credit, l.Debit, l.Particulars))
                .ToList(),
            userId,
            narration ?? $"Reversal of {original.VoucherNumber}",
            isSystemGenerated: true,
            sourceDocumentNumber: original.VoucherNumber,
            ct: ct);

        original.ReversedByVoucherId = reversal.Id;
        await db.SaveChangesAsync(ct);
        return reversal;
    }
}
