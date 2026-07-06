using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Trading;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Godown transfer — unlike legacy (§4.9, transfers logged but stock never moved), posts
/// TransferOut/TransferIn pairs with availability enforced on the source godown.
/// </summary>
public class GodownTransferService(
    AppDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    FiscalBookResolver books)
{
    public async Task<GodownTransfer> CreateAsync(
        CreateTransferRequest request, int userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new DomainRuleException("A transfer needs at least one line.");
        if (request.FromGodownId == request.ToGodownId)
            throw new DomainRuleException("Source and destination godown must differ.");
        foreach (var id in new[] { request.FromGodownId, request.ToGodownId })
        {
            if (!await db.Godowns.AnyAsync(g => g.Id == id && g.IsActive, ct))
                throw new DomainRuleException($"Godown {id} not found or inactive.");
        }

        var book = await books.ResolveAsync(request.TransferDate, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var transfer = new GodownTransfer
        {
            DocumentNumber = await numbers.NextAsync(
                DocumentNumberService.Prefixes.GodownTransfer, book.Id, ct),
            TransferDate = request.TransferDate.Date,
            FromGodownId = request.FromGodownId,
            ToGodownId = request.ToGodownId,
            FiscalBookId = book.Id,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        transfer.Lines.AddRange(request.Lines.Select(l => new GodownTransferLine
        {
            ItemId = l.ItemId,
            ItemVariantId = l.ItemVariantId,
            Quantity = l.Quantity,
        }));
        db.GodownTransfers.Add(transfer);
        await db.SaveChangesAsync(ct);

        foreach (var line in transfer.Lines)
        {
            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, transfer.FromGodownId,
                StockMovementType.TransferOut, line.Quantity, transfer.TransferDate, userId,
                transfer.DocumentNumber), ct);
            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, transfer.ToGodownId,
                StockMovementType.TransferIn, line.Quantity, transfer.TransferDate, userId,
                transfer.DocumentNumber), ct);
        }

        await tx.CommitAsync(ct);
        return transfer;
    }
}

/// <summary>Stock issue (write-out without sale); legacy IssueForm was an empty stub.</summary>
public class StockIssueService(
    AppDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    FiscalBookResolver books)
{
    public async Task<StockIssue> CreateAsync(
        CreateIssueRequest request, int userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new DomainRuleException("An issue needs at least one line.");
        var book = await books.ResolveAsync(request.IssueDate, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var issue = new StockIssue
        {
            DocumentNumber = await numbers.NextAsync(
                DocumentNumberService.Prefixes.StockIssue, book.Id, ct),
            IssueDate = request.IssueDate.Date,
            GodownId = request.GodownId,
            IssuedToEmployeeId = request.IssuedToEmployeeId,
            Purpose = request.Purpose,
            FiscalBookId = book.Id,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        issue.Lines.AddRange(request.Lines.Select(l => new StockIssueLine
        {
            ItemId = l.ItemId,
            ItemVariantId = l.ItemVariantId,
            Quantity = l.Quantity,
        }));
        db.StockIssues.Add(issue);
        await db.SaveChangesAsync(ct);

        foreach (var line in issue.Lines)
        {
            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, issue.GodownId,
                StockMovementType.IssueOut, line.Quantity, issue.IssueDate, userId,
                issue.DocumentNumber), ct);
        }

        await tx.CommitAsync(ct);
        return issue;
    }
}

/// <summary>
/// Opening stock (legacy OldStockEntryForm abused ordermaster/orderdetail, A-5).
/// Posts OpeningStock movements; GL opening balances are entered separately in Accounts.
/// </summary>
public class OpeningStockService(
    AppDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    FiscalBookResolver books)
{
    public async Task<OpeningStockEntry> CreateAsync(
        CreateOpeningStockRequest request, int userId, CancellationToken ct = default)
    {
        if (request.Lines.Count == 0)
            throw new DomainRuleException("An opening stock entry needs at least one line.");
        var book = await books.ResolveAsync(request.EntryDate, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var entry = new OpeningStockEntry
        {
            DocumentNumber = await numbers.NextAsync(
                DocumentNumberService.Prefixes.OpeningStock, book.Id, ct),
            EntryDate = request.EntryDate.Date,
            FiscalBookId = book.Id,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        entry.Lines.AddRange(request.Lines.Select(l => new OpeningStockLine
        {
            ItemId = l.ItemId,
            ItemVariantId = l.ItemVariantId,
            GodownId = l.GodownId,
            Quantity = l.Quantity,
            UnitCost = l.UnitCost,
        }));
        db.OpeningStockEntries.Add(entry);
        await db.SaveChangesAsync(ct);

        foreach (var line in entry.Lines)
        {
            await stock.PostMovementAsync(StockTransaction.Create(
                line.ItemId, line.ItemVariantId, line.GodownId,
                StockMovementType.OpeningStock, line.Quantity, entry.EntryDate, userId,
                entry.DocumentNumber, line.UnitCost), ct);
        }

        await tx.CommitAsync(ct);
        return entry;
    }
}
