# Migrating a legacy InventoryMIS database into InventoMIS

The `InventoMIS.Migration` console tool imports a legacy InventoryMIS (MySQL) database into a
fresh InventoMIS SQLite database, following the mapping contract in `legacy-analysis.md` §8.

## Sources

You can migrate from either:

1. **A `.sql` dump file** (phpMyAdmin / mysqldump export) — no MySQL installation needed:

   ```
   dotnet run --project InventoMIS.Migration -- --dump "path\to\inventory_dump.sql" --data-dir ".\data"
   ```

2. **A live MySQL server**:

   ```
   dotnet run --project InventoMIS.Migration -- --mysql "Server=localhost;Database=inventory;Uid=root;Pwd=yourpwd" --data-dir ".\data"
   ```

Options:

| Option | Meaning |
|---|---|
| `--data-dir <dir>` | Target directory for `inventomis.db` (default `./data`). Refused if it already contains items/vouchers, unless `--force`. |
| `--default-password <pwd>` | Password given to every migrated user (default `ChangeMe@123`). |
| `--force` | Migrate into a non-empty database anyway. |

Point it at the same `data` directory the Api/Web hosts use (`Data:Directory` in their
appsettings) and the app serves the migrated data immediately.

## What gets migrated

| Legacy | New | Notes |
|---|---|---|
| category / subcategory / measurement / colors / godown / bank(+details) / customercategory / customerrank / manufacturer* | Matching setup tables | *code-only table; skipped when absent |
| customers / suppliers / employee | Parties **with ledger accounts** under Debtors / Creditors / Employee Advances | `creditAmount`* column honored when present |
| accategory…acheads (5-level chart) | Account tree | Shareholders Equity (2.3) remapped to the Equity type (D-3). "Cash In Hand", "Sales", "Purchases" map to the seeded system accounts; party-named heads map to the party accounts. Unresolvable hierarchies land under their category root (warned). |
| journalmaster / journaldetail | Journal vouchers, **1:1**, in a separate "Legacy (migrated)" fiscal book | Legacy voucher ids (J/P/R/O…) kept as voucher numbers. Unbalanced legacy vouchers (float math, unchecked opening entries — defects L-5/L-6) are migrated as-is and listed in the report. Duplicated voucher ids (seen in real dumps) keep the first copy only. |
| items + colordescription | Items + variants | Per-godown duplicate items merged by code+name (A-14); reused codes for different items get a `-<id>` suffix (warned). |
| computed stock (§4.3 formula: opening ± purchases/sales/transfers per item/color/godown) | One `OPS-LEGACY-1` opening-stock entry + OpeningStock ledger movements, dated migration day | Negative computed positions (legacy inconsistencies) are skipped and warned. |
| companyinfo | Company settings | Inventory mode, VAT %, current godown mapped. |
| users | Identity users | Plaintext legacy passwords are **not** migrated; everyone gets the default password. AuthId 1→Admin, 2/3→Salesman (Guest downgrade warned). |

## Output

- `inventomis.db` (+ WAL files) in the data directory.
- `migration-report.txt` beside it, listing every warning (unbalanced vouchers, skipped
  duplicates, negative stock, code collisions). **Review it before going live.**

## Verified against real data

The tool was validated by migrating `inventory_subh_sep_23.sql` (the full legacy production
dump): 295 customers, 14 suppliers, 1,032 items, 3,092 vouchers, 1,733 stock positions —
then serving that database with the InventoMIS app: stock list, trial balance, ledger, voucher
drill-down, and reports all render the migrated figures.
