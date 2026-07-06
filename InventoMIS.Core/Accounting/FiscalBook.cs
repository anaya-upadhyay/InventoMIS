using InventoMIS.Core.Common;

namespace InventoMIS.Core.Accounting;

/// <summary>
/// Legacy acbook, made functional (D-9): closing a book carries balances forward into opening
/// vouchers of the next book and posts net profit to Retained Earnings.
/// </summary>
public class FiscalBook : AuditableEntity
{
    public required string Name { get; set; }
    /// <summary>Nepali fiscal year label, e.g. "2081/2082".</summary>
    public required string FiscalYearLabel { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool IsClosed { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
}

/// <summary>
/// Per-book, per-document-type number sequences (D-13), replacing legacy global MAX+1 (L-4).
/// Allocation happens inside the document's save transaction.
/// </summary>
public class DocumentSequence : Entity
{
    /// <summary>E.g. "SAL", "PUR", "PO", "RET", "TRF", "PAY", "J", "P", "R", "O".</summary>
    public required string DocumentType { get; set; }
    public int FiscalBookId { get; set; }
    public FiscalBook? FiscalBook { get; set; }
    public int NextNumber { get; set; } = 1;
}

/// <summary>Budget per account and fiscal book (D-11). Legacy form was an empty stub.</summary>
public class Budget : AuditableEntity
{
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public int FiscalBookId { get; set; }
    public FiscalBook? FiscalBook { get; set; }
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
}
