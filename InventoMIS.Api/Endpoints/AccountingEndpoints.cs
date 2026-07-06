using InventoMIS.Api.Infrastructure;
using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Data;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Api.Endpoints;

public static class AccountingEndpoints
{
    public static void MapAccountingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/accounting");

        // ---- Chart of accounts ----
        group.MapGet("/accounts", async (AppDbContext db, bool postableOnly = false) =>
        {
            var accounts = await db.Accounts.AsNoTracking()
                .OrderBy(a => a.Code).ToListAsync();
            if (postableOnly)
            {
                return Results.Ok(accounts.Where(a => a.IsPostable && a.IsActive)
                    .Select(a => new AccountLookupDto(a.Id, a.Code, a.Name, a.AccountType.ToString()))
                    .ToList());
            }

            // Build the tree client-side friendly.
            var lookup = accounts.ToDictionary(
                a => a.Id,
                a => new AccountNodeDto(a.Id, a.Code, a.Name, a.AccountType.ToString(),
                    a.ParentId, a.IsPostable, a.SystemKey != null, a.IsActive, []));
            var roots = new List<AccountNodeDto>();
            foreach (var node in lookup.Values.OrderBy(n => n.Code))
            {
                if (node.ParentId is { } pid && lookup.TryGetValue(pid, out var parent))
                    parent.Children.Add(node);
                else
                    roots.Add(node);
            }
            return Results.Ok(roots);
        });

        group.MapPost("/accounts", async (
            CreateAccountRequest request, AppDbContext db, PartyAccountService accounts,
            HttpContext http) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["Name"] = ["Name is required."] });
            var parent = await db.Accounts.FindAsync(request.ParentId);
            if (parent is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["ParentId"] = ["Parent account does not exist."] });

            // Reuse the local-sequence code generation used for party accounts.
            var siblingCodes = await db.Accounts.Where(a => a.ParentId == parent.Id)
                .Select(a => a.Code).ToListAsync();
            var next = siblingCodes.Select(c => c.Split('.').Last())
                .Select(s => int.TryParse(s, out var n) ? n : 0)
                .DefaultIfEmpty(0).Max() + 1;

            var account = new Account
            {
                Name = request.Name.Trim(),
                Code = $"{parent.Code}.{next}",
                AccountType = parent.AccountType,
                ParentId = parent.Id,
                IsPostable = request.IsPostable,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = http.User.GetUserId(),
            };
            db.Accounts.Add(account);
            await db.SaveChangesAsync();
            return Results.Created($"/api/accounting/accounts/{account.Id}",
                new AccountLookupDto(account.Id, account.Code, account.Name,
                    account.AccountType.ToString()));
        });

        // ---- Vouchers / journal ----
        group.MapGet("/vouchers", async (AppDbContext db, int? fiscalBookId, string? type) =>
        {
            // A missing required query parameter would otherwise surface as a 500 through
            // the exception middleware; validate explicitly for a clean 400.
            if (fiscalBookId is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["fiscalBookId"] = ["fiscalBookId is required."] });
            var query = db.JournalVouchers.AsNoTracking()
                .Where(v => v.FiscalBookId == fiscalBookId);
            if (Enum.TryParse<VoucherType>(type, out var vt))
                query = query.Where(v => v.VoucherType == vt);
            var vouchers = await query
                .OrderByDescending(v => v.VoucherDate).ThenByDescending(v => v.Id)
                .Take(500)
                .Select(v => new VoucherSummaryDto(
                    v.Id, v.VoucherNumber, v.VoucherType.ToString(), v.VoucherDate,
                    v.Lines.Sum(l => l.Debit), v.Narration, v.IsSystemGenerated,
                    v.SourceDocumentNumber, v.ReversedByVoucherId != null))
                .ToListAsync();
            return Results.Ok(vouchers);
        });

        group.MapGet("/vouchers/{id:int}", async (int id, AppDbContext db) =>
        {
            var voucher = await db.JournalVouchers
                .Include(v => v.Lines).ThenInclude(l => l.Account)
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == id);
            return voucher is null
                ? Results.NotFound()
                : Results.Ok(new VoucherDetailDto(
                    voucher.Id, voucher.VoucherNumber, voucher.VoucherType.ToString(),
                    voucher.VoucherDate, voucher.Narration, voucher.SourceDocumentNumber,
                    voucher.ReversedByVoucherId != null,
                    voucher.Lines.Select(l => new VoucherLineDto(
                        l.AccountId, l.Account!.Code, l.Account.Name,
                        l.Particulars, l.Debit, l.Credit)).ToList()));
        });

        group.MapPost("/vouchers", async (
            CreateJournalVoucherRequest request, JournalPostingService posting,
            FiscalBookResolver books, HttpContext http) =>
        {
            if (!Enum.TryParse<VoucherType>(request.VoucherType, out var type))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                    { ["VoucherType"] = ["Unknown voucher type."] });
            var book = await books.ResolveAsync(request.VoucherDate);
            var voucher = await posting.PostAsync(
                type, book.Id, request.VoucherDate,
                request.Lines.Select(l => new JournalPostingService.LineSpec(
                    l.AccountId, l.Debit, l.Credit, l.Particulars)).ToList(),
                http.User.GetUserId(), request.Narration);
            return Results.Created($"/api/accounting/vouchers/{voucher.Id}",
                new { voucher.Id, voucher.VoucherNumber });
        });

        group.MapPost("/vouchers/{id:int}/reverse", async (
            int id, JournalPostingService posting, HttpContext http) =>
        {
            var reversal = await posting.ReverseAsync(id, http.User.GetUserId());
            return Results.Ok(new { reversal.Id, reversal.VoucherNumber });
        });

        // ---- Ledger & statements ----
        group.MapGet("/ledger", async (
            AccountingReportService reports, int accountId, int fiscalBookId,
            DateTime? from, DateTime? to) =>
            await reports.LedgerAsync(accountId, fiscalBookId, from, to));

        group.MapGet("/trial-balance", async (
            AccountingReportService reports, int fiscalBookId, DateTime? asOf) =>
            await reports.TrialBalanceAsync(fiscalBookId, asOf));

        group.MapGet("/profit-loss", async (
            AccountingReportService reports, int fiscalBookId, DateTime? from, DateTime? to) =>
            await reports.ProfitAndLossAsync(fiscalBookId, from, to));

        group.MapGet("/balance-sheet", async (
            AccountingReportService reports, int fiscalBookId, DateTime? asOf) =>
            await reports.BalanceSheetAsync(fiscalBookId, asOf));

        // ---- Budgets ----
        group.MapGet("/budgets", async (AppDbContext db, AccountingReportService reports,
            int fiscalBookId) =>
        {
            var budgets = await db.Budgets.Include(b => b.Account).AsNoTracking()
                .Where(b => b.FiscalBookId == fiscalBookId).ToListAsync();
            var trialBalance = await reports.TrialBalanceAsync(fiscalBookId);
            var actuals = trialBalance.Rows.ToDictionary(
                r => r.AccountId, r => r.Debit - r.Credit);
            return budgets.Select(b => new BudgetDto(
                b.Id, b.AccountId, b.Account?.Name, b.FiscalBookId, b.Amount,
                Math.Abs(actuals.GetValueOrDefault(b.AccountId)), b.Notes)).ToList();
        });

        group.MapPost("/budgets", async (
            SaveBudgetRequest request, AppDbContext db, HttpContext http) =>
        {
            var existing = await db.Budgets.FirstOrDefaultAsync(
                b => b.AccountId == request.AccountId && b.FiscalBookId == request.FiscalBookId);
            if (existing is null)
            {
                db.Budgets.Add(new Budget
                {
                    AccountId = request.AccountId,
                    FiscalBookId = request.FiscalBookId,
                    Amount = request.Amount,
                    Notes = request.Notes,
                    CreatedAtUtc = DateTime.UtcNow,
                    CreatedByUserId = http.User.GetUserId(),
                });
            }
            else
            {
                existing.Amount = request.Amount;
                existing.Notes = request.Notes;
                existing.ModifiedAtUtc = DateTime.UtcNow;
                existing.ModifiedByUserId = http.User.GetUserId();
            }
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---- Fiscal books ----
        group.MapGet("/books", async (AppDbContext db) =>
            await db.FiscalBooks.AsNoTracking().OrderByDescending(b => b.StartDate)
                .Select(b => new FiscalBookDto(
                    b.Id, b.Name, b.FiscalYearLabel, b.StartDate, b.EndDate, b.IsClosed))
                .ToListAsync());

        group.MapPost("/books", async (
            CreateFiscalBookRequest request, FiscalBookService service, HttpContext http) =>
        {
            var book = await service.CreateAsync(request.NepaliStartYear, http.User.GetUserId());
            return Results.Created($"/api/accounting/books/{book.Id}",
                new FiscalBookDto(book.Id, book.Name, book.FiscalYearLabel,
                    book.StartDate, book.EndDate, book.IsClosed));
        }).RequireAuthorization("AdminOnly");

        group.MapPost("/books/{id:int}/close", async (
            int id, int targetBookId, FiscalBookService service, HttpContext http) =>
        {
            await service.CloseAsync(id, targetBookId, http.User.GetUserId());
            return Results.NoContent();
        }).RequireAuthorization("AdminOnly");
    }
}
