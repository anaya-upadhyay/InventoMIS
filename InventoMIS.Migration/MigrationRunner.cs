using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;
using InventoMIS.Core.Trading;
using InventoMIS.Data;
using InventoMIS.Data.Identity;
using InventoMIS.Data.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InventoMIS.Migration;

/// <summary>
/// One-time legacy InventoryMIS (MySQL) → InventoMIS (SQLite) migration, following the rules
/// in docs/legacy-analysis.md §8. Tolerates both dump variants and missing code-only tables.
/// </summary>
public class MigrationRunner(
    ILegacySource source,
    AppDbContext db,
    UserManager<AppUser> userManager,
    PartyAccountService partyAccounts,
    ILogger<MigrationRunner> logger)
{
    private const int MigrationUserId = 1;

    // Legacy id → new id maps built as we go.
    private readonly Dictionary<int, int> _categoryMap = [];
    private readonly Dictionary<int, int> _subCategoryMap = [];
    private readonly Dictionary<int, int> _unitMap = [];
    private readonly Dictionary<int, int> _godownMap = [];
    private readonly Dictionary<int, int> _bankMap = [];
    private readonly Dictionary<int, int> _manufacturerMap = [];
    private readonly Dictionary<int, int> _customerCategoryMap = [];
    private readonly Dictionary<int, int> _customerRankMap = [];
    private readonly Dictionary<int, Customer> _customerMap = [];
    private readonly Dictionary<int, Supplier> _supplierMap = [];
    private readonly Dictionary<int, int> _headMap = [];          // legacy acheads.headId → Account.Id
    private readonly Dictionary<int, (Item Item, int LegacyGodownId)> _itemMap = [];
    private readonly List<string> _warnings = [];

    public string DefaultUserPassword { get; init; } = "ChangeMe@123";

    public async Task<List<string>> RunAsync()
    {
        await MigrateLookupsAsync();
        await MigratePartiesAsync();
        await MigrateChartOfAccountsAsync();
        await MigrateItemsAsync();
        await MigrateCompanyInfoAsync();
        await MigrateVouchersAsync();
        await MigrateOpeningStockAsync();
        await MigrateUsersAsync();
        return _warnings;
    }

    private void Warn(string message)
    {
        _warnings.Add(message);
        logger.LogWarning("{Message}", message);
    }

    // ---------- 1. Lookups ----------

    private async Task MigrateLookupsAsync()
    {
        foreach (var row in await source.ReadAsync("category"))
        {
            var entity = new Category { Name = row.Str("Category") ?? $"Category {row.Int("CATID")}" };
            db.Categories.Add(entity);
            await db.SaveChangesAsync();
            _categoryMap[row.Int("CATID")] = entity.Id;
        }

        foreach (var row in await source.ReadAsync("subcategory"))
        {
            if (!_categoryMap.TryGetValue(row.Int("CATID"), out var catId))
            {
                Warn($"subcategory {row.Int("SUBCATID")} references missing category {row.Int("CATID")}; skipped.");
                continue;
            }
            var entity = new SubCategory
            {
                Name = row.Str("SubCategory") ?? $"SubCategory {row.Int("SUBCATID")}",
                CategoryId = catId,
            };
            db.SubCategories.Add(entity);
            await db.SaveChangesAsync();
            _subCategoryMap[row.Int("SUBCATID")] = entity.Id;
        }

        foreach (var row in await source.ReadAsync("measurement"))
        {
            var name = row.Str("Unit") ?? $"Unit {row.Int("MEASUREID")}";
            var existing = await db.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Name == name);
            if (existing is null)
            {
                existing = new UnitOfMeasure { Name = name };
                db.UnitsOfMeasure.Add(existing);
                await db.SaveChangesAsync();
            }
            _unitMap[row.Int("MEASUREID")] = existing.Id;
        }

        foreach (var row in await source.ReadAsync("colors"))
        {
            var name = row.Str("Colors");
            if (name is not null && !await db.Colors.AnyAsync(c => c.Name == name))
                db.Colors.Add(new Color { Name = name });
        }
        await db.SaveChangesAsync();

        foreach (var row in await source.ReadAsync("godown"))
        {
            var name = row.Str("Godown") ?? $"Godown {row.Int("GoId")}";
            var existing = await db.Godowns.FirstOrDefaultAsync(g => g.Name == name);
            if (existing is null)
            {
                existing = new Godown { Name = name, Place = row.Str("Place") };
                db.Godowns.Add(existing);
                await db.SaveChangesAsync();
            }
            _godownMap[row.Int("GoId")] = existing.Id;
        }

        foreach (var row in await source.ReadAsync("bank"))
        {
            var name = row.Str("BankName") ?? $"Bank {row.Int("BankId")}";
            var existing = await db.Banks.FirstOrDefaultAsync(b => b.Name == name);
            if (existing is null)
            {
                var account = await partyAccounts.CreateUnderAsync(
                    SystemAccounts.BanksParent, name, MigrationUserId);
                existing = new Bank { Name = name, AccountId = account.Id };
                db.Banks.Add(existing);
                await db.SaveChangesAsync();
            }
            _bankMap[row.Int("BankId")] = existing.Id;
        }

        foreach (var row in await source.ReadAsync("bankdetails"))
        {
            if (!_bankMap.TryGetValue(row.Int("bankId"), out var bankId))
                continue;
            db.BankAccounts.Add(new BankAccount
            {
                BankId = bankId,
                HolderName = row.Str("acHolderName") ?? "?",
                AccountNumber = row.Str("acNumber") ?? "?",
            });
        }
        await db.SaveChangesAsync();

        foreach (var row in await source.ReadAsync("customercategory"))
        {
            var entity = new CustomerCategory
            {
                Name = row.Str("category") ?? $"Category {row.Int("categoryId")}",
                Description = row.Str("description"),
            };
            db.CustomerCategories.Add(entity);
            await db.SaveChangesAsync();
            _customerCategoryMap[row.Int("categoryId")] = entity.Id;
        }

        foreach (var row in await source.ReadAsync("customerrank"))
        {
            var entity = new CustomerRank
            {
                Name = row.Str("rank") ?? $"Rank {row.Int("rankId")}",
                Description = row.Str("description"),
            };
            db.CustomerRanks.Add(entity);
            await db.SaveChangesAsync();
            _customerRankMap[row.Int("rankId")] = entity.Id;
        }

        // Code-only table — most dumps won't have it (legacy-analysis §2.2).
        if (await source.TableExistsAsync("manufacturer"))
        {
            foreach (var row in await source.ReadAsync("manufacturer"))
            {
                var entity = new Manufacturer
                {
                    Name = row.Str("Manufacturer") ?? $"Manufacturer {row.Int("manufacturerId")}",
                    Phone = row.Str("bPhone"),
                    Street = row.Str("street"),
                    City = row.Str("city"),
                    Country = row.Str("country"),
                    Email = row.Str("email"),
                };
                db.Manufacturers.Add(entity);
                await db.SaveChangesAsync();
                _manufacturerMap[row.Int("manufacturerId")] = entity.Id;
            }
        }

        logger.LogInformation(
            "Lookups: {Cat} categories, {Sub} subcategories, {Units} units, {God} godowns, {Banks} banks.",
            _categoryMap.Count, _subCategoryMap.Count, _unitMap.Count, _godownMap.Count, _bankMap.Count);
    }

    // ---------- 2. Parties ----------

    private async Task MigratePartiesAsync()
    {
        foreach (var row in await source.ReadAsync("customers"))
        {
            var name = row.Str("CompanyName")
                ?? $"{row.Str("FName")} {row.Str("LName")}".Trim();
            if (string.IsNullOrEmpty(name))
                name = $"Customer {row.Int("CustomerID")}";
            var account = await partyAccounts.CreateUnderAsync(
                SystemAccounts.DebtorsParent, name, MigrationUserId);
            var entity = new Customer
            {
                CompanyName = name,
                FirstName = row.Str("FName"),
                LastName = row.Str("LName"),
                Contact1 = row.Str("Contact1"),
                Contact2 = row.Str("Contact2"),
                Address = row.Str("Address"),
                District = row.Str("District"),
                Email = row.Str("Email"),
                PanNo = NonZero(row.Str("PanNo")),
                VatNo = NonZero(row.Str("VatNo")),
                CategoryId = _customerCategoryMap.TryGetValue(row.Int("category"), out var c) ? c : null,
                RankId = _customerRankMap.TryGetValue(row.Int("rank"), out var r) ? r : null,
                // creditAmount is a code-only column; absent from both dumps (§2.2).
                CreditLimit = row.Has("creditAmount") ? row.Dec("creditAmount") : 0,
                AccountId = account.Id,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = MigrationUserId,
            };
            db.Customers.Add(entity);
            await db.SaveChangesAsync();
            _customerMap[row.Int("CustomerID")] = entity;
        }

        foreach (var row in await source.ReadAsync("suppliers"))
        {
            var name = row.Str("Company")
                ?? $"{row.Str("FName")} {row.Str("LName")}".Trim();
            if (string.IsNullOrEmpty(name))
                name = $"Supplier {row.Int("SUPPLIERID")}";
            var account = await partyAccounts.CreateUnderAsync(
                SystemAccounts.CreditorsParent, name, MigrationUserId);
            var entity = new Supplier
            {
                CompanyName = name,
                FirstName = row.Str("FName"),
                LastName = row.Str("LName"),
                JobTitle = row.Str("JobTitle"),
                BusinessPhone = row.Str("BPhone"),
                Mobile = row.Str("Mobile"),
                Street = row.Str("Street"),
                City = row.Str("City"),
                Country = row.Str("Country"),
                Email = row.Str("Email"),
                Notes = row.Str("Notes"),
                AccountId = account.Id,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = MigrationUserId,
            };
            db.Suppliers.Add(entity);
            await db.SaveChangesAsync();
            _supplierMap[row.Int("SUPPLIERID")] = entity;
        }

        foreach (var row in await source.ReadAsync("employee"))
        {
            var first = row.Str("fname") ?? $"Employee {row.Int("employeeid")}";
            var account = await partyAccounts.CreateUnderAsync(
                SystemAccounts.EmployeesParent,
                $"{first} {row.Str("lname")}".Trim(), MigrationUserId);
            db.Employees.Add(new Employee
            {
                FirstName = first,
                LastName = row.Str("lname"),
                Contact1 = row.Str("contact1"),
                Contact2 = row.Str("contact2"),
                Address = row.Str("address"),
                Email = row.Str("Email"),
                AccountId = account.Id,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = MigrationUserId,
            });
        }
        await db.SaveChangesAsync();

        logger.LogInformation("Parties: {Cust} customers, {Sup} suppliers migrated.",
            _customerMap.Count, _supplierMap.Count);

        static string? NonZero(string? value) => value is null or "0" ? null : value;
    }

    // ---------- 3. Chart of accounts ----------

    private async Task MigrateChartOfAccountsAsync()
    {
        // Seeded roots by legacy category id; Equity (subcat 2.3) is remapped per D-3.
        var roots = new Dictionary<int, Account>
        {
            [1] = await RootAsync(AccountType.Assets),
            [2] = await RootAsync(AccountType.Liabilities),
            [3] = await RootAsync(AccountType.Income),
            [4] = await RootAsync(AccountType.Expenses),
        };
        var equityRoot = await RootAsync(AccountType.Equity);

        // Level 2: acsubcategory (keyed by surrogate id).
        var subcatAccounts = new Dictionary<int, Account>();
        foreach (var row in await source.ReadAsync("acsubcategory"))
        {
            var catId = row.Int("catid");
            var isEquity = catId == 2 && row.Int("subcatid") == 3;
            var parent = isEquity ? equityRoot
                : roots.TryGetValue(catId, out var root) ? root : null;
            if (parent is null)
                continue;
            subcatAccounts[row.Int("id")] = await GetOrCreateChildAsync(
                parent, row.Str("subcatname") ?? $"SubCategory {row.Int("id")}", postable: false);
        }

        // Level 3: groups (keyed by surrogate id).
        var groupAccounts = new Dictionary<int, Account>();
        foreach (var row in await source.ReadAsync("groups"))
        {
            if (!subcatAccounts.TryGetValue(row.Int("subcatid"), out var parent))
                continue;
            groupAccounts[row.Int("id")] = await GetOrCreateChildAsync(
                parent, row.Str("groupName") ?? $"Group {row.Int("id")}", postable: false);
        }

        // Level 4: subgroups (keyed by surrogate id).
        var subgroupAccounts = new Dictionary<int, Account>();
        foreach (var row in await source.ReadAsync("subgroups"))
        {
            if (!groupAccounts.TryGetValue(row.Int("groupid"), out var parent))
                continue;
            subgroupAccounts[row.Int("id")] = await GetOrCreateChildAsync(
                parent, row.Str("subgroupName") ?? $"SubGroup {row.Int("id")}", postable: false);
        }

        // Party names so party heads map onto the party accounts made in step 2 (§8).
        var partyAccountsByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var customer in _customerMap.Values)
            partyAccountsByName.TryAdd(customer.CompanyName, customer.AccountId);
        foreach (var supplier in _supplierMap.Values)
            partyAccountsByName.TryAdd(supplier.CompanyName, supplier.AccountId);

        // Well-known heads map to seeded system accounts instead of duplicates (fixes L-11).
        var systemByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Cash In Hand"] = SystemAccounts.CashInHand,
            ["Sales"] = SystemAccounts.Sales,
            ["Purchases"] = SystemAccounts.Purchases,
        };

        // Level 5: acheads — the postable accounts vouchers reference.
        var created = 0;
        foreach (var row in await source.ReadAsync("acheads"))
        {
            var headId = row.Int("headId");
            var name = row.Str("acName") ?? $"Account {headId}";

            if (systemByName.TryGetValue(name, out var systemKey))
            {
                var systemAccount = await db.Accounts.FirstAsync(a => a.SystemKey == systemKey);
                _headMap[headId] = systemAccount.Id;
                continue;
            }
            if (partyAccountsByName.TryGetValue(name, out var partyAccountId))
            {
                _headMap[headId] = partyAccountId;
                continue;
            }

            // Parent: subgroup when set; otherwise resolve the group from the hierarchy
            // string "cat.subcat.group[.subgroup]" (legacy-analysis §4.11).
            Account? parent = null;
            if (subgroupAccounts.TryGetValue(row.Int("subgroupid"), out var bySubgroup))
                parent = bySubgroup;
            parent ??= await ResolveFromHierarchyAsync(row.Str("hierarchy"),
                roots, equityRoot, subcatAccounts, groupAccounts);
            if (parent is null)
            {
                if (roots.TryGetValue(FirstSegment(row.Str("hierarchy")), out var fallbackRoot))
                    parent = fallbackRoot;
                else
                {
                    Warn($"achead {headId} '{name}' has unresolvable hierarchy " +
                        $"'{row.Str("hierarchy")}'; placed under Assets.");
                    parent = roots[1];
                }
            }

            var account = await GetOrCreateChildAsync(parent, name, postable: true);
            _headMap[headId] = account.Id;
            created++;
        }

        logger.LogInformation("Chart of accounts: {Heads} heads mapped ({Created} new accounts).",
            _headMap.Count, created);

        async Task<Account> RootAsync(AccountType type) =>
            await db.Accounts.FirstAsync(a => a.ParentId == null && a.AccountType == type);

        static int FirstSegment(string? hierarchy) =>
            int.TryParse(hierarchy?.Split('.').FirstOrDefault(), out var v) ? v : 0;
    }

    private async Task<Account?> ResolveFromHierarchyAsync(
        string? hierarchy,
        Dictionary<int, Account> roots,
        Account equityRoot,
        Dictionary<int, Account> subcatAccounts,
        Dictionary<int, Account> groupAccounts)
    {
        // Hierarchy stores *local* sequence numbers, so we must re-walk the legacy tables.
        var parts = hierarchy?.Split('.') ?? [];
        if (parts.Length < 3
            || !int.TryParse(parts[0], out var catId)
            || !int.TryParse(parts[1], out var subcatLocal)
            || !int.TryParse(parts[2], out var groupLocal))
            return null;

        var subcatRow = (await source.ReadAsync("acsubcategory"))
            .FirstOrDefault(r => r.Int("catid") == catId && r.Int("subcatid") == subcatLocal);
        if (subcatRow is null)
            return null;
        if (groupLocal == 0)
            return subcatAccounts.GetValueOrDefault(subcatRow.Int("id"));

        var groupRow = (await source.ReadAsync("groups"))
            .FirstOrDefault(r => r.Int("subcatid") == subcatRow.Int("id")
                && r.Int("groupid") == groupLocal);
        return groupRow is null
            ? subcatAccounts.GetValueOrDefault(subcatRow.Int("id"))
            : groupAccounts.GetValueOrDefault(groupRow.Int("id"));
    }

    /// <summary>Reuses an existing same-named child (e.g. seeded "Current Assets"); else creates one.</summary>
    private async Task<Account> GetOrCreateChildAsync(Account parent, string name, bool postable)
    {
        var existing = await db.Accounts.FirstOrDefaultAsync(
            a => a.ParentId == parent.Id && a.Name == name);
        if (existing is not null)
            return existing;
        return await partyAccountsChildAsync(parent, name, postable);

        async Task<Account> partyAccountsChildAsync(Account p, string n, bool isPostable)
        {
            // Same local-sequence code scheme as PartyAccountService, without a system parent.
            var siblingCodes = await db.Accounts.Where(a => a.ParentId == p.Id)
                .Select(a => a.Code).ToListAsync();
            var next = siblingCodes.Select(c => int.TryParse(c.Split('.').Last(), out var v) ? v : 0)
                .DefaultIfEmpty(0).Max() + 1;
            var account = new Account
            {
                Name = n,
                Code = $"{p.Code}.{next}",
                AccountType = p.AccountType,
                ParentId = p.Id,
                IsPostable = isPostable,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = MigrationUserId,
            };
            db.Accounts.Add(account);
            await db.SaveChangesAsync();
            return account;
        }
    }

    // ---------- 4. Items ----------

    private async Task MigrateItemsAsync()
    {
        var colorRows = await source.ReadAsync("colordescription");
        var byCodeAndName = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        var usedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var merged = 0;

        foreach (var row in await source.ReadAsync("items"))
        {
            var legacyId = row.Int("ITEMID");
            var code = row.Str("ItemCode") ?? $"LEG-{legacyId}";
            var name = row.Str("ItemName") ?? $"Item {legacyId}";
            var mergeKey = $"{code}|{name}";

            // Legacy duplicated an item per godown (A-14): same code+name → one item.
            if (byCodeAndName.TryGetValue(mergeKey, out var existing))
            {
                _itemMap[legacyId] = (existing, row.Int("GodownId"));
                merged++;
            }
            else
            {
                if (!usedCodes.Add(code))
                {
                    var uniqueCode = $"{code}-{legacyId}";
                    Warn($"Item code '{code}' reused for a different item name; " +
                        $"item {legacyId} '{name}' gets code '{uniqueCode}'.");
                    code = uniqueCode;
                    usedCodes.Add(code);
                }
                var item = new Item
                {
                    Code = code,
                    Name = name,
                    GenericName = row.Str("GenericName") ?? row.Str("genericname"),
                    Description = row.Str("Description"),
                    CategoryId = _categoryMap.TryGetValue(row.Int("CatID"), out var c) ? c : null,
                    SubCategoryId = _subCategoryMap.TryGetValue(row.Int("SubCatID"), out var s) ? s : null,
                    ManufacturerId = _manufacturerMap.TryGetValue(row.Int("Manufacturer"), out var m) ? m : null,
                    UnitOfMeasureId = _unitMap.TryGetValue(row.Int("UnitOfMeasure"), out var u) ? u : null,
                    SizeRange = row.Str("SizeRange"),
                    UnitsPerCarton = row.IntOrNull("Pairs"),
                    DefaultCostPrice = row.Dec("PurchaseCost"),
                    DefaultSellingPrice = row.Dec("ActualCost"),
                    IsDiscontinued = row.Str("Discountinued") == "1",
                    CreatedAtUtc = DateTime.UtcNow,
                    CreatedByUserId = MigrationUserId,
                };
                db.Items.Add(item);
                await db.SaveChangesAsync();
                byCodeAndName[mergeKey] = item;
                _itemMap[legacyId] = (item, row.Int("GodownId"));
            }

            // Variants from colordescription for this legacy item id.
            var target = _itemMap[legacyId].Item;
            foreach (var colorRow in colorRows.Where(r => r.Int("ItemId") == legacyId))
            {
                var colorName = colorRow.Str("ItemColor") ?? "Default";
                if (!await db.ItemVariants.AnyAsync(
                        v => v.ItemId == target.Id && v.ColorName == colorName))
                {
                    db.ItemVariants.Add(new ItemVariant { ItemId = target.Id, ColorName = colorName });
                    await db.SaveChangesAsync();
                }
            }
        }

        logger.LogInformation("Items: {Count} legacy rows → {Unique} items ({Merged} merged per A-14).",
            _itemMap.Count, byCodeAndName.Count, merged);
    }

    // ---------- 5. Company info ----------

    private async Task MigrateCompanyInfoAsync()
    {
        var row = (await source.ReadAsync("companyinfo")).FirstOrDefault();
        if (row is null)
            return;
        var settings = await db.CompanySettings.FirstAsync();
        settings.CompanyName = row.Str("CompanyName") ?? settings.CompanyName;
        settings.Address = row.Str("Address");
        settings.PanNo = row.Str("PanNo") is "0" or null ? null : row.Str("PanNo");
        settings.VatNo = row.Str("VATNo") is "0" or null ? null : row.Str("VATNo");
        settings.DefaultVatPercent = row.Dec("VATPer", 13);
        settings.ContactDetails = row.Str("ContactDetails");
        var mode = row.Str("inventorytype") ?? row.Str("inventoryType");
        settings.InventoryMode = string.Equals(mode, "shoe", StringComparison.OrdinalIgnoreCase)
            ? InventoryMode.Shoe : InventoryMode.General;
        if (_godownMap.TryGetValue(row.Int("CurrGodown"), out var godownId))
            settings.CurrentGodownId = godownId;
        await db.SaveChangesAsync();
        logger.LogInformation("Company settings updated ('{Name}', mode {Mode}).",
            settings.CompanyName, settings.InventoryMode);
    }

    // ---------- 6. Vouchers ----------

    private async Task MigrateVouchersAsync()
    {
        var masters = await source.ReadAsync("journalmaster");
        if (masters.Count == 0)
        {
            logger.LogInformation("No legacy vouchers found.");
            return;
        }
        var details = (await source.ReadAsync("journaldetail"))
            .GroupBy(r => r.Str("voucherId") ?? "")
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var dates = masters.Select(m => m.Date("ADDate")).Where(d => d is not null)
            .Select(d => d!.Value.Date).ToList();
        var minDate = dates.Count > 0 ? dates.Min() : DateTime.Today;
        var maxDate = dates.Count > 0 ? dates.Max() : DateTime.Today;

        if (await db.FiscalBooks.AnyAsync(b =>
                b.StartDate <= maxDate && b.EndDate >= minDate && b.FiscalYearLabel != "LEGACY"))
            Warn("Legacy voucher dates overlap an existing fiscal book; " +
                "date-based book resolution may pick either book for that range.");

        var legacyBook = new FiscalBook
        {
            Name = "Legacy (migrated)",
            FiscalYearLabel = "LEGACY",
            StartDate = minDate,
            EndDate = maxDate,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = MigrationUserId,
        };
        db.FiscalBooks.Add(legacyBook);
        await db.SaveChangesAsync();

        var migrated = 0;
        var unbalanced = 0;
        var skipped = 0;
        var usedNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var master in masters)
        {
            var voucherId = master.Str("VoucherId");
            if (voucherId is null || !details.TryGetValue(voucherId, out var lines) || lines.Count == 0)
            {
                Warn($"Voucher '{voucherId}' has no detail lines; skipped.");
                skipped++;
                continue;
            }

            // Legacy data can contain duplicated voucher ids despite VoucherId being the PK
            // (seen in real dumps, e.g. 'O10' twice). Detail lines are keyed by voucher id, so
            // a second master would double-post the same lines — migrate the first, skip the rest.
            if (!usedNumbers.Add(voucherId))
            {
                Warn($"Duplicate legacy voucher id '{voucherId}'; duplicate master skipped " +
                    "(its lines are already attributed to the first copy).");
                skipped++;
                continue;
            }

            var voucher = new JournalVoucher
            {
                VoucherNumber = voucherId, // legacy J/P/R/O ids kept verbatim (§8)
                VoucherType = char.ToUpperInvariant(voucherId[0]) switch
                {
                    'P' => VoucherType.Payment,
                    'R' => VoucherType.Receipt,
                    'O' => VoucherType.OpeningBalance,
                    _ => VoucherType.Journal,
                },
                FiscalBookId = legacyBook.Id,
                VoucherDate = master.Date("ADDate")?.Date ?? minDate,
                Narration = master.Str("Narration"),
                IsSystemGenerated = false,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = MigrationUserId,
            };
            foreach (var line in lines)
            {
                if (!_headMap.TryGetValue(line.Int("ac_head"), out var accountId))
                {
                    Warn($"Voucher '{voucherId}' line references unknown head " +
                        $"{line.Str("ac_head")}; line skipped.");
                    continue;
                }
                voucher.Lines.Add(new JournalLine
                {
                    AccountId = accountId,
                    Particulars = line.Str("Particulars"),
                    Debit = Math.Round(line.Dec("DrAmt"), 2),
                    Credit = Math.Round(line.Dec("CrAmt"), 2),
                });
            }
            if (voucher.Lines.Count == 0)
            {
                skipped++;
                continue;
            }
            if (Math.Abs(voucher.TotalDebit - voucher.TotalCredit) > 0.01m)
            {
                // Migrated 1:1 per §8 — legacy float math produced these (L-5).
                Warn($"Voucher '{voucherId}' is unbalanced " +
                    $"(Dr {voucher.TotalDebit:0.00} / Cr {voucher.TotalCredit:0.00}); migrated as-is.");
                unbalanced++;
            }

            db.JournalVouchers.Add(voucher);
            migrated++;
            if (migrated % 500 == 0)
                await db.SaveChangesAsync();
        }
        await db.SaveChangesAsync();
        logger.LogInformation(
            "Vouchers: {Migrated} migrated into book '{Book}' ({Unbalanced} unbalanced, {Skipped} skipped).",
            migrated, legacyBook.Name, unbalanced, skipped);
    }

    // ---------- 7. Opening stock ----------

    private async Task MigrateOpeningStockAsync()
    {
        // Legacy computed stock on demand (§4.3); replay that formula per (item, color, godown)
        // and import positives as OpeningStock movements (§8; returns excluded to match the
        // numbers legacy displayed).
        var shoeMode = (await db.CompanySettings.FirstAsync()).InventoryMode == InventoryMode.Shoe;
        var stock = new Dictionary<(int LegacyItemId, string Color, int LegacyGodownId), decimal>();

        void Add(int itemId, string? color, int godownId, decimal qty)
        {
            var key = (itemId, (color ?? "Default").Trim(), godownId);
            stock[key] = stock.GetValueOrDefault(key) + qty;
        }

        foreach (var row in await source.ReadAsync("colordescription"))
        {
            var itemId = row.Int("ItemId");
            if (!_itemMap.TryGetValue(itemId, out var mapped))
                continue;
            var pairs = row.Dec("Pairs");
            var cartoons = row.Dec("Cartoons");
            var qty = shoeMode && cartoons > 0 ? cartoons * pairs : pairs;
            Add(itemId, row.Str("ItemColor"), mapped.LegacyGodownId, qty);
        }

        foreach (var row in await source.ReadAsync("purchasedetail"))
        {
            var itemId = row.Int("itemId");
            if (!_itemMap.TryGetValue(itemId, out var mapped))
                continue;
            var qty = row.Dec("qty");
            var cartoons = row.Dec("cartoons");
            var units = shoeMode && cartoons > 0 ? cartoons * qty : qty;
            Add(itemId, row.Str("Colors"), mapped.LegacyGodownId, units);
        }

        foreach (var row in await source.ReadAsync("salesdetail"))
        {
            var itemId = row.Int("ItemId");
            if (!_itemMap.TryGetValue(itemId, out var mapped))
                continue;
            Add(itemId, row.Str("Color"), mapped.LegacyGodownId, -row.Dec("Quantity"));
        }

        var transferMasters = (await source.ReadAsync("itemstransfermaster"))
            .ToDictionary(r => r.Int("transferId"));
        foreach (var row in await source.ReadAsync("itemstransferdetail"))
        {
            var itemId = row.Int("itemId");
            if (!_itemMap.TryGetValue(itemId, out _)
                || !transferMasters.TryGetValue(row.Int("transferid"), out var master))
                continue;
            var qty = row.Dec("qty");
            Add(itemId, row.Str("Color"), master.Int("transferFrom"), -qty);
            Add(itemId, row.Str("Color"), master.Int("transferTo"), qty);
        }

        // Collapse to merged items + new godowns, then post positives.
        var defaultGodownId = await db.Godowns.OrderBy(g => g.Id).Select(g => g.Id).FirstAsync();
        var currentBook = await db.FiscalBooks
            .Where(b => !b.IsClosed && b.FiscalYearLabel != "LEGACY")
            .OrderByDescending(b => b.StartDate).FirstAsync();
        var entry = new OpeningStockEntry
        {
            DocumentNumber = "OPS-LEGACY-1",
            EntryDate = DateTime.Today,
            FiscalBookId = currentBook.Id,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = MigrationUserId,
        };

        var negatives = 0;
        var posted = 0;
        foreach (var group in stock
                     .GroupBy(kv => (
                         _itemMap[kv.Key.LegacyItemId].Item,
                         kv.Key.Color,
                         GodownId: _godownMap.GetValueOrDefault(kv.Key.LegacyGodownId, defaultGodownId)))
                     .Select(g => (g.Key.Item, g.Key.Color, g.Key.GodownId, Qty: g.Sum(kv => kv.Value))))
        {
            if (group.Qty <= 0)
            {
                if (group.Qty < 0)
                {
                    Warn($"Computed legacy stock for {group.Item.Code} '{group.Color}' " +
                        $"is negative ({group.Qty}); skipped (legacy data inconsistency, §4.3).");
                    negatives++;
                }
                continue;
            }

            var variant = await db.ItemVariants.FirstOrDefaultAsync(
                v => v.ItemId == group.Item.Id && v.ColorName == group.Color);
            if (variant is null && group.Color != "Default")
            {
                variant = new ItemVariant { ItemId = group.Item.Id, ColorName = group.Color };
                db.ItemVariants.Add(variant);
                await db.SaveChangesAsync();
            }

            entry.Lines.Add(new OpeningStockLine
            {
                ItemId = group.Item.Id,
                ItemVariantId = variant?.Id,
                GodownId = group.GodownId,
                Quantity = group.Qty,
                UnitCost = group.Item.DefaultCostPrice,
            });
            db.StockTransactions.Add(StockTransaction.Create(
                group.Item.Id, variant?.Id, group.GodownId, StockMovementType.OpeningStock,
                group.Qty, DateTime.Today, MigrationUserId, entry.DocumentNumber,
                group.Item.DefaultCostPrice));
            posted++;
        }

        if (entry.Lines.Count > 0)
            db.OpeningStockEntries.Add(entry);
        await db.SaveChangesAsync();
        logger.LogInformation(
            "Opening stock: {Posted} positions posted as {Doc} ({Negatives} negative positions skipped).",
            posted, entry.DocumentNumber, negatives);
    }

    // ---------- 8. Users ----------

    private async Task MigrateUsersAsync()
    {
        var count = 0;
        foreach (var row in await source.ReadAsync("users"))
        {
            var userName = row.Str("Username");
            if (userName is null || await userManager.FindByNameAsync(userName) is not null)
                continue;

            // Legacy passwords are plaintext and are NOT migrated (§8) — everyone gets the
            // default password and must change it.
            var user = new AppUser
            {
                UserName = userName,
                Email = row.Str("Email"),
                FullName = userName,
                EmailConfirmed = true,
                MustChangePassword = true, // shared default password — must be changed
            };
            var result = await userManager.CreateAsync(user, DefaultUserPassword);
            if (!result.Succeeded)
            {
                Warn($"User '{userName}' could not be created: " +
                    string.Join("; ", result.Errors.Select(e => e.Description)));
                continue;
            }
            var role = row.Int("AuthId") == 1 ? AppRoles.Admin : AppRoles.Salesman;
            if (row.Int("AuthId") == 3)
                Warn($"User '{userName}' had legacy role Guest; mapped to Salesman.");
            await userManager.AddToRoleAsync(user, role);
            count++;
        }
        logger.LogInformation(
            "Users: {Count} migrated with the default password (change on first login!).", count);
    }
}
