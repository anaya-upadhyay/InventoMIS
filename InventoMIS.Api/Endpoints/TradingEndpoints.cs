using InventoMIS.Api.Infrastructure;
using InventoMIS.Core.Contracts;
using InventoMIS.Data;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Api.Endpoints;

/// <summary>
/// Trading documents. All creation goes through the Data services, which own transactionality
/// and posting rules; these endpoints translate DTOs and query read models.
/// </summary>
public static class TradingEndpoints
{
    public static void MapTradingEndpoints(this IEndpointRouteBuilder app)
    {
        MapPurchases(app.MapGroup("/api/purchases"));
        MapPurchaseOrders(app.MapGroup("/api/purchase-orders"));
        MapSales(app.MapGroup("/api/sales"));
        MapSalesReturns(app.MapGroup("/api/sales-returns"));
        MapPayments(app.MapGroup("/api/payments"));
        MapInventory(app.MapGroup("/api/inventory"));
    }

    private static void MapPurchases(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db, DateTime? from, DateTime? to) =>
        {
            var query = db.PurchaseInvoices.Include(i => i.Supplier).AsNoTracking();
            if (from is not null)
                query = query.Where(i => i.InvoiceDate >= from.Value.Date);
            if (to is not null)
                query = query.Where(i => i.InvoiceDate <= to.Value.Date);
            var invoices = await query.OrderByDescending(i => i.InvoiceDate)
                .ThenByDescending(i => i.Id).Take(500).ToListAsync();
            var paid = await db.PaymentAllocations
                .Where(a => a.PurchaseInvoiceId != null)
                .GroupBy(a => a.PurchaseInvoiceId)
                .Select(g => new { Id = g.Key!.Value, Amount = g.Sum(a => a.Amount) })
                .ToDictionaryAsync(x => x.Id, x => x.Amount);
            var voucherNumbers = await VoucherNumbersAsync(
                db, invoices.Select(i => i.JournalVoucherId));
            return invoices.Select(i => new PurchaseSummaryDto(
                i.Id, i.DocumentNumber, i.InvoiceDate, i.Supplier!.CompanyName, i.GrandTotal,
                paid.GetValueOrDefault(i.Id),
                i.JournalVoucherId is { } vid ? voucherNumbers.GetValueOrDefault(vid) : null));
        });

        group.MapGet("/{id:int}", async (int id, AppDbContext db) =>
        {
            var invoice = await db.PurchaseInvoices
                .Include(i => i.Supplier)
                .Include(i => i.Lines).ThenInclude(l => l.Item)
                .Include(i => i.Lines).ThenInclude(l => l.Variant)
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == id);
            if (invoice is null)
                return Results.NotFound();
            var voucherNumbers = await VoucherNumbersAsync(db, [invoice.JournalVoucherId]);
            return Results.Ok(new PurchaseDetailDto(
                invoice.Id, invoice.DocumentNumber, invoice.InvoiceDate, invoice.SupplierId,
                invoice.Supplier!.CompanyName, invoice.GodownId, invoice.TotalAmount,
                invoice.BillDiscount, invoice.GrandTotal,
                invoice.JournalVoucherId is { } vid ? voucherNumbers.GetValueOrDefault(vid) : null,
                invoice.Lines.Select(l => new PurchaseLineDto(
                    l.ItemId, l.Item!.Code, l.Item.Name, l.ItemVariantId, l.Variant?.ColorName,
                    l.Quantity, l.CartonCount, l.CostPrice, l.LineTotal)).ToList()));
        });

        group.MapPost("/", async (
            CreatePurchaseRequest request, PurchaseService service, HttpContext http) =>
        {
            var invoice = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/purchases/{invoice.Id}",
                new { invoice.Id, invoice.DocumentNumber, invoice.GrandTotal });
        });
    }

    private static void MapPurchaseOrders(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db, string? status) =>
        {
            var query = db.PurchaseOrders
                .Include(o => o.Supplier)
                .Include(o => o.Lines).ThenInclude(l => l.Item)
                .AsNoTracking();
            if (!string.IsNullOrEmpty(status)
                && Enum.TryParse<InventoMIS.Core.Common.PurchaseOrderStatus>(status, out var s))
                query = query.Where(o => o.Status == s);
            var orders = await query.OrderByDescending(o => o.OrderDate).Take(500).ToListAsync();
            return orders.Select(o => new PurchaseOrderDto(
                o.Id, o.DocumentNumber, o.OrderDate, o.SupplierId, o.Supplier!.CompanyName,
                o.Status.ToString(),
                o.Lines.Select(l => new PurchaseOrderLineDto(
                    l.Id, l.ItemId, l.Item!.Code, l.Item.Name, l.ItemVariantId,
                    l.Quantity, l.ReceivedQuantity, l.CostPrice)).ToList()));
        });

        group.MapPost("/", async (
            CreatePurchaseOrderRequest request, PurchaseOrderService service, HttpContext http) =>
        {
            var order = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/purchase-orders/{order.Id}",
                new { order.Id, order.DocumentNumber });
        });

        group.MapPost("/{id:int}/receive", async (
            int id, ReceivePurchaseOrderRequest request, PurchaseOrderService service,
            HttpContext http) =>
        {
            var order = await service.ReceiveAsync(id, request, http.User.GetUserId());
            return Results.Ok(new { order.Id, Status = order.Status.ToString() });
        });
    }

    private static void MapSales(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db, DateTime? from, DateTime? to) =>
        {
            var query = db.SalesInvoices.Include(i => i.Customer).AsNoTracking();
            if (from is not null)
                query = query.Where(i => i.InvoiceDate >= from.Value.Date);
            if (to is not null)
                query = query.Where(i => i.InvoiceDate <= to.Value.Date);
            var invoices = await query.OrderByDescending(i => i.InvoiceDate)
                .ThenByDescending(i => i.Id).Take(500).ToListAsync();
            var paid = await db.PaymentAllocations
                .Where(a => a.SalesInvoiceId != null)
                .GroupBy(a => a.SalesInvoiceId)
                .Select(g => new { Id = g.Key!.Value, Amount = g.Sum(a => a.Amount) })
                .ToDictionaryAsync(x => x.Id, x => x.Amount);
            var voucherNumbers = await VoucherNumbersAsync(
                db, invoices.Select(i => i.JournalVoucherId));
            return invoices.Select(i =>
            {
                var paidAmount = paid.GetValueOrDefault(i.Id);
                return new SalesSummaryDto(
                    i.Id, i.DocumentNumber, i.ReceiptNo, i.InvoiceDate,
                    i.Customer!.CompanyName, i.GrandTotal, paidAmount,
                    i.GrandTotal - paidAmount,
                    i.JournalVoucherId is { } vid ? voucherNumbers.GetValueOrDefault(vid) : null);
            });
        });

        group.MapGet("/{id:int}", async (int id, AppDbContext db) =>
        {
            var invoice = await db.SalesInvoices
                .Include(i => i.Customer)
                .Include(i => i.Lines).ThenInclude(l => l.Item)
                .Include(i => i.Lines).ThenInclude(l => l.Variant)
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == id);
            if (invoice is null)
                return Results.NotFound();
            var voucherNumbers = await VoucherNumbersAsync(db, [invoice.JournalVoucherId]);
            return Results.Ok(new SalesDetailDto(
                invoice.Id, invoice.DocumentNumber, invoice.ReceiptNo, invoice.InvoiceDate,
                invoice.CustomerId, invoice.Customer!.CompanyName, invoice.GodownId,
                invoice.TotalAmount, invoice.BillDiscount, invoice.GrandTotal,
                invoice.JournalVoucherId is { } vid ? voucherNumbers.GetValueOrDefault(vid) : null,
                invoice.Lines.Select(l => new SalesLineDto(
                    l.ItemId, l.Item!.Code, l.Item.Name, l.ItemVariantId, l.Variant?.ColorName,
                    l.Quantity, l.UnitPrice, l.LineTotal)).ToList()));
        });

        group.MapPost("/", async (
            CreateSalesRequest request, SalesService service, HttpContext http) =>
        {
            var result = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/sales/{result.Invoice.Id}", new
            {
                result.Invoice.Id,
                result.Invoice.DocumentNumber,
                result.Invoice.GrandTotal,
                result.CreditWarning,
            });
        });

        // Printable bill — replaces legacy SalesPrint.cs (L-14).
        group.MapGet("/{id:int}/invoice.pdf", async (
            int id, AppDbContext db, NepaliDateService nepaliDates) =>
        {
            var invoice = await db.SalesInvoices
                .Include(i => i.Customer)
                .Include(i => i.Lines).ThenInclude(l => l.Item)
                .Include(i => i.Lines).ThenInclude(l => l.Variant)
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == id);
            if (invoice is null)
                return Results.NotFound();

            var company = await db.CompanySettings.AsNoTracking().FirstAsync();
            var paid = await db.PaymentAllocations
                .Where(a => a.SalesInvoiceId == id)
                .SumAsync(a => (decimal?)a.Amount) ?? 0;
            var salesPerson = invoice.SalesPersonUserId is { } uid
                ? await db.Users.Where(u => u.Id == uid)
                    .Select(u => u.FullName ?? u.UserName).FirstOrDefaultAsync()
                : null;

            var pdf = InvoicePdfExporter.Render(new InvoicePdfExporter.InvoiceData(
                invoice, company, nepaliDates.ToBsString(invoice.InvoiceDate), paid, salesPerson));
            return Results.File(pdf, "application/pdf", $"{invoice.DocumentNumber}.pdf");
        });
    }

    private static void MapSalesReturns(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db) =>
        {
            var returns = await db.SalesReturns
                .Include(r => r.SalesInvoice)
                .AsNoTracking()
                .OrderByDescending(r => r.ReturnDate).Take(500).ToListAsync();
            var voucherNumbers = await VoucherNumbersAsync(
                db, returns.Select(r => r.JournalVoucherId));
            return returns.Select(r => new SalesReturnDto(
                r.Id, r.DocumentNumber, r.ReturnDate, r.SalesInvoice!.DocumentNumber,
                r.TotalCreditAmount,
                r.JournalVoucherId is { } vid ? voucherNumbers.GetValueOrDefault(vid) : null));
        });

        group.MapPost("/", async (
            CreateSalesReturnRequest request, SalesReturnService service, HttpContext http) =>
        {
            var entity = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/sales-returns/{entity.Id}",
                new { entity.Id, entity.DocumentNumber, entity.TotalCreditAmount });
        });
    }

    private static void MapPayments(RouteGroupBuilder group)
    {
        group.MapGet("/", async (AppDbContext db, string? direction) =>
        {
            var query = db.Payments.Include(p => p.Allocations).AsNoTracking();
            if (Enum.TryParse<InventoMIS.Core.Common.PaymentDirection>(direction, out var d))
                query = query.Where(p => p.Direction == d);
            var payments = await query.OrderByDescending(p => p.PaymentDate)
                .ThenByDescending(p => p.Id).Take(500).ToListAsync();

            var customerNames = await db.Customers
                .ToDictionaryAsync(c => c.Id, c => c.CompanyName);
            var supplierNames = await db.Suppliers
                .ToDictionaryAsync(s => s.Id, s => s.CompanyName);
            var voucherNumbers = await VoucherNumbersAsync(
                db, payments.Select(p => p.JournalVoucherId));

            return payments.Select(p => new PaymentDto(
                p.Id, p.DocumentNumber, p.PaymentDate, p.Direction.ToString(),
                p.PartyKind.ToString(), p.PartyId,
                p.PartyKind == InventoMIS.Core.Common.PartyKind.Customer
                    ? customerNames.GetValueOrDefault(p.PartyId, "?")
                    : supplierNames.GetValueOrDefault(p.PartyId, "?"),
                p.Method.ToString(), p.Amount, p.AllocatedAmount,
                p.JournalVoucherId is { } vid ? voucherNumbers.GetValueOrDefault(vid) : null));
        });

        group.MapPost("/", async (
            CreatePaymentRequest request, PaymentService service, HttpContext http) =>
        {
            var payment = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/payments/{payment.Id}",
                new { payment.Id, payment.DocumentNumber });
        });

        group.MapGet("/customer-outstanding/{customerId:int}", async (
            int customerId, PaymentService service) =>
            Results.Ok(await service.GetCustomerOutstandingAsync(customerId)));

        // Invoices a receipt/payment can be allocated against, oldest first.
        group.MapGet("/open-invoices", async (AppDbContext db, string partyKind, int partyId) =>
        {
            List<OpenInvoiceDto> invoices;
            if (string.Equals(partyKind, "Supplier", StringComparison.OrdinalIgnoreCase))
            {
                invoices = await db.PurchaseInvoices
                    .Where(i => i.SupplierId == partyId)
                    .Select(i => new OpenInvoiceDto(
                        i.Id, i.DocumentNumber, i.InvoiceDate, i.GrandTotal,
                        db.PaymentAllocations.Where(a => a.PurchaseInvoiceId == i.Id)
                            .Sum(a => (decimal?)a.Amount) ?? 0,
                        0))
                    .ToListAsync();
            }
            else
            {
                // Customer view: return credits also reduce what is collectible.
                invoices = await db.SalesInvoices
                    .Where(i => i.CustomerId == partyId)
                    .Select(i => new OpenInvoiceDto(
                        i.Id, i.DocumentNumber, i.InvoiceDate, i.GrandTotal,
                        (db.PaymentAllocations.Where(a => a.SalesInvoiceId == i.Id)
                            .Sum(a => (decimal?)a.Amount) ?? 0)
                        + (db.SalesReturns.Where(r => r.SalesInvoiceId == i.Id)
                            .Sum(r => (decimal?)r.TotalCreditAmount) ?? 0),
                        0))
                    .ToListAsync();
            }

            return invoices
                .Select(i => i with { Outstanding = i.GrandTotal - i.Paid })
                .Where(i => i.Outstanding > 0)
                .OrderBy(i => i.Date)
                .ToList();
        });
    }

    private static void MapInventory(RouteGroupBuilder group)
    {
        group.MapGet("/stock", async (
            AppDbContext db, StockService stock, int? godownId, int? itemId) =>
        {
            var balances = await stock.GetBalancesAsync(godownId, itemId);
            var items = await db.Items.Include(i => i.Variants).AsNoTracking()
                .ToDictionaryAsync(i => i.Id);
            var godowns = await db.Godowns.AsNoTracking().ToDictionaryAsync(g => g.Id);
            return balances.Select(b =>
            {
                var item = items.GetValueOrDefault(b.ItemId);
                var variant = b.ItemVariantId is { } vid
                    ? item?.Variants.FirstOrDefault(v => v.Id == vid)
                    : null;
                return new StockRowDto(
                    b.ItemId, item?.Code ?? "?", item?.Name ?? "?",
                    b.ItemVariantId, variant?.ColorName,
                    b.GodownId, godowns.GetValueOrDefault(b.GodownId)?.Name ?? "?",
                    b.Quantity);
            }).OrderBy(r => r.ItemCode).ThenBy(r => r.VariantName).ToList();
        });

        group.MapGet("/transfers", async (AppDbContext db) =>
        {
            var transfers = await db.GodownTransfers
                .Include(t => t.FromGodown)
                .Include(t => t.ToGodown)
                .Include(t => t.Lines)
                .AsNoTracking()
                .OrderByDescending(t => t.TransferDate).Take(500).ToListAsync();
            return transfers.Select(t => new TransferDto(
                t.Id, t.DocumentNumber, t.TransferDate,
                t.FromGodown!.Name, t.ToGodown!.Name, t.Lines.Count));
        });

        group.MapPost("/transfers", async (
            CreateTransferRequest request, GodownTransferService service, HttpContext http) =>
        {
            var transfer = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/inventory/transfers/{transfer.Id}",
                new { transfer.Id, transfer.DocumentNumber });
        });

        group.MapPost("/issues", async (
            CreateIssueRequest request, StockIssueService service, HttpContext http) =>
        {
            var issue = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/inventory/issues/{issue.Id}",
                new { issue.Id, issue.DocumentNumber });
        });

        group.MapPost("/opening-stock", async (
            CreateOpeningStockRequest request, OpeningStockService service, HttpContext http) =>
        {
            var entry = await service.CreateAsync(request, http.User.GetUserId());
            return Results.Created($"/api/inventory/opening-stock/{entry.Id}",
                new { entry.Id, entry.DocumentNumber });
        });
    }

    private static async Task<Dictionary<int, string>> VoucherNumbersAsync(
        AppDbContext db, IEnumerable<int?> voucherIds)
    {
        var ids = voucherIds.Where(v => v is not null).Select(v => v!.Value).Distinct().ToList();
        return ids.Count == 0
            ? []
            : await db.JournalVouchers.Where(v => ids.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, v => v.VoucherNumber);
    }
}
