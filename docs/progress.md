# InventoMIS — Progress Log

## Phase 0 — Reverse-engineering (DONE)

- [x] Read legacy source (`Common\`, all `Views\`, both SQL dumps, note files).
- [x] Extracted complete schema: 39 tables from dumps + 5 code-only tables
      (`manufacturer`, `generics`, `itemsbonus`, `itemsextend`, `itemsprice`) and the
      code-only `customers.creditAmount` column.
- [x] Extracted business rules: stock computation model, purchase/sales voucher postings,
      voucher numbering (`J/P/R/O` prefixes), 5-level chart of accounts with hierarchy codes,
      trial balance / P&L / balance sheet derivations, BS↔AD calendar conversion.
- [x] Wrote `docs/legacy-analysis.md` (the rewrite contract): schema, rules, 14 legacy defects
      not to replicate, 14 ambiguities with chosen interpretations, 14 design deviations,
      migration notes.

### Open questions about legacy behavior (interpretations chosen, see legacy-analysis §6)
- Sales-return restocking & refund posting (A-3) — implemented per interpretation; confirm with user.
- Medical inventory mode is out of scope (A-7) — confirm.
- Item-per-godown merge strategy for migration (A-14).

## Phase 1 — Foundation (DONE)

- [x] Solution `InventoMIS.slnx` (+ 5 projects) on .NET 10 (SDK 10.0.301); EF Core 10.0.9,
      MudBlazor 9.6.0. Vulnerable transitive packages pinned (SQLitePCLRaw ≥ 3.0.3,
      Microsoft.OpenApi 2.x patched — note: 3.x breaks the AspNetCore OpenAPI generator).
- [x] Core domain entities per legacy-analysis §7: Account tree + system-account keys,
      JournalVoucher/Line with `EnsureBalanced()`, StockTransaction ledger with signed
      movement types, Item/ItemVariant, trading documents (purchase/sales/returns/transfers/
      issues/opening stock), Payment + allocations, FiscalBook/DocumentSequence/Budget,
      NepaliCalendarConverter (+ NepaliDate value type).
- [x] Data project: `AppDbContext` (IdentityDbContext with int keys), decimal(18,2)
      convention, Restrict-by-default delete behavior with explicit parent→line cascades,
      configurations/indexes, `InitialCreate` migration (applies cleanly), idempotent seeder
      (roles Admin/Salesman, admin user from config, system chart of accounts, units, default
      godown, company settings, current BS fiscal book, calendar BS 2020–2090).
- [x] Auth architecture: Web issues the Identity cookie (`.InventoMIS.Auth`, login/logout are
      static-SSR form → minimal endpoints); API validates the same cookie via shared Data
      Protection key ring (`data/keys`) + `SetApplicationName("InventoMIS")`; Web's typed
      `InventoApiClient` forwards the cookie with a DelegatingHandler. API has a fallback
      authenticated-user policy + `AdminOnly` policy.
- [x] Both hosts share one SQLite file (`data/inventomis.db`, path from `Data:Directory`
      config, relative to content root); WAL + busy_timeout applied at startup; both hosts
      run migrate+seed (idempotent).
- [x] Web: MudBlazor themed (`Theme/InventoTheme.cs`), Bootstrap removed, MainLayout with
      appbar/drawer, NavMenu with the 8 module groups (Administration group Admin-only),
      login page, dashboard proving API round-trip.
- [x] Verified: `dotnet build` clean (0 warnings), migration applies, both hosts run;
      `/health` 200 anon; `/api/me` 401 anon / 200 with cookie (admin+role); login POST
      302 + cookie; `/` 302→login anon, 200 authenticated. 28/28 tests pass.
- [x] Tests: voucher balancing invariants, stock movement signs, Nepali calendar
      (chain-consistency test caught a real bug in the legacy dump: BS 2051 m3 was 31,
      corrected to 32; anchors + full-year round-trip verified).

### Notes / decisions
- Dev URLs: API http://localhost:5109, Web http://localhost:5081 (Web's `Api:BaseUrl` config).
- Default admin: `admin` / `Admin@123` (override via `Seed:AdminPassword`); forced password
  change on first login is a Phase 2 item.
- `.slnx` is the .NET 10 solution format (there is no `.sln` file).

## Phase 2 — Modules (IN PROGRESS)
Order: Setups → Inventory & trading → Accounts → Reports.

### 2.0 Shared infrastructure (DONE)
- [x] `Data/Services`: `DocumentNumberService` (per-book/per-type sequences, format
      `PREFIX-FYSTART-NNNNN`, legacy `J/P/R/O` voucher letters preserved),
      `JournalPostingService` (only write path for vouchers: balance, postable-account,
      open-book, in-book-date checks; immutable postings with `ReverseAsync`),
      `StockService` (balance queries + `PostMovementAsync` with non-negative enforcement),
      `PartyAccountService` (auto ledger accounts under system parents).
- [x] `Core/Contracts`: wire DTOs shared by Api + Web. FluentValidation in Api
      (+ `DomainRuleException` → 422 handler; validation problems → 400).
- [x] Tests: posting service (7) and stock service (6) against in-memory SQLite via `TestDb`.

### 2.1 Setups module (DONE)
- [x] API: `/api/setups/*` — categories/subcategories/units/colors (generic name-lookup CRUD),
      godowns, manufacturers, customer-categories/ranks, banks (+ ledger account) and
      bank-accounts, customers/suppliers/employees (auto ledger account in a transaction,
      deactivate-not-delete), items with variant reconciliation (variants with stock are
      deactivated, never deleted; unique code enforced). `/api/admin/*` — company settings and
      user management (create/reset password/toggle active), Admin policy.
- [x] Web pages: setups/{categories, units, colors, godowns, manufacturers, banks, customers,
      suppliers, employees, items}, admin/{users, company}. Reusable `LookupCrudPage`
      component; MudDataGrid lists; dialog editors for customers/suppliers/items.
      Note MudBlazor 9 API: `CommittedItemChanges` returns `DataGridEditFormAction`;
      `ShowMessageBoxAsync` (not `ShowMessageBox`).
- [x] Verified end-to-end (curl against running hosts): category/unit CRUD; customer create
      → ledger account auto-created under Debtors; item create with 2 variants; duplicate item
      code → 400; bank create → account under Banks; Salesman role gets 403 on `/api/admin/*`
      but 200 on setups (L-3 fixed). 41/41 tests green. Dev DB reset after smoke test.

### 2.2 Inventory & trading (IN PROGRESS)
- [x] Services (Data/Services): `PurchaseService` (doc + PurchaseIn stock + Dr Purchases/Cr
      Supplier voucher + optional immediate payment, one transaction), `SalesService`
      (availability-checked SaleOut + Dr Customer/Cr Sales + cash/cheque receipts via
      PaymentService + credit-limit policy Warn/Block), `SalesReturnService` (restock +
      damage write-off + Dr Sales Returns/Cr Customer, capped at sold qty),
      `PaymentService` (In/Out, allocations validated against party and outstanding,
      Receipt/Payment vouchers, `GetCustomerOutstandingAsync`), `GodownTransferService`,
      `StockIssueService`, `OpeningStockService`, `PurchaseOrderService` (partial receipts
      → PurchaseIn), `FiscalBookResolver`. `Core/Contracts/TradingContracts.cs` DTOs.
- [x] Tests: 10 trading-rule tests (51/51 green) incl. rollback-on-insufficient-stock,
      credit limit Block vs Warn, duplicate receiptNo, return-beyond-sold, over-allocation.
- [x] API endpoints (`Endpoints/TradingEndpoints.cs`): /api/purchases, /api/purchase-orders
      (+ /receive), /api/sales, /api/sales-returns, /api/payments (+ customer-outstanding),
      /api/inventory/{stock, transfers, issues, opening-stock}.
- [x] Web pages: sales/invoices (billing with MudAutocomplete item/customer pickers, live line
      math matching server, cash/cheque split, credit display), purchases/invoices (cartons ×
      units-per-carton entry, pay-now option), purchases/orders (place + receive-outstanding),
      sales/returns (per-line return/damage against an invoice), payments/in + payments/out
      (on-account with outstanding balance display), inventory/{stock, transfers (availability
      grid), issues, opening-stock}.
- [x] Verified E2E over HTTP: purchase PUR-2082-00001 (20 in, cash payment posted), sale
      SAL-2082-00001 (8 out, 500 cash receipt), oversell → 422, stock=12, outstanding=700;
      FY book auto-resolved to BS 2082/83. Dev DB reset afterwards.
- [x] MudBlazor 9 gotchas fixed and worth remembering: column attr is `Editable` (not
      IsEditable), tabs padding is `TabPanelsClass` (not PanelClass), autocomplete change hook
      via `@bind-Value:after`, shared components need their namespace in _Imports.razor
      (RZ10012 otherwise renders them as plain HTML). Build is 0 warnings.
- [ ] Browser click-through of the new pages (only API-level verification done so far).

### 2.3 Accounts module (DONE)
- [x] Services: `AccountingReportService` (trial balance / ledger with running balance / P&L /
      balance sheet — all book- and date-filtered unlike legacy; balance sheet includes the
      unclosed current-period result so it always balances, per A-11), `FiscalBookService`
      (create book from BS start year; close = zero income/expenses to Retained Earnings +
      carry real balances into the next book as an `O` voucher — legacy had neither, D-9).
- [x] API (`Endpoints/AccountingEndpoints.cs`): /api/accounting/{accounts (tree + create under
      parent with inherited type + local-sequence code), vouchers (list/detail/post/reverse),
      ledger, trial-balance, profit-loss, balance-sheet, budgets (upsert + actuals), books
      (create/close — Admin only)}.
- [x] Pages: accounts/{chart (MudTreeView + create), journal + opening-balances (shared entry
      page with live Dr=Cr guard), ledger ("x Dr"/"x Cr"/"NILL" running balance like legacy),
      trial-balance, profit-loss, balance-sheet (negatives in parentheses, current-period
      result line), budgets (budget vs actual variance), books (create + close & carry
      forward with confirmation)}.
- [x] Tests: 5 statement/close tests (56/56 green) — TB balanced with exact per-account
      figures, ledger running balance, P&L netting, BS equation, close→carry-forward with
      closed-book posting rejected. EF note: intermediate record-ctor projections don't
      compose (grouping must happen in the same translated query).
- [x] E2E smoke: manual voucher J-2082-00001 posted via API; unbalanced voucher → 422;
      trial balance endpoint returns balanced totals. Dev DB reset afterwards.

### Fix: dead navigation menu (2026-07-05)
User-reported: after login only login/logout worked. Cause: `@rendermode InteractiveServer`
was set per page, so the **layout** (drawer, nav groups) rendered as static SSR — no click
handlers. Fix: render mode moved to the root (`<Routes @rendermode="InteractiveServer" />` in
App.razor) and all per-page/per-component `@rendermode` directives removed (redeclaring a mode
inside an interactive tree throws). Verified in a real browser (preview tools): drawer toggle,
nav-group expand, page navigation, add-unit round trip, delete-with-dialog. `.claude/launch.json`
(workspace root) now defines both hosts for browser verification.

### 2.4 Reports module (DONE)
- [x] Generic pipeline: every report produces a `ReportTable` (Core/Contracts/ReportContracts),
      built by `ReportService` (Data), rendered three ways by shared exporters in the Api —
      JSON (web grid), XLSX (`ExcelReportExporter`, ClosedXML), PDF (`PdfReportExporter`,
      QuestPDF Community license, branded header/zebra rows/totals/page numbers, landscape
      when >5 columns).
- [x] All 8 legacy reports: stock, sales, purchases, purchase orders, product-wise sales
      (fixes legacy GROUP BY Price bug), receivables/payables **aging with 0-30/31-60/61-90/90+
      buckets** (legacy stub, now real: outstanding = invoice − allocations − return credits),
      godown transfers (line level), location-wise parties (district → customers with
      outstanding; legacy stub).
- [x] Single endpoint `/api/reports/{key}?from&to&godownId&partyKind&format=json|xlsx|pdf`;
      single Web page `/reports/{key}` with per-report filters and Excel/PDF download buttons
      (direct API links — the auth cookie is host-scoped so it rides along; revisit if hosts
      ever split domains).
- [x] Tests: 5 report tests (61/61 green) — aging buckets incl. paid-invoice exclusion and
      supplier side, product aggregation per item, stock totals, unknown key → 422.
- [x] Verified: all 8 keys return 200 JSON with real data; XLSX magic bytes + content checked;
      PDF visually inspected (branded, correct figures); /reports/sales page renders table +
      totals + working export links in the browser.

## Phase 3 — Migration & distribution (IN PROGRESS)

### 3.1 Migration utility (DONE) — see docs/migration.md
- [x] `InventoMIS.Migration` console tool with **two source modes**: live MySQL
      (MySqlConnector) or a phpMyAdmin/mysqldump **.sql dump parsed directly** (custom
      tokenizer: quoted strings, backslash + doubled-quote escapes, NULLs, multi-statement
      accumulation) — no MySQL install required.
- [x] Full §8 mapping: lookups, parties (+ledger accounts), 5-level chart → account tree
      (Equity remap, system-account tagging, party-head mapping, hierarchy-string resolution),
      items merged per A-14 with variant union, vouchers 1:1 into a "Legacy (migrated)" book
      (legacy numbers kept), computed stock (§4.3) → OPS-LEGACY-1 opening movements,
      companyinfo, users with forced default password (AuthId→role map).
- [x] Robust against real legacy rot found during verification: duplicated PK voucher ids
      (first kept, rest skipped — lines would double-post), 72 unbalanced vouchers (migrated
      1:1 per §8, warned), 6 negative computed stock positions (skipped, warned), zero-dates,
      yyyyMMddHHmmss date strings. All warnings written to `migration-report.txt`.
- [x] Verified end-to-end with the full production dump (inventory_subh_sep_23.sql):
      295 customers / 14 suppliers / 1,032 items / 3,092 vouchers / 1,733 stock positions
      (68,248 units), then the actual app was booted against the migrated DB (env-overridden
      data dir): login, stock list, trial balance (275 accounts), legacy voucher drill-down
      (J27016 → Dr employee / Cr seeded Cash In Hand) all correct. 64/64 tests green
      (3 new dump-parser tests).
- [x] Incidental API fix: voucher list with missing fiscalBookId now returns 400, not 500.

### 3.2 Self-contained publish profile (DONE) — see docs/deployment.md
- [x] `publish.ps1` builds a single self-contained folder (win-x64, ~360 MB): api\, web\,
      migration\, shared data\, Start/Stop-InventoMIS.bat launchers, end-user README.txt.
      Zero prerequisites on the target machine (no runtime, no MySQL, no Office).
- [x] Launcher starts each exe with its own working directory (content root) so the shared
      `../data` resolution and Data Protection key ring line up; ports via ASPNETCORE_URLS.
- [x] Verified by running the **published** binaries: health, login, authenticated dashboard,
      cookie-authenticated API call, PDF export, and DB+keys created in publish\data. The
      bundled migration exe runs standalone. Shipped data folder reset to empty afterwards.

**The original project brief is now fully delivered (Phases 0–3).** Remaining work is
optional hardening (see below).

## Hardening (IN PROGRESS)

### Nepali (BS) dates in the UI (DONE)
- [x] `NepaliDateService` (Data): process-cached wrapper over the tested Core converter;
      registered in both hosts. `ToBsString` ("21/03/2083", legacy format) and `ToBsLong`
      ("21 Ashadh 2083"); returns null gracefully outside the seeded BS table.
- [x] `BsDate.razor` shared component (caption hint, `Class` overridable); added beside the
      date pickers on all 9 entry pages (sales, returns, purchases, POs, transfers, issues,
      opening stock, payments, journal/opening balances) and today's AD+BS date in the app bar.
- [x] Verified in browser: app bar "BS: 21 Ashadh 2083", picker hint "BS: 21/03/2083".

### Sales invoice printing (DONE)
- [x] `InvoicePdfExporter` (Api, QuestPDF) — replaces legacy SalesPrint.cs: company header,
      invoice number, AD date + "Miti (BS)", billed-to block, salesperson, line table,
      subtotal/bill-discount/grand-total, paid + credit balance, signature blocks.
- [x] Endpoint `GET /api/sales/{id}/invoice.pdf`; PDF button per row on the Sales List tab
      (direct API link, cookie-authenticated).
- [x] Verified: PDF downloaded and visually inspected (correct figures incl. BS date
      21/03/2083 for 2026-07-05, paid 1,000 / credit 2,000); button renders with correct href.
      64/64 tests green.

### Password change + forced first-login change (DONE)
- [x] `AppUser.MustChangePassword` (+ `AddMustChangePassword` migration). Set true when:
      admin seeds (new installs), migration-tool users, admin creates a user, admin resets a
      password. Cleared on successful change.
- [x] Web: `/account/change-password` page (static SSR form → POST
      `/account/change-password-submit`; changing password + refreshing the sign-in cookie
      needs the HTTP request). Guard in MainLayout redirects flagged users to the page before
      any other screen (change page uses EmptyLayout so it can't loop). Key icon in the app
      bar for self-service.
- [x] Gotcha fixed: the POST endpoint originally shared the page's route →
      AmbiguousMatchException (component pages also accept POST); endpoint renamed.
- [x] Verified E2E: new user → login → redirected with "must set a new password" notice;
      wrong-current and mismatch branches show their errors; successful change unlocks the
      app; old password rejected, new one works.
- Note: existing databases created before this migration keep MustChangePassword=false for
  their users (column default) — only new seeds/resets/migrations set it.

### Payment allocation UI (DONE)
- [x] API: `GET /api/payments/open-invoices?partyKind&partyId` — invoices with outstanding
      > 0, oldest first (customer view also nets off return credits).
- [x] Payments page: picking a party loads its open invoices into an allocation table
      (total / paid / outstanding / allocate amount), "Auto-allocate (oldest first)" + Clear,
      live Allocated / On-account totals, post blocked when allocations exceed the amount.
- [x] Verified via API *and* by driving the UI in the browser: receipt of 800 with 500
      allocated (300 on account) → outstanding 2,000→1,500; then UI auto-allocate of 1,500 →
      outstanding 0.00, open-invoices table empty; over-allocation → 422. Receipt trail
      RCV-2082-00001..3 shows amount/allocated per receipt. 64/64 tests green.

### Still open (task #15 remainder)
- [ ] Full browser click-through of every page with realistic data.
- [ ] Item/customer photo upload; dashboard KPIs.

## Self-critique / roadmap
See **docs/improvements.html** — postmortem of the five shipped defects (with root causes),
design decisions to revisit (two-host architecture, purchases-to-expense P&L gap, no
void/amend flow, stock-balance recomputation, BS dates read-only), and a prioritized
P0–P2 roadmap (git+CI first).
