# InventoMIS

InventoMIS is a rewrite of a legacy .NET Framework 4.0 WinForms inventory and accounting
system called InventoryMIS, built fresh on .NET 10 as a web application. It is a full
rewrite, not a lift and shift. The legacy application was used as the source of truth for
the database schema and business rules, not for code style or architecture.

## What this app does

InventoMIS covers the same ground as the original InventoryMIS: inventory management,
purchasing, sales and billing, accounting, and reporting for a small or mid sized trading
business. It also adds things the legacy app never had, including transactional stock
movements, server side enforcement of debit and credit balance on every accounting voucher,
role based access control, hashed passwords, audit trails, and reports that export to Excel
and PDF.

The project also ships two supporting tools:

- A migration tool that reads an existing legacy MySQL database, or a SQL dump file exported
  from one, and imports it into InventoMIS. It maps the old schema onto the new one, carries
  over stock and account balances, and prints a report of anything it could not map cleanly.
- A self-contained publish profile that packages the whole app, including the .NET runtime,
  so it can be copied to a machine with nothing installed and run directly.

## Architecture

The solution is split into six projects:

```
InventoMIS.slnx
├── InventoMIS.Api          ASP.NET Core Web API, all endpoints, auth policies, exporters
├── InventoMIS.Web          Blazor Web App (Interactive Server) with MudBlazor, the UI
├── InventoMIS.Core         Domain entities, enums, contracts, no EF or ASP.NET dependencies
├── InventoMIS.Data         EF Core DbContext, migrations, domain services, seeding
├── InventoMIS.Migration    Console tool that imports the legacy database
└── InventoMIS.Tests        xUnit tests over Core and Data
```

Stack: ASP.NET Core Identity for cookie authentication and roles, EF Core over SQLite in WAL
mode with no provider-specific SQL (so a later move to PostgreSQL is mostly configuration),
MudBlazor for the UI, ClosedXML for Excel export, and QuestPDF for PDF reports and invoices.

The Api and Web projects run as two separate processes that share one SQLite database file
and one ASP.NET Data Protection key ring, so a login cookie issued by Web also validates on
Api. That split was a project requirement. For a single shop running on one machine it adds
more moving parts than the app strictly needs, but it leaves the door open for other clients
to call the same API later.

### Modules

| Module | Covers |
|---|---|
| Setups | Items with color and size variants, categories, units, customers, suppliers, godowns, banks, employees, manufacturers |
| Trading | Purchases, purchase orders, sales and billing, sales returns, payments with invoice allocation, stock list, godown transfers, issues, opening stock |
| Accounts | Chart of accounts, journal entries, ledger, opening balances, trial balance, profit and loss, balance sheet, budgets, fiscal book close and carry forward |
| Reports | Stock, sales, purchases, purchase orders, product wise sales, aging for receivables and payables, godown transfers, location wise parties, each exportable to Excel and PDF |
| Administration | Users, roles, company settings |

Every stock movement and every accounting posting runs inside a database transaction, and a
voucher cannot be saved unless its debits equal its credits, checked on the server rather
than in the browser. That fixes one of the legacy application's more serious flaws: it only
checked balance on the client side, using floating point numbers, so an unbalanced voucher
could slip through.

## Running it locally

You need the .NET 10 SDK.

Start both hosts, each in its own terminal, from the repository root:

```
dotnet run --project InventoMIS.Api
dotnet run --project InventoMIS.Web
```

Api listens on http://localhost:5109 and Web on http://localhost:5081. Both apply any pending
EF Core migrations and seed the database (roles, a default admin account, the system chart of
accounts, base lookup data) the first time they run, so no separate setup step is needed.

Open http://localhost:5081 and sign in with:

```
username: admin
password: Admin@123
```

You will be forced to change this password right after logging in. That is intentional, not
a bug.

The database and its supporting files live under `./data`, relative to wherever you launch
the hosts from: `inventomis.db`, its `-wal` and `-shm` files, and a `keys` folder holding the
Data Protection encryption keys. This folder is not committed to the repository. Back it up
if it holds real data, and never commit it.

### Running the tests

```
dotnet test
```

### Migrating data from the legacy InventoryMIS database

If you have an existing legacy database, either a live MySQL server or a SQL dump file
exported from one, run the migration tool once before using InventoMIS for real:

```
dotnet run --project InventoMIS.Migration -- --dump "path\to\legacy_dump.sql" --data-dir ".\data"
```

Use `--mysql "<connection string>"` instead of `--dump` to read from a live legacy database
rather than a dump file. The tool maps customers, suppliers, items, stock balances, chart of
accounts, and journal vouchers from the old schema onto the new one, then prints a report of
anything it could not map cleanly, such as duplicate keys or unbalanced vouchers carried over
from the old system. Both showed up in testing against real production data, so the tool is
built to handle them rather than fail on them.

### Building a distributable copy

```
.\publish.ps1
```

This produces a self-contained publish folder holding the Api, the Web app, and the migration
tool, each bundled with its own copy of the .NET runtime. Nothing needs to be installed on
the machine you copy it to. The folder includes launcher scripts and a short README aimed at
whoever runs the app day to day, not at a developer.

## A note on the legacy app

The original InventoryMIS (WinForms, MySQL, Office Interop for Excel export) lives in a
sibling directory and is kept only as a reference for schema and behavior. Nothing in this
repository depends on it at runtime.
