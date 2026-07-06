# InventoMIS

A modern rewrite of **InventoryMIS**, a legacy .NET Framework 4.0 WinForms inventory and
accounting system, as a web application on **.NET 10**. This is a rewrite, not a lift-and-shift:
the legacy app is the source of truth for schema and business rules, not for code style or
architecture.

Full history of decisions, extracted business rules, and known deviations from the legacy app
lives in [`docs/legacy-analysis.md`](docs/legacy-analysis.md) — read that before touching
accounting or stock logic.

## Status

Phases 0–3 of the rewrite are complete and verified: legacy analysis, the full module set
(Setups, Trading, Accounts, Reports), a migration tool proven against real production data, and
a self-contained distribution build. See [`docs/progress.md`](docs/progress.md) for the detailed
log and [`docs/improvements.html`](docs/improvements.html) for an honest postmortem — what broke,
why, and what I'd build next.

64/64 automated tests pass as of the last verified commit.

## Architecture

```
InventoMIS.slnx
├── InventoMIS.Api          ASP.NET Core Web API — all endpoints, auth policies, exporters
├── InventoMIS.Web          Blazor Web App (Interactive Server) + MudBlazor — the UI
├── InventoMIS.Core         Domain entities, enums, contracts. No EF, no ASP.NET dependencies.
├── InventoMIS.Data         EF Core DbContext, migrations, domain services, seeding
├── InventoMIS.Migration    Console tool: legacy MySQL/dump → InventoMIS SQLite
└── InventoMIS.Tests        xUnit tests over Core + Data (business rules, posting, reports)
```

**Stack:** ASP.NET Core Identity (cookie auth, roles), EF Core over SQLite (WAL mode, no
provider-specific SQL — PostgreSQL is a config change away), MudBlazor, ClosedXML for Excel
export, QuestPDF for PDF reports and invoices.

**Why two hosts.** The Api and Web projects are separate processes that share one SQLite file
and one ASP.NET Data Protection key ring (so a cookie issued by Web validates on Api). This
was a project requirement; for a single-shop deployment it's more moving parts than the app
strictly needs — see the postmortem for the tradeoff.

### Module map (mirrors the legacy screen inventory)

| Module | Covers |
|---|---|
| **Setups** | Items (with color/size variants), categories, units, customers, suppliers, godowns, banks, employees, manufacturers |
| **Trading** | Purchases, purchase orders, sales/billing, sales returns, payments (with invoice allocation), stock list, godown transfers, issues, opening stock |
| **Accounts** | Chart of accounts, journal entries, ledger, opening balances, trial balance, P&L, balance sheet, budgets, fiscal book close/carry-forward |
| **Reports** | Stock, sales, purchases, purchase orders, product-wise sales, aging (receivables/payables), godown transfers, location-wise parties — each exportable to Excel and PDF |
| **Administration** | Users, roles, company settings |

Every stock movement and every accounting posting is transactional. Debit/credit balance is
enforced server-side before a voucher can be saved — the legacy app only checked this
client-side over floating-point numbers, which is one of several defects documented and
deliberately not carried forward (see `legacy-analysis.md` §5–7).

## Running it locally

Requires the **.NET 10 SDK**.

```bash
# from the repo root, in two terminals
dotnet run --project InventoMIS.Api    # http://localhost:5109
dotnet run --project InventoMIS.Web    # http://localhost:5081
```

Both hosts apply pending EF Core migrations and seed the database (roles, a default admin
account, system chart-of-accounts, base lookups) automatically on first run. Open
`http://localhost:5081` and sign in:

```
username: admin
password: Admin@123
```

You'll be forced to change this password on first login — that's intentional, not a bug.

Data lives in `./data/inventomis.db` (plus its `-wal`/`-shm` files) and `./data/keys/` relative
to wherever you run the hosts from. This directory is git-ignored; back it up, don't commit it.

### Running the tests

```bash
dotnet test
```

### Migrating from the legacy InventoryMIS database

```bash
dotnet run --project InventoMIS.Migration -- --dump "path\to\legacy_dump.sql" --data-dir ".\data"
```

Also supports `--mysql "<connection string>"` for a live legacy database. Full details,
including what gets mapped and what warnings to expect, are in
[`docs/migration.md`](docs/migration.md).

### Building a distributable

```powershell
.\publish.ps1
```

Produces a self-contained `publish\` folder (Api, Web, and the migration tool, each with the
.NET runtime bundled — nothing needs to be installed on the target machine) with launcher
scripts and a plain-English README. Details in [`docs/deployment.md`](docs/deployment.md).

## Documentation index

| Doc | What's in it |
|---|---|
| [`docs/legacy-analysis.md`](docs/legacy-analysis.md) | Extracted legacy schema, business rules, every deliberate deviation from legacy behavior, and why |
| [`docs/progress.md`](docs/progress.md) | Phase-by-phase build log, what's done, what's open |
| [`docs/migration.md`](docs/migration.md) | How to run the legacy → InventoMIS data migration |
| [`docs/deployment.md`](docs/deployment.md) | How to build and ship the self-contained distribution |
| [`docs/improvements.html`](docs/improvements.html) | Postmortem: defects shipped and why, decisions worth revisiting, prioritized roadmap |

## A note on the legacy app

The original InventoryMIS (WinForms, MySQL, Office Interop for Excel) lives in a sibling
directory and is kept only as a reference for schema and behavior. Nothing in this repository
depends on it at runtime.
