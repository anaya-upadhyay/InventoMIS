namespace InventoMIS.Core.Contracts;

// ---- Chart of accounts ----

public record AccountNodeDto(
    int Id, string Code, string Name, string AccountType, int? ParentId,
    bool IsPostable, bool IsSystem, bool IsActive, List<AccountNodeDto> Children);

public record CreateAccountRequest(string Name, int ParentId, bool IsPostable);

public record AccountLookupDto(int Id, string Code, string Name, string AccountType);

// ---- Journal ----

public record JournalLineRequest(int AccountId, decimal Debit, decimal Credit, string? Particulars);

public record CreateJournalVoucherRequest(
    string VoucherType, // Journal | Payment | Receipt | OpeningBalance
    DateTime VoucherDate,
    string? Narration,
    List<JournalLineRequest> Lines);

public record VoucherSummaryDto(
    int Id, string VoucherNumber, string VoucherType, DateTime VoucherDate,
    decimal TotalDebit, string? Narration, bool IsSystemGenerated,
    string? SourceDocumentNumber, bool IsReversed);

public record VoucherDetailDto(
    int Id, string VoucherNumber, string VoucherType, DateTime VoucherDate,
    string? Narration, string? SourceDocumentNumber, bool IsReversed,
    List<VoucherLineDto> Lines);

public record VoucherLineDto(
    int AccountId, string AccountCode, string AccountName,
    string? Particulars, decimal Debit, decimal Credit);

// ---- Ledger & statements ----

public record LedgerRowDto(
    DateTime Date, string VoucherNumber, string? Particulars,
    decimal Debit, decimal Credit, decimal RunningBalance);

public record TrialBalanceRowDto(
    int AccountId, string Code, string Name, decimal Debit, decimal Credit);

public record TrialBalanceDto(
    List<TrialBalanceRowDto> Rows, decimal TotalDebit, decimal TotalCredit);

public record StatementLineDto(int AccountId, string Code, string Name, decimal Amount);

public record ProfitAndLossDto(
    List<StatementLineDto> Income, List<StatementLineDto> Expenses,
    decimal TotalIncome, decimal TotalExpenses, decimal NetProfit);

public record BalanceSheetDto(
    List<StatementLineDto> Assets, List<StatementLineDto> Liabilities,
    List<StatementLineDto> Equity, decimal TotalAssets, decimal TotalLiabilities,
    decimal TotalEquity, decimal CurrentPeriodResult);

// ---- Budgets & books ----

public record BudgetDto(
    int Id, int AccountId, string? AccountName, int FiscalBookId, decimal Amount,
    decimal ActualAmount, string? Notes);

public record SaveBudgetRequest(int AccountId, int FiscalBookId, decimal Amount, string? Notes);

public record FiscalBookDto(
    int Id, string Name, string FiscalYearLabel, DateTime StartDate, DateTime EndDate,
    bool IsClosed);

public record CreateFiscalBookRequest(int NepaliStartYear);
