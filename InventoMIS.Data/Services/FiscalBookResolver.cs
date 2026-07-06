using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>Resolves which open fiscal book a document date belongs to.</summary>
public class FiscalBookResolver(AppDbContext db)
{
    public async Task<FiscalBook> ResolveAsync(DateTime documentDate, CancellationToken ct = default)
    {
        var date = documentDate.Date;
        var book = await db.FiscalBooks
            .FirstOrDefaultAsync(b => b.StartDate <= date && b.EndDate >= date, ct)
            ?? throw new DomainRuleException(
                $"No fiscal book covers {date:yyyy-MM-dd}. Create the fiscal year first.");
        if (book.IsClosed)
            throw new DomainRuleException($"Fiscal book {book.FiscalYearLabel} is closed.");
        return book;
    }
}
