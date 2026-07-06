using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Auto-creates ledger accounts for parties, mirroring legacy behavior (§4.11) where every
/// customer/supplier/employee/bank got an acheads row — but under stable system parents
/// (SystemKey) instead of name lookups (fixes L-11).
/// </summary>
public class PartyAccountService(AppDbContext db)
{
    /// <summary>Creates a postable account under the given system parent; returns its id.</summary>
    public async Task<Account> CreateUnderAsync(
        string parentSystemKey, string accountName, int userId, CancellationToken ct = default)
    {
        var parent = await db.Accounts.FirstOrDefaultAsync(a => a.SystemKey == parentSystemKey, ct)
            ?? throw new DomainRuleException($"System account '{parentSystemKey}' is missing.");

        // Next local sequence under this parent — the legacy acId concept, per parent.
        var siblingCodes = await db.Accounts
            .Where(a => a.ParentId == parent.Id)
            .Select(a => a.Code)
            .ToListAsync(ct);
        var next = siblingCodes
            .Select(c => c.Split('.').Last())
            .Select(s => int.TryParse(s, out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

        var account = new Account
        {
            Name = accountName,
            Code = $"{parent.Code}.{next}",
            AccountType = parent.AccountType,
            ParentId = parent.Id,
            IsPostable = true,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);
        return account;
    }
}
