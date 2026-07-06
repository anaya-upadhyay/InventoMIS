# InventoryMIS Legacy Analysis — Contract for the InventoMIS Rewrite

**Status:** Phase 0 deliverable. This document is the contract for the rewrite: the extracted
database schema, the business rules as actually implemented by the legacy code, the defects we
deliberately do NOT replicate, and every place where InventoMIS knowingly deviates from legacy
behavior.

**Sources analyzed** (at `D:\Projects from AI tools\InventoryMIS`):

- `inventory_MBT_23_Sept.sql` (schema + seed data, shoe-shop deployment, phpMyAdmin dump, Sep 2015)
- `inventory_subh_sep_23.sql` (schema + full data, second deployment)
- All non-designer C# sources in `InventoryMIS\Common\` and `InventoryMIS\Views\` (~17k LOC)
- Note files in repo root: `Updates in InventoryMIS.txt`, `voucherPurchase.txt`,
  `update Inventory IMPORTANT.txt`, `drop tables of inventory.txt`
- `App.config` (connection string `SERVER=localhost;DATABASE=inventory;UID=root;…`)

---

## 1. Legacy architecture snapshot

- .NET Framework 4.0 WinForms; MySQL 5.5 via Connector/NET 6.6.6; all SQL is string-concatenated
  (SQL-injection-prone throughout) executed through `common.GetDataTable(...)`.
- Global mutable session state in static `common` class: `userId`, `userName`,
  `userauthentication` (role name), `currentPassword` (plaintext!), `myBookId` (fiscal book,
  effectively hardcoded `"1"`), `currentGodown`, `myInventory` (inventory mode), `myNepaliDate`.
- Single-row `companyinfo` table drives company identity, VAT %, logo, **inventory mode**
  (`general` | `shoe` | `medical`) and current godown.
- Dual calendar: every document stores a Nepali BS date (`varchar(10)`, `DD/MM/YYYY`) AND an AD
  datetime. Conversion is table-driven via `calendar` (BS years 2020–2080, days per month).
- Excel export via Office COM Interop (`Common\Export.cs`); printing via `Common\PrintDGV.cs` /
  `SalesPrint.cs`.
- ID generation is `SELECT IFNULL(MAX(id),0)+1` everywhere (race-prone); some tables also declare
  `AUTO_INCREMENT` but the code never relies on it.
- Transactions: `Sales`, `PurchaseForm`, `Purchase` (orders), `SalesReturnForm`, `GodownTransfer`,
  `NewItem` wrap their writes in a `MySqlTransaction`. `JournalEntry`, `OpeningBalanceEntry`,
  setups, and `OldStockEntryForm` do **not** (each statement auto-commits).

---

## 2. Database schema

### 2.1 Schema source-of-truth rules

The two dumps differ slightly and the code expects columns/tables that exist in **neither** dump
(the production DBs were ALTERed after the dumps were taken). Reconciliation rule used in this
document and for the Phase 3 migrator:

1. Where the dumps disagree, the **MBT dump** wins (it matches the code paths, e.g. 15-column
   `orderdetail` with `ColorId`/`GodownId`, `purchasedetail` with `Cartoons`/`Colors`).
2. Where the code references columns/tables missing from both dumps, the **code** wins; these are
   flagged **[code-only]** below and the migrator must tolerate their absence.

### 2.2 Tables (39 in dumps + 5 code-only)

Legend: PK = primary key. All money columns are `float` or `decimal(10,2)`; all BS dates are
`varchar(10)`.

#### Accounting

| Table | Columns (key ones) | Notes |
|---|---|---|
| `accategory` | `catId` PK, `catName` | Fixed seed: 1=Assets, 2=Liabilities, 3=Income, 4=Expenses |
| `acsubcategory` | `id` PK, `catid`, `subcatid` (local seq per cat), `subcatname`, `bookId` | Seed: Current/Fixed/Other Assets; Current/Long-term Liabilities; Shareholders Equity; Admin Expenses/Misc/Purchase/Loss; Profit/Sales/Inventory |
| `groups` | `id` PK, `subcatid`, `groupid` (local seq), `groupName`, `bookId` | Level 3 of COA |
| `subgroups` | `id` PK, `groupid`, `subgroupid` (local seq), `subgroupName`, `bookId` | Level 4 of COA |
| `acheads` | `headId` PK (global), `subgroupid`, `acId` (local seq per subgroup), `acName`, `bookId` (default 1), `hierarchy` varchar(20) | Level 5 (postable account). `hierarchy` = `cat.subcat.group.subgroup` path (account code = `hierarchy + '.' + acId`). `subgroupid=0` means the head hangs directly off a group. |
| `journalmaster` | `VoucherId` varchar(10) PK, `VoucherType` varchar(20), `BSDate`, `ADDate` datetime, `TransCount`, `TotalDr` float, `TotalCr` float, `userId`, `bookId` (default 1), `Narration` | Voucher header |
| `journaldetail` | `id` PK, `voucherId` varchar(20), `ac_head` varchar(20) — **stores `acheads.headId` as string**, `Particulars`, `DrAmt` float, `CrAmt` float | Voucher lines |
| `acbook` | `id` PK, `bookName`, `address`, `fiscalYear` varchar(10) "YYYY/YYYY", `panNo`, `startDate` BS, `endDate` BS, `userId` | Fiscal-year book. Creation UI exists but its INSERT is commented out — only book 1 ever exists. |

#### Trading documents

| Table | Columns | Notes |
|---|---|---|
| `salesmaster` | `SALESID` PK, `SalesDate` datetime, `SalesDateNP`, `CustomerID`, `TotalAmt`, `Discount`, `Tax`, `ServiceCharge`, `GrandTotal`, `TenderAmt`, `ReturnAmt`, `PaymentType`, `CashAmt`, `CreditAmt`, `BankId`, `ChequeNo`, `ChequeAmt`, `SalesPerson`, `receiptNo`, `VoucherNos` varchar(100) (MBT only) | `PaymentType` is always written as literal `'T O P'`. `ServiceCharge`, `TenderAmt`, `ReturnAmt` are schema-only (never written by current code). `VoucherNos` = comma list of journal voucher ids created by the sale. |
| `salesdetail` | (MBT) `detailId` PK, `SALESID`, `ItemId`, `Color`, `SizeRange`, `Price` decimal, `Quantity`, `CarryingCost`, `Discount`, `Tax` | Per-line amounts; subh dump lacks detailId/CarryingCost/Discount/Tax (older). |
| `salesreturnmaster` | `returnId` PK, `salesId`, `receiptNo`, `returnDateNP`, `returnDateEN` datetime, `userId` | |
| `salesreturndetail` | `detailId`, `returnId`, `itemId`, `Colors`, `returnQty`, `damageQty` | `damageQty` recorded but never processed further |
| `purchasemaster` | `purchaseId` PK, `dateNP`, `dateEN` datetime, `supplierId`, `totalAmount`, `discount`, `grandTotal`, `hasPaid` tinyint, `paymentAmount`, `voucherNos` varchar(50) | Single payment field; no partial-payment history |
| `purchasedetail` | `detailId` PK, `purchaseId`, `itemId`, `description`, `measureId`, `qty`, `carryingCost` decimal(5,2), `costPrice`, `sellPrice`, `discount`, `tax`, `cartoons`, `Colors`, + (MBT) `ColorId`, `GodownId` | In shoe mode a line's pair quantity = `cartoons * qty` (qty = pairs per cartoon) |
| `ordermaster` | `ORDERID` PK, `DateOfOrder` datetime, `OrderDateNP`, `ItemCount`, `ORDEREDBY`, `RECEIVEDBY` | Purchase orders AND old-stock entries (dual use, see §6.7) |
| `orderdetail` | `ORDERID`, `ItemId`, `MeasureId`, `Quantity`, `CostPrice`, `SellingPrice`, `EstimatedDeliveryDate`, `DeliveryDateNP`, `HasArrived` bit, `ArrivalDate`, `ArrivalDateNP`, `ExpiryDate`, `ExpiryNP`, + (MBT) `ColorId`, `GodownId` | |
| `itemstransfermaster` | `transferId` PK, `transferDateNP`, `transferDateEN` datetime, `transferFrom` (GoId), `transferTo` (GoId), `userId` | |
| `itemstransferdetail` | `detailId` PK, `transferid`, `itemId`, `Color`, `qty` | |

#### Inventory master data

| Table | Columns | Notes |
|---|---|---|
| `items` | `ITEMID` PK, `ItemCode`, `ItemName`, `CatID`, `SubCatID`, `Manufacturer` (id), `UnitOfMeasure` (MeasureId), `Quantity`, `PurchaseCost`, `ActualCost`, `Discountinued` bit [sic], `ColorDescription` (int, = `colordescription.DescriptionId`), `PicLocation`, `Description`, `EnteredDate`, `EnteredBy`, `CreatedDateNP`, `GodownId`, `RoomNo`, `Cartoons`, `Pairs`, `SizeRange`, `GenericName`/`genericname`, `MfdBy`/`msdby` | One row per item **per godown**. In shoe mode `Quantity` is ignored; stock derives from `colordescription`. |
| `colordescription` | `DescriptionId` (shared per item, NOT unique), `ItemId`, `ItemColor`, `Cartoons`, `Pairs` | Per-color opening stock. Shoe: pairs-per-cartoon × cartoons; General: `Pairs` only. No PK! |
| `category` | `CATID` PK, `Category` | |
| `subcategory` | `SUBCATID` PK, `SubCategory`, `CATID` | |
| `measurement` | `MEASUREID` PK, `Unit` | |
| `colors` | `ColorId`, `Colors` | No PK declared |
| `itempicture` | `PicId`, `ItemId`, `Color`, `ImageLocation` | Images are files under `StartupPath\Pics\` |
| `godown` | `GoId` PK-ish (no constraint), `Godown`, `Place` | Warehouse |
| `taxmethod` | `TAXID` PK, `CatId`, `SubCatId`, `TaxPercent` | Written by setups; unused elsewhere |
| `valuationmethod` | `VALID` PK, `CatId`, `SubCatId`, `Method` | Schema-only; no valuation logic exists |

#### Parties & admin

| Table | Columns | Notes |
|---|---|---|
| `customers` | `CustomerID` PK, `CompanyName`, `FName`, `LName`, `Contact1`, `Contact2`, `Address`, `Email`, `PicLocation`, `EnteredBy`, `EnteredDate`, `PanNo`, `VatNo`, `CitizenLocation`, `category` (customercategory), `rank` (customerrank), `District`, **`creditAmount` [code-only]** | Creating a customer auto-creates an `acheads` row (a debtor ledger account) |
| `customercategory` | `categoryId` PK, `category`, `description` | |
| `customerrank` | `rankId` PK, `rank`, `description` | |
| `suppliers` | `SUPPLIERID` PK, `Company`, `FName`, `LName`, `JobTitle`, `BPhone`, `Mobile`, `Street`, `City`, `Country`, `Email`, `PicLocation`, `Notes`, `EnteredDate`, `EnteredBy` | Auto-creates creditor `acheads` row |
| `employee` | `employeeid` PK, `fname`, `lname`, `contact1`, `contact2`, `address`, `Email`, `PicLocation`, `EnteredBy`, `EnteredDate` | Auto-creates `acheads` row |
| `bank` | `BankId` PK, `BankName` | Auto-creates `acheads` row under Bank subgroup |
| `bankdetails` | `detailsId` PK, `bankId`, `acHolderName`, `acNumber` | Company's own bank accounts |
| `users` | `USERID` PK, `Username` varchar(10), `UPassword` varchar(10) **plaintext**, `AuthId`, `SecurityQuestion`, `Answer`, `Email`, `CreatedDate` | |
| `authentication` | `AuthId` PK, `Authentication` | Seed: 1=Administrator, 2=SalesMan, 3=Guest. Role is loaded at login but **never enforced** in the UI. |
| `companyinfo` | `CompanyName`, `Address`, `PanNo`, `VATNo`, `VATPer` int, `ContactDetails`, `LogoLocation`, `inventorytype`, `CurrGodown` | Single row, no PK |
| `calendar` | `NepaliYear` PK, `StartDate`, `EndDate`, `m1`…`m12` | BS years 2020–2080 |

#### Code-only tables (referenced by forms, missing from both dumps)

| Table | Columns (inferred from INSERTs) | Used by |
|---|---|---|
| `manufacturer` | `manufacturerId`, `Manufacturer`, `bPhone`, `street`, `city`, `country`, `email` | `ManufacturerForm.cs`; `items.Manufacturer`/`MfdBy` point here |
| `generics` | `GenericId`, `GenericName` | `GenericSetup.cs` (medical mode) |
| `itemsbonus` | `BonusId`, `ItemId`, `minQty`, `minBonus`, `minLot`, `lotBonus` | `NewItem.cs` (medical mode) |
| `itemsextend` | `ExtendId`, `ItemId`, `batchNo`, `itemStatus`, `rackNo`, `packaging` | `NewItem.cs` (medical mode) |
| `itemsprice` | `PriceId`, `ItemId`, `cPrice`, `margin`, `sPrice`, `isVat`, `VatPer`, `MRP`, `discount`, `carryingcost`, `customcharge`, `scheme` | `NewItem.cs` (medical mode) |

---

## 3. Numbering schemes

| Number | Format | Generation | Scope |
|---|---|---|---|
| SalesId, PurchaseId, ReturnId, OrderId, TransferId, all master-data ids | integer | `IFNULL(MAX(x),0)+1` at insert time | global |
| Journal voucher | `J<n>` / `P<n>` / `R<n>` / `O<n>` (Journal, Payment, Receipt, Opening) | `MAX(CAST(SUBSTRING(voucherId,2) AS SIGNED))+1` per prefix | per prefix, global across books |
| Sales `receiptNo` | free-text, user-entered | manual; duplicate check before insert | global |
| Account code | `cat.subcat.group.subgroup.acId` | `acId = MAX(acId)+1` within subgroup; hierarchy string recomputed by walking parents | per book (nominally) |

---

## 4. Business rules by module

### 4.1 Authentication & users

- Login: `SELECT u.*, a.Authentication FROM users u, authentication a WHERE u.AuthId=a.AuthId AND username='…' AND UPassword='…'` — plaintext comparison.
- Roles exist (Administrator/SalesMan/Guest) but no menu/feature is actually gated by them.
- Password change updates `UPassword` in plaintext; security question/answer supports recovery.
- `Options.cs` gates one settings tab behind hardcoded password `"InventoryMIS"`.

### 4.2 Inventory modes

`companyinfo.inventorytype` selects the item-entry form and stock semantics:

| Mode | Item form | Stock model |
|---|---|---|
| `general` | `generalItem.cs` | per-color `colordescription.Pairs` |
| `shoe` | `shoeItem.cs` | per-color `Cartoons` × `Pairs` (pairs-per-cartoon); item-level `Cartoons` must equal Σ color cartoons (validated) |
| `medical` | `NewItem.cs` | scalar `items.Quantity`; extra tables itemsbonus/itemsextend/itemsprice; auto-creates an `acheads` account per item under Inventory |

### 4.3 Stock model (the single most important legacy fact)

**There is no maintained stock quantity.** No document updates `items.Quantity` or
`colordescription`. Current stock is recomputed at read time, per (item, color):

```
available = colordescription.Cartoons × colordescription.Pairs      (opening, shoe mode)
          + Σ purchasedetail.cartoons × purchasedetail.qty          (purchases in)
          + Σ itemstransferdetail.qty  where transfer TO this godown (display only)
          − Σ itemstransferdetail.qty  where transfer FROM this godown (display only)
          − Σ salesdetail.Quantity                                   (sales out)
```

- Sales returns and order arrivals affect **nothing** (recorded but not included in the formula) —
  a legacy bug/omission.
- Godown attribution: `items.GodownId` fixes an item's "home" godown; transfers adjust the
  displayed number only in `StockList`/`GodownTransfer` calculations.
- Sales form validates requested qty against this computed availability.
- No stock valuation of any kind (no FIFO/weighted average/COGS).

### 4.4 Purchases (`PurchaseForm.cs`)

1. `purchaseId = MAX+1`; insert `purchasemaster` + one `purchasedetail` per line
   (line total = `cartoons × qty × costPrice`, line discount % and tax % applied; bill-level
   flat discount subtracted at the end).
2. Accounting — voucher 1 (always): **Dr Purchases / Cr Supplier** for grand total.
3. If paid now — voucher 2: **Dr Supplier / Cr Cash** (cash part) and/or **Cr Bank-cheque**
   (`Particulars` = "Paid from Cheque - <no>"). `hasPaid`, `paymentAmount` set on master.
4. Voucher ids appended to `purchasemaster.voucherNos` (comma list).
5. All inside one MySQL transaction. Modify = delete-and-reinsert (buggy in legacy: deletes
   master before reading its `voucherNos`).

### 4.5 Sales (`Sales.cs`)

1. `SALESID = MAX+1`; `receiptNo` manual with uniqueness check; insert master + details.
2. Line math (in order): `total = price×qty`, `+ carryingCost%`, `− discount%`, `+ tax%`
   (VAT % defaulted from `companyinfo.VATPer`); bill-level flat discount afterwards; rounding
   `Math.Round(x, 2)` per step.
3. Payment split: user enters `CashAmt` and/or `ChequeAmt` (+ `BankId`, `ChequeNo`);
   `CreditAmt = GrandTotal − Cash − Cheque` implicitly. `PaymentType` always `'T O P'`.
4. Accounting — voucher 1 (always): **Dr Customer / Cr Sales** for grand total.
   Voucher 2 (if any payment): **Dr Cash** (+ **Dr Bank** for cheque) / **Cr Customer** for the
   paid amount. Voucher ids written to `salesmaster.VoucherNos`.
5. Journal rows are written with hardcoded `userId=1, bookId=1`, `VoucherType='Journal'`.
6. Stock availability check per line against computed stock; **no stock write**.
7. Whole operation in one MySQL transaction.

### 4.6 Sales returns (`SalesReturnForm.cs`)

- Pick a receipt → shows its lines → user enters `returnQty` and `damageQty` per line.
- Writes `salesreturnmaster` + `salesreturndetail` only. **No stock effect, no journal entry,
  no refund/credit-note handling.** (Legacy gap; see deviations D-6.)

### 4.7 Purchase orders (`Purchase.cs` + `OrderDetails.cs`)

- Order: `ORDERID = MAX+1`; `ordermaster` (`ORDEREDBY` = employee) + `orderdetail` lines
  (item, qty, cost). No accounting, no stock effect.
- Receiving (`OrderDetails.cs`): sets `RECEIVEDBY`, and per line `HasArrived=1`, arrival/delivery/
  expiry dates, updated `SellingPrice`. **Still no stock effect** (gap; see D-5).

### 4.8 Old stock entry (`OldStockEntryForm.cs`)

- Reuses `ordermaster`/`orderdetail` as its storage: creates an order with `ItemCount` maintained,
  each line `HasArrived='1'`, `CostPrice='0'`, `SellingPrice`=entered price, `ColorId`, `GodownId`,
  both dates. No accounting posting. This is the "opening stock" mechanism, distinct from
  accounting opening balances.

### 4.9 Godown transfer (`GodownTransfer.cs`)

- `transferId = MAX+1`; header (from/to godown, BS+AD dates, user) + lines (item, color, qty),
  in a transaction. Availability shown per color before transfer but **not validated** at save.
- No quantity is moved anywhere; `StockList` selectively includes transfers in its display math.

### 4.10 Payments (`PaymentForm.cs` / `BillingForm.cs`)

- Both are stubs — `BillingForm` only picks customer/supplier and opens `PaymentForm`, which has
  no SQL. Real payment capture happens only inline within Sales and Purchase forms.
  Standalone receive/pay against outstanding balances does not exist in legacy (see D-7).

### 4.11 Chart of accounts (`AccountChart.cs`, `catHeadForm.cs`)

- 5 levels: Category (fixed 4) → SubCategory → Group → SubGroup → **Head** (postable).
- Each level keeps a *local* sequence (`subcatid` per cat, `groupid` per subcat, `subgroupid`
  per group, `acId` per subgroup) plus a global surrogate `id`/`headId`.
- `acheads.hierarchy` stores the parent path `cat.subcat.group.subgroup` (`.0` segments where a
  level is skipped); full account code = `hierarchy + '.' + acId`.
- Master-data forms auto-create heads: customers under "Customer" subgroup (debtors, path
  `1.1.7.0` in seed data), suppliers under "Supplier" (`1.1.5.0`), banks under Bank subgroup
  (`1.1.1.2`), employees, and (medical mode) one head per item under Inventory. Reserved heads
  used by trading: **Cash In Hand** (`1.1.1.1`, headId 1), **Sales** (`1.1.3`, subgroup 6),
  **Purchases** (`1.1.3`, subgroup 7) — resolved *by name* at runtime (fragile).

### 4.12 Journal & vouchers (`JournalEntry.cs`, `OpeningBalanceEntry.cs`)

- Voucher types: Journal (`J`), Payment (`P`), Receipt (`R`), Opening Balance (`O`); independent
  numeric sequences per prefix.
- Debit=credit enforced **client-side only** (`if (drTotal != crTotal) return;`) comparing doubles
  derived from `float` columns; `OpeningBalanceEntry` has **no** balance check at all.
- `journaldetail.ac_head` stores `headId` (as varchar). `TransCount` = number of lines
  (informational only).
- Editing a voucher = DELETE master+details, re-INSERT (no audit trail). Journal saves are NOT
  wrapped in a transaction (orphaned masters possible on mid-save failure).
- Opening balances are just `O`-vouchers; they flow into every report through `journaldetail`.

### 4.13 Ledger & reports (`LedgerEntry.cs`, `PlaceWiseLedger.cs`, `JournalReport.cs`)

- Ledger = all `journaldetail` rows for one head in an AD date range, with running balance
  (`+Dr`, `−Cr`; shown as "x Dr"/"x Cr"/"NILL").
- Place-wise ledger: groups customers by `IFNULL(District, Address)`, finds each customer's
  head **by name LIKE match**, sums Dr/Cr all-time.
- Journal report: view/reprint any voucher; "modify" routes to JournalEntry or
  OpeningBalanceEntry by voucher prefix.

### 4.14 Financial statements

- **Trial balance**: `SUM(DrAmt) − SUM(CrAmt)` grouped by head over ALL entries (no date filter,
  no book filter); positive → debit column, negative → credit column, zero omitted.
- **P&L**: heads under category 3 (Income) and 4 (Expenses) via `hierarchy LIKE 'cat.%'`, summed
  in a user-selected AD date range. `Net = Expenses − Income`; profit shown on debit side, loss
  on credit side. **Net profit is never posted anywhere** (no closing entries).
- **Balance sheet**: categories 1 (Assets) and 2 (Liabilities incl. Shareholders Equity
  subcategory), all-time balances per head, negatives shown in parentheses. Does not include the
  unposted P&L result, so it only balances after a manual closing entry.
- **Budgets**: `BudgetSetupForm` is an empty shell; no budget table exists.

### 4.15 Operational reports (`Views\Reports\`)

| Report | Legacy behavior |
|---|---|
| StockReport | Per-item browse: qty = `items.Cartoons × items.Pairs`, colors, images, purchase/sales history. Print/export not implemented. |
| SalesReport | Sales masters for one BS date + line drill-down; prints via PrintDGV. |
| Purchases | All purchase masters; line drill-down with `SubTotal = (Cartoons×qty)×costPrice − discount + tax`. |
| PurchaseOrders | Orders for one BS date; total = `Quantity × CostPrice`. |
| ProductWiseSalesReport | Per item: `SUM(Price), SUM(Quantity) FROM salesdetail GROUP BY Price` (one row per price point). |
| GodownTransferReport | Transfers for one BS date with from/to godown labels and totals. |
| AgingReport | **Stub** — radio buttons, no logic. |
| LocationWisePartyReport | **Stub** — empty form. |

### 4.16 Customer credit

- `customers.creditAmount` [code-only column] stores a static credit limit, edited in
  `CustomerCreditInfo.cs`. **No form checks it** during sales; outstanding dues are never
  computed. (See D-8.)

### 4.17 Nepali calendar

- `calendar` table: for each BS year, the AD `StartDate`/`EndDate` and days in each of the 12 BS
  months (data for BS 2020–2080 ≈ AD 1963–2024).
- `common.EngToNepaliDate` / `NeptoEngDate` convert by day-count accumulation across the month
  table. BS format `DD/MM/YYYY`. Month names: Baishakh, Jesth, Ashadh, Shrawan, Bhadra, Ashoj,
  Kartik, Mangsir, Paush, Magh, Falgun, Chaitra.
- Fiscal year and all report filters are BS-denominated in the UI; storage is dual (BS string +
  AD datetime).

---

## 5. Legacy defects we will NOT replicate

| # | Defect | InventoMIS approach |
|---|---|---|
| L-1 | SQL built by string concatenation (injectable everywhere) | EF Core parameterized queries only |
| L-2 | Plaintext passwords, varchar(10) | ASP.NET Core Identity hashing |
| L-3 | Roles never enforced | Policy-based authorization on API + UI |
| L-4 | `MAX+1` id generation (race conditions) | DB identity columns; document numbers via serialized sequence within the save transaction |
| L-5 | Money as `float` (im-balance-able vouchers) | `decimal(18,2)` throughout |
| L-6 | Debit=credit checked client-side only; opening entries unchecked | Enforced in domain layer inside the DB transaction; unbalanced vouchers cannot persist |
| L-7 | Journal/opening/setups writes not transactional | Every posting is a single EF Core transaction |
| L-8 | No FKs, missing PKs (`colordescription`, `colors`, `godown`, `companyinfo`) | Full FK/PK constraints, unique indexes on local sequences and codes |
| L-9 | Stock computed ad-hoc and inconsistently; returns/arrivals/transfers ignored | Stock ledger (see D-1) — one movement row per document line, atomically written |
| L-10 | Voucher edit = delete + reinsert, no audit | Immutable postings + reversal vouchers; audit columns everywhere |
| L-11 | Account heads resolved by name (`WHERE acName LIKE …`) | Well-known system accounts referenced by stable keys |
| L-12 | Hardcoded `bookId=1`, `userId=1` in trading vouchers | Real current-book context and authenticated user id |
| L-13 | Reserved/unused columns (`ServiceCharge`, `TenderAmt`, `valuationmethod`, …) | Dropped unless a rule uses them (documented per entity) |
| L-14 | Office Interop export, `C:\` backups, `Pics\` hardcoded paths | ClosedXML, QuestPDF, configurable content root |

---

## 6. Ambiguities and chosen interpretations

| # | Ambiguity in legacy | Chosen interpretation for InventoMIS |
|---|---|---|
| A-1 | Sales/purchases never write stock; is computed-on-read the *intended* design? | Intent was clearly perpetual inventory (comment "Maintain Stock after the transfer" left as TODO). We implement a real stock ledger. |
| A-2 | `purchasedetail.qty` semantics: pairs-per-cartoon (shoe) vs units (general) | Model as `Quantity` (units) + optional `CartonCount`/`UnitsPerCarton`; total units always explicit. |
| A-3 | Sales returns: restock? refund? damage handling? | Return increases stock (non-damaged qty), damage qty goes to a damage/write-off bucket; posts reversal voucher Dr Sales-Returns / Cr Customer. Flagged for user confirmation post-Phase 2. |
| A-4 | PO receiving doesn't create stock or a purchase | Receiving a PO creates stock-in movements and can be converted to a purchase invoice. |
| A-5 | Old stock entry stored as fake "orders", no GL link | Becomes first-class Opening Stock entry producing stock movements; optional GL opening via Opening Balance voucher (Dr Inventory/Goods). |
| A-6 | `damageQty` recorded, never used | Kept, reported in stock ledger as `Damage` movement type. |
| A-7 | Medical mode (itemsbonus/extend/price, generics) absent from project brief's module list | Out of scope for the rewrite; tables documented here for the migrator to skip. General + shoe (per-color/size) modes are both supported by the unified item model. |
| A-8 | `PaymentType='T O P'` constant; credit implicit | Replace with explicit payment lines (Cash/Bank/Cheque) + computed credit balance per invoice. |
| A-9 | Which dump is "the" schema | MBT dump + code-only columns (see §2.1). |
| A-10 | Fiscal books exist but only book 1 works; carry-forward missing | Implement books properly: closing → opening carry-forward generates `O` vouchers into the new book. |
| A-11 | Trial balance/balance sheet ignore date & book | Both get as-of-date and book filters; default = current book, today. |
| A-12 | Cash/Sales/Purchases accounts found by name | Seeded as system accounts with fixed well-known codes; not deletable. |
| A-13 | BS calendar data ends at BS 2080 (AD 2024) | Ship extended BS table (2081–2090 from standard published month tables, anchors verified against real Nepali New Year dates); conversion service unit-tested. Note: the legacy dump's BS **2051** row was wrong (m3=31 gives a 364-day year); corrected to 32 in the new seed — found by the chain-consistency unit test. |
| A-14 | `items` row is per godown (same article duplicated per warehouse) | Item is godown-independent; stock ledger carries godown dimension. Migrator merges duplicate items by ItemCode where safe. |

---

## 7. Deliberate design deviations (old schema → new domain)

| # | New concept | Replaces / notes |
|---|---|---|
| D-1 | **`StockTransaction` ledger** — one row per movement: (Item, Color/Variant, Godown, MovementType [OpeningStock, PurchaseIn, SaleOut, SaleReturnIn, DamageOut, TransferOut, TransferIn, IssueOut, Adjustment], Qty, DocumentRef, timestamp, user). Current stock = Σ per dimension; enforced non-negative at posting time. | The ad-hoc formula in §4.3 |
| D-2 | `Item` + optional `ItemVariant` (color, size range, units-per-carton) | `items` + `colordescription`; shoe/general unified |
| D-3 | `Account` (self-referencing tree, `AccountType` enum Assets/Liabilities/Income/Expenses/Equity, generated hierarchical code, `IsPostable`, `IsSystem`) | 4 physical level tables + `acheads.hierarchy` string. Equity promoted from Liabilities subcategory to its own type; migrator maps subcat 2.3 → Equity. |
| D-4 | `JournalVoucher`/`JournalLine` with decimal amounts, `VoucherType` enum, `FiscalBookId`, balance enforced in domain + save-time assertion | `journalmaster`/`journaldetail` |
| D-5 | PO lifecycle: Draft → Ordered → Received(partial allowed) → Closed; receipt posts stock | `ordermaster.HasArrived` flags with no effect |
| D-6 | Sales return posts stock-in + reversal voucher + optional refund payment | insert-only return tables |
| D-7 | `Payment` entity (party, direction, method Cash/Bank/Cheque, allocations to invoices) enabling partial payments and party statements/aging | `hasPaid`/`paymentAmount` single fields, stub PaymentForm |
| D-8 | Credit-limit check at sale time (warn/block configurable) using computed outstanding balance | unused `creditAmount` |
| D-9 | `FiscalBook` with open/close + carry-forward; P&L close posts to Retained Earnings (system Equity account) | `acbook` (broken), unposted net profit |
| D-10 | Aging & location-wise party reports actually implemented (30/60/90+ buckets from invoice dates minus allocations) | legacy stubs |
| D-11 | Budget entity (account, fiscal book, period, amount) + budget-vs-actual report | empty BudgetSetupForm |
| D-12 | `NepaliDate` value object + `NepaliCalendarService` seeded from legacy `calendar` data (extended); storage is AD `DateTime` only, BS rendered on demand | dual varchar/datetime storage |
| D-13 | Numbering: per-book, per-type document sequences (`SAL-2082-00001` style, format configurable), allocated inside the save transaction | global MAX+1 |
| D-14 | Company settings: single `CompanySettings` row with real PK; VAT % as decimal; inventory mode retained as General/Shoe enum (drives variant UI only, not schema) | `companyinfo` |

Anything not listed above follows legacy behavior as described in §4.

---

## 8. Migration notes (Phase 3 input)

- Source: live MySQL `inventory` DB (schema per §2.1 rules). Migrator must tolerate both dump
  variants and missing code-only tables.
- Item merge: legacy duplicates items per godown (A-14); merge by `ItemCode` where names match,
  else keep separate and log.
- Opening stock for the new stock ledger = legacy computed stock (formula §4.3, including
  transfers, returns excluded to match legacy displayed numbers) as of migration date — imported
  as `OpeningStock` movements per (item, color, godown).
- Vouchers migrate 1:1 (`J/P/R/O` types) into book 1; `journaldetail.ac_head` (headId) maps to
  new account ids; `hierarchy` used to rebuild the account tree; Equity remap per D-3.
- Users: passwords cannot be migrated as hashes are absent — import users with forced password
  reset; map AuthId 1→Admin, 2→Salesman, 3→(read-only role).
- BS date strings are display-only in legacy; migrate the AD datetime columns.
