using InventoMIS.Core.Common;
using InventoMIS.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// Builds the legacy report suite (legacy-analysis §4.15) as <see cref="ReportTable"/>s.
/// Aging and location-wise-party reports were stubs in legacy (D-10) and are implemented here.
/// </summary>
public class ReportService(AppDbContext db, StockService stock)
{
    private static string Money(decimal value) => value.ToString("N2");
    private static string Qty(decimal value) => value.ToString("0.##");
    private static string DateRangeLabel(DateTime? from, DateTime? to) =>
        (from, to) switch
        {
            (null, null) => "All dates",
            (not null, null) => $"From {from:yyyy-MM-dd}",
            (null, not null) => $"Up to {to:yyyy-MM-dd}",
            _ => $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}",
        };

    public async Task<ReportTable> BuildAsync(string key, ReportFilter filter, CancellationToken ct = default) =>
        key switch
        {
            ReportKeys.Stock => await StockReportAsync(filter, ct),
            ReportKeys.Sales => await SalesReportAsync(filter, ct),
            ReportKeys.Purchases => await PurchasesReportAsync(filter, ct),
            ReportKeys.PurchaseOrders => await PurchaseOrdersReportAsync(filter, ct),
            ReportKeys.ProductSales => await ProductSalesReportAsync(filter, ct),
            ReportKeys.Aging => await AgingReportAsync(filter, ct),
            ReportKeys.Transfers => await TransfersReportAsync(filter, ct),
            ReportKeys.LocationParties => await LocationPartiesReportAsync(ct),
            _ => throw new DomainRuleException($"Unknown report '{key}'."),
        };

    private async Task<ReportTable> StockReportAsync(ReportFilter filter, CancellationToken ct)
    {
        var balances = await stock.GetBalancesAsync(filter.GodownId, null, ct);
        var items = await db.Items.Include(i => i.Variants).AsNoTracking()
            .ToDictionaryAsync(i => i.Id, ct);
        var godowns = await db.Godowns.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);

        var rows = balances
            .Select(b =>
            {
                var item = items.GetValueOrDefault(b.ItemId);
                var variant = b.ItemVariantId is { } vid
                    ? item?.Variants.FirstOrDefault(v => v.Id == vid)
                    : null;
                return (Code: item?.Code ?? "?", Name: item?.Name ?? "?",
                    Variant: variant?.ColorName ?? "", Godown: godowns.GetValueOrDefault(b.GodownId)?.Name ?? "?",
                    b.Quantity);
            })
            .OrderBy(r => r.Code).ThenBy(r => r.Variant).ThenBy(r => r.Godown)
            .ToList();

        var godownLabel = filter.GodownId is { } gid
            ? godowns.GetValueOrDefault(gid)?.Name ?? "?" : "All godowns";
        return new ReportTable(
            "Stock Report", godownLabel,
            [
                new("Code"), new("Item"), new("Color/Variant"), new("Godown"),
                new("Quantity", IsNumeric: true),
            ],
            rows.Select(r => new List<string> { r.Code, r.Name, r.Variant, r.Godown, Qty(r.Quantity) })
                .ToList(),
            ["", "", "", "Total", Qty(rows.Sum(r => r.Quantity))]);
    }

    private async Task<ReportTable> SalesReportAsync(ReportFilter filter, CancellationToken ct)
    {
        var query = db.SalesInvoices.Include(i => i.Customer).AsNoTracking();
        if (filter.From is not null)
            query = query.Where(i => i.InvoiceDate >= filter.From.Value.Date);
        if (filter.To is not null)
            query = query.Where(i => i.InvoiceDate <= filter.To.Value.Date);
        var invoices = await query.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id).ToListAsync(ct);

        var paid = await db.PaymentAllocations
            .Where(a => a.SalesInvoiceId != null)
            .GroupBy(a => a.SalesInvoiceId)
            .Select(g => new { Id = g.Key!.Value, Amount = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(x => x.Id, x => x.Amount, ct);

        return new ReportTable(
            "Sales Report", DateRangeLabel(filter.From, filter.To),
            [
                new("Document"), new("Date"), new("Receipt"), new("Customer"),
                new("Total", true), new("Paid", true), new("Credit", true),
            ],
            invoices.Select(i =>
            {
                var p = paid.GetValueOrDefault(i.Id);
                return new List<string>
                {
                    i.DocumentNumber, i.InvoiceDate.ToString("yyyy-MM-dd"), i.ReceiptNo ?? "",
                    i.Customer!.CompanyName, Money(i.GrandTotal), Money(p), Money(i.GrandTotal - p),
                };
            }).ToList(),
            [
                "", "", "", "Total",
                Money(invoices.Sum(i => i.GrandTotal)),
                Money(invoices.Sum(i => paid.GetValueOrDefault(i.Id))),
                Money(invoices.Sum(i => i.GrandTotal - paid.GetValueOrDefault(i.Id))),
            ]);
    }

    private async Task<ReportTable> PurchasesReportAsync(ReportFilter filter, CancellationToken ct)
    {
        var query = db.PurchaseInvoices.Include(i => i.Supplier).AsNoTracking();
        if (filter.From is not null)
            query = query.Where(i => i.InvoiceDate >= filter.From.Value.Date);
        if (filter.To is not null)
            query = query.Where(i => i.InvoiceDate <= filter.To.Value.Date);
        var invoices = await query.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id).ToListAsync(ct);

        var paid = await db.PaymentAllocations
            .Where(a => a.PurchaseInvoiceId != null)
            .GroupBy(a => a.PurchaseInvoiceId)
            .Select(g => new { Id = g.Key!.Value, Amount = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(x => x.Id, x => x.Amount, ct);

        return new ReportTable(
            "Purchases Report", DateRangeLabel(filter.From, filter.To),
            [
                new("Document"), new("Date"), new("Supplier"),
                new("Total", true), new("Paid", true), new("Outstanding", true),
            ],
            invoices.Select(i =>
            {
                var p = paid.GetValueOrDefault(i.Id);
                return new List<string>
                {
                    i.DocumentNumber, i.InvoiceDate.ToString("yyyy-MM-dd"),
                    i.Supplier!.CompanyName, Money(i.GrandTotal), Money(p), Money(i.GrandTotal - p),
                };
            }).ToList(),
            [
                "", "", "Total",
                Money(invoices.Sum(i => i.GrandTotal)),
                Money(invoices.Sum(i => paid.GetValueOrDefault(i.Id))),
                Money(invoices.Sum(i => i.GrandTotal - paid.GetValueOrDefault(i.Id))),
            ]);
    }

    private async Task<ReportTable> PurchaseOrdersReportAsync(ReportFilter filter, CancellationToken ct)
    {
        var query = db.PurchaseOrders
            .Include(o => o.Supplier)
            .Include(o => o.Lines)
            .AsNoTracking();
        if (filter.From is not null)
            query = query.Where(o => o.OrderDate >= filter.From.Value.Date);
        if (filter.To is not null)
            query = query.Where(o => o.OrderDate <= filter.To.Value.Date);
        var orders = await query.OrderBy(o => o.OrderDate).ToListAsync(ct);

        return new ReportTable(
            "Purchase Orders", DateRangeLabel(filter.From, filter.To),
            [
                new("Document"), new("Date"), new("Supplier"), new("Status"),
                new("Ordered Qty", true), new("Received Qty", true), new("Value", true),
            ],
            orders.Select(o => new List<string>
            {
                o.DocumentNumber, o.OrderDate.ToString("yyyy-MM-dd"), o.Supplier!.CompanyName,
                o.Status.ToString(),
                Qty(o.Lines.Sum(l => l.Quantity)),
                Qty(o.Lines.Sum(l => l.ReceivedQuantity)),
                Money(o.Lines.Sum(l => l.Quantity * l.CostPrice)),
            }).ToList(),
            [
                "", "", "", "Total",
                Qty(orders.Sum(o => o.Lines.Sum(l => l.Quantity))),
                Qty(orders.Sum(o => o.Lines.Sum(l => l.ReceivedQuantity))),
                Money(orders.Sum(o => o.Lines.Sum(l => l.Quantity * l.CostPrice))),
            ]);
    }

    /// <summary>Per-item sales aggregation. Fixes the legacy `GROUP BY Price` bug (§4.15).</summary>
    private async Task<ReportTable> ProductSalesReportAsync(ReportFilter filter, CancellationToken ct)
    {
        var query = db.SalesInvoiceLines
            .Where(l => l.Invoice != null)
            .AsNoTracking();
        if (filter.From is not null)
            query = query.Where(l => l.Invoice!.InvoiceDate >= filter.From.Value.Date);
        if (filter.To is not null)
            query = query.Where(l => l.Invoice!.InvoiceDate <= filter.To.Value.Date);

        var grouped = await query
            .GroupBy(l => new { l.ItemId, l.Item!.Code, l.Item.Name })
            .Select(g => new
            {
                g.Key.Code,
                g.Key.Name,
                Quantity = g.Sum(l => l.Quantity),
                Revenue = g.Sum(l => l.LineTotal),
            })
            .OrderByDescending(g => g.Revenue)
            .ToListAsync(ct);

        return new ReportTable(
            "Product-wise Sales", DateRangeLabel(filter.From, filter.To),
            [
                new("Code"), new("Item"),
                new("Quantity Sold", true), new("Revenue", true), new("Avg Price", true),
            ],
            grouped.Select(g => new List<string>
            {
                g.Code, g.Name, Qty(g.Quantity), Money(g.Revenue),
                Money(g.Quantity == 0 ? 0 : g.Revenue / g.Quantity),
            }).ToList(),
            [
                "", "Total", Qty(grouped.Sum(g => g.Quantity)),
                Money(grouped.Sum(g => g.Revenue)), "",
            ]);
    }

    /// <summary>
    /// Receivables/payables aging (legacy AgingReport was an empty stub). Outstanding per
    /// invoice = total − allocated payments (− return credits for sales), bucketed by invoice
    /// age as of today, grouped per party.
    /// </summary>
    private async Task<ReportTable> AgingReportAsync(ReportFilter filter, CancellationToken ct)
    {
        var isCustomer = !string.Equals(filter.PartyKind, "Supplier", StringComparison.OrdinalIgnoreCase);
        var today = DateTime.Today;
        var buckets = new Dictionary<string, decimal[]>(); // party → [0-30, 31-60, 61-90, 90+]

        if (isCustomer)
        {
            var invoices = await db.SalesInvoices.Include(i => i.Customer).AsNoTracking()
                .Select(i => new
                {
                    Party = i.Customer!.CompanyName,
                    i.InvoiceDate,
                    Outstanding = i.GrandTotal
                        - db.PaymentAllocations.Where(a => a.SalesInvoiceId == i.Id)
                            .Sum(a => (decimal?)a.Amount).GetValueOrDefault()
                        - db.SalesReturns.Where(r => r.SalesInvoiceId == i.Id)
                            .Sum(r => (decimal?)r.TotalCreditAmount).GetValueOrDefault(),
                })
                .ToListAsync(ct);
            Accumulate(invoices.Select(i => (i.Party, i.InvoiceDate, i.Outstanding)));
        }
        else
        {
            var invoices = await db.PurchaseInvoices.Include(i => i.Supplier).AsNoTracking()
                .Select(i => new
                {
                    Party = i.Supplier!.CompanyName,
                    i.InvoiceDate,
                    Outstanding = i.GrandTotal
                        - db.PaymentAllocations.Where(a => a.PurchaseInvoiceId == i.Id)
                            .Sum(a => (decimal?)a.Amount).GetValueOrDefault(),
                })
                .ToListAsync(ct);
            Accumulate(invoices.Select(i => (i.Party, i.InvoiceDate, i.Outstanding)));
        }

        void Accumulate(IEnumerable<(string Party, DateTime Date, decimal Outstanding)> invoices)
        {
            foreach (var invoice in invoices.Where(i => i.Outstanding > 0))
            {
                var age = (today - invoice.Date.Date).Days;
                var bucket = age <= 30 ? 0 : age <= 60 ? 1 : age <= 90 ? 2 : 3;
                var row = buckets.TryGetValue(invoice.Party, out var existing)
                    ? existing
                    : buckets[invoice.Party] = new decimal[4];
                row[bucket] += invoice.Outstanding;
            }
        }

        var totals = new decimal[4];
        var rows = buckets.OrderBy(b => b.Key).Select(b =>
        {
            for (var i = 0; i < 4; i++)
                totals[i] += b.Value[i];
            return new List<string>
            {
                b.Key, Money(b.Value[0]), Money(b.Value[1]), Money(b.Value[2]), Money(b.Value[3]),
                Money(b.Value.Sum()),
            };
        }).ToList();

        return new ReportTable(
            isCustomer ? "Receivables Aging (Customers)" : "Payables Aging (Suppliers)",
            $"As of {today:yyyy-MM-dd}",
            [
                new(isCustomer ? "Customer" : "Supplier"),
                new("0–30 days", true), new("31–60 days", true),
                new("61–90 days", true), new("Over 90 days", true), new("Total", true),
            ],
            rows,
            [
                "Total", Money(totals[0]), Money(totals[1]), Money(totals[2]), Money(totals[3]),
                Money(totals.Sum()),
            ]);
    }

    private async Task<ReportTable> TransfersReportAsync(ReportFilter filter, CancellationToken ct)
    {
        var query = db.GodownTransferLines
            .Include(l => l.Transfer)!.ThenInclude(t => t!.FromGodown)
            .Include(l => l.Transfer)!.ThenInclude(t => t!.ToGodown)
            .AsNoTracking();
        if (filter.From is not null)
            query = query.Where(l => l.Transfer!.TransferDate >= filter.From.Value.Date);
        if (filter.To is not null)
            query = query.Where(l => l.Transfer!.TransferDate <= filter.To.Value.Date);
        var lines = await query
            .OrderBy(l => l.Transfer!.TransferDate).ThenBy(l => l.GodownTransferId)
            .ToListAsync(ct);

        var items = await db.Items.Include(i => i.Variants).AsNoTracking()
            .ToDictionaryAsync(i => i.Id, ct);

        return new ReportTable(
            "Godown Transfers", DateRangeLabel(filter.From, filter.To),
            [
                new("Document"), new("Date"), new("From"), new("To"),
                new("Item"), new("Variant"), new("Quantity", true),
            ],
            lines.Select(l =>
            {
                var item = items.GetValueOrDefault(l.ItemId);
                var variant = l.ItemVariantId is { } vid
                    ? item?.Variants.FirstOrDefault(v => v.Id == vid) : null;
                return new List<string>
                {
                    l.Transfer!.DocumentNumber, l.Transfer.TransferDate.ToString("yyyy-MM-dd"),
                    l.Transfer.FromGodown!.Name, l.Transfer.ToGodown!.Name,
                    item is null ? "?" : $"{item.Code} — {item.Name}", variant?.ColorName ?? "",
                    Qty(l.Quantity),
                };
            }).ToList(),
            ["", "", "", "", "", "Total", Qty(lines.Sum(l => l.Quantity))]);
    }

    /// <summary>Customers by district with outstanding balances (legacy stub, per §4.13 intent).</summary>
    private async Task<ReportTable> LocationPartiesReportAsync(CancellationToken ct)
    {
        var customers = await db.Customers.AsNoTracking()
            .Where(c => c.IsActive)
            .Select(c => new
            {
                District = c.District ?? c.Address ?? "(unknown)",
                c.CompanyName,
                c.Contact1,
                Outstanding =
                    db.SalesInvoices.Where(i => i.CustomerId == c.Id)
                        .Sum(i => (decimal?)i.GrandTotal).GetValueOrDefault()
                    - db.SalesReturns.Where(r => r.SalesInvoice!.CustomerId == c.Id)
                        .Sum(r => (decimal?)r.TotalCreditAmount).GetValueOrDefault()
                    - db.PaymentAllocations.Where(a => a.SalesInvoice!.CustomerId == c.Id)
                        .Sum(a => (decimal?)a.Amount).GetValueOrDefault(),
            })
            .OrderBy(c => c.District).ThenBy(c => c.CompanyName)
            .ToListAsync(ct);

        return new ReportTable(
            "Location-wise Parties", "Customers by district with outstanding balance",
            [
                new("District"), new("Customer"), new("Contact"), new("Outstanding", true),
            ],
            customers.Select(c => new List<string>
            {
                c.District, c.CompanyName, c.Contact1 ?? "", Money(c.Outstanding),
            }).ToList(),
            ["", "", "Total", Money(customers.Sum(c => c.Outstanding))]);
    }
}
