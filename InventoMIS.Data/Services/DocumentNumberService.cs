using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Allocates document numbers from per-book, per-type sequences (D-13), replacing legacy
/// global `MAX+1` (L-4). Must be called inside the document's own transaction so a rollback
/// releases the number's slot atomically with the document.
/// Format: PREFIX-FYSTART-NNNNN, e.g. "SAL-2083-00042". Voucher prefixes keep the legacy
/// letters (J/P/R/O) so migrated and new vouchers read alike.
/// </summary>
public class DocumentNumberService(AppDbContext db)
{
    public static class Prefixes
    {
        public const string Sale = "SAL";
        public const string Purchase = "PUR";
        public const string PurchaseOrder = "PO";
        public const string SalesReturn = "RET";
        public const string GodownTransfer = "TRF";
        public const string StockIssue = "ISS";
        public const string OpeningStock = "OPS";
        public const string PaymentIn = "RCV";
        public const string PaymentOut = "PAY";
        public const string JournalVoucher = "J";
        public const string PaymentVoucher = "P";
        public const string ReceiptVoucher = "R";
        public const string OpeningVoucher = "O";
    }

    public static string VoucherPrefix(VoucherType type) => type switch
    {
        VoucherType.Journal => Prefixes.JournalVoucher,
        VoucherType.Payment => Prefixes.PaymentVoucher,
        VoucherType.Receipt => Prefixes.ReceiptVoucher,
        VoucherType.OpeningBalance => Prefixes.OpeningVoucher,
        _ => throw new DomainRuleException($"Unknown voucher type {type}"),
    };

    public async Task<string> NextAsync(string prefix, int fiscalBookId, CancellationToken ct = default)
    {
        var sequence = await db.DocumentSequences
            .FirstOrDefaultAsync(s => s.DocumentType == prefix && s.FiscalBookId == fiscalBookId, ct);
        if (sequence is null)
        {
            sequence = new DocumentSequence { DocumentType = prefix, FiscalBookId = fiscalBookId };
            db.DocumentSequences.Add(sequence);
        }

        var number = sequence.NextNumber;
        sequence.NextNumber = number + 1;
        await db.SaveChangesAsync(ct);

        var book = await db.FiscalBooks.AsNoTracking().FirstAsync(b => b.Id == fiscalBookId, ct);
        var fyStart = book.FiscalYearLabel.Split('/')[0];
        return $"{prefix}-{fyStart}-{number:00000}";
    }
}
