using InventoMIS.Core.Setups;
using InventoMIS.Core.Trading;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace InventoMIS.Api.Infrastructure;

/// <summary>
/// Printable sales invoice (replaces legacy Common\SalesPrint.cs, L-14). A5-ish compact bill
/// with company header, dual AD/BS dates, line table, totals and signature blocks.
/// </summary>
public static class InvoicePdfExporter
{
    static InvoicePdfExporter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public record InvoiceData(
        SalesInvoice Invoice,
        CompanySettings Company,
        string? BsDate,
        decimal PaidAmount,
        string? SalesPersonName);

    public static byte[] Render(InvoiceData data)
    {
        var invoice = data.Invoice;
        var credit = invoice.GrandTotal - data.PaidAmount;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(t => t.FontSize(10));

                page.Header().Column(header =>
                {
                    header.Item().Row(row =>
                    {
                        row.RelativeItem().Column(company =>
                        {
                            company.Item().Text(data.Company.CompanyName)
                                .FontSize(18).Bold().FontColor("#156064");
                            if (!string.IsNullOrEmpty(data.Company.Address))
                                company.Item().Text(data.Company.Address);
                            if (!string.IsNullOrEmpty(data.Company.ContactDetails))
                                company.Item().Text(data.Company.ContactDetails);
                            if (!string.IsNullOrEmpty(data.Company.PanNo))
                                company.Item().Text($"PAN: {data.Company.PanNo}");
                        });
                        row.ConstantItem(200).Column(meta =>
                        {
                            meta.Item().AlignRight().Text("SALES INVOICE").FontSize(13).Bold();
                            meta.Item().AlignRight().Text(invoice.DocumentNumber).Bold();
                            if (!string.IsNullOrEmpty(invoice.ReceiptNo))
                                meta.Item().AlignRight().Text($"Receipt: {invoice.ReceiptNo}");
                            meta.Item().AlignRight()
                                .Text($"Date: {invoice.InvoiceDate:yyyy-MM-dd}");
                            if (data.BsDate is not null)
                                meta.Item().AlignRight().Text($"Miti (BS): {data.BsDate}");
                        });
                    });
                    header.Item().PaddingTop(8).LineHorizontal(1).LineColor("#156064");
                    header.Item().PaddingTop(6).Row(row =>
                    {
                        row.RelativeItem().Column(customer =>
                        {
                            customer.Item().Text("Billed to").FontColor(Colors.Grey.Darken1);
                            customer.Item().Text(invoice.Customer!.CompanyName).Bold();
                            if (!string.IsNullOrEmpty(invoice.Customer.Address))
                                customer.Item().Text(invoice.Customer.Address);
                            if (!string.IsNullOrEmpty(invoice.Customer.Contact1))
                                customer.Item().Text(invoice.Customer.Contact1);
                            if (!string.IsNullOrEmpty(invoice.Customer.PanNo))
                                customer.Item().Text($"PAN: {invoice.Customer.PanNo}");
                        });
                        if (data.SalesPersonName is not null)
                        {
                            row.ConstantItem(200).AlignRight()
                                .Text($"Salesperson: {data.SalesPersonName}")
                                .FontColor(Colors.Grey.Darken1);
                        }
                    });
                    header.Item().PaddingBottom(8);
                });

                page.Content().Column(content =>
                {
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(24);   // #
                            columns.RelativeColumn(4);    // item
                            columns.RelativeColumn(2);    // variant
                            columns.RelativeColumn(1);    // qty
                            columns.RelativeColumn(1.5f); // price
                            columns.RelativeColumn(1.5f); // total
                        });

                        table.Header(h =>
                        {
                            foreach (var (text, numeric) in new[]
                            {
                                ("#", false), ("Item", false), ("Color/Variant", false),
                                ("Qty", true), ("Price", true), ("Amount", true),
                            })
                            {
                                var cell = h.Cell().Background("#156064").Padding(4);
                                (numeric ? cell.AlignRight() : cell)
                                    .Text(text).Bold().FontColor(Colors.White);
                            }
                        });

                        var index = 0;
                        foreach (var line in invoice.Lines)
                        {
                            index++;
                            var background = index % 2 == 0 ? "#f2f6f6" : "#ffffff";
                            table.Cell().Background(background).Padding(3).Text(index.ToString());
                            table.Cell().Background(background).Padding(3)
                                .Text($"{line.Item!.Code} — {line.Item.Name}");
                            table.Cell().Background(background).Padding(3)
                                .Text(line.Variant?.ColorName ?? "");
                            table.Cell().Background(background).Padding(3).AlignRight()
                                .Text(line.Quantity.ToString("0.##"));
                            table.Cell().Background(background).Padding(3).AlignRight()
                                .Text(line.UnitPrice.ToString("N2"));
                            table.Cell().Background(background).Padding(3).AlignRight()
                                .Text(line.LineTotal.ToString("N2"));
                        }
                    });

                    content.Item().PaddingTop(8).Row(row =>
                    {
                        row.RelativeItem();
                        row.ConstantItem(220).Column(totals =>
                        {
                            void TotalLine(string label, decimal value, bool bold = false)
                            {
                                totals.Item().Row(r =>
                                {
                                    var l = r.RelativeItem().Text(label);
                                    var v = r.ConstantItem(90).AlignRight().Text(value.ToString("N2"));
                                    if (bold)
                                    {
                                        l.Bold();
                                        v.Bold();
                                    }
                                });
                            }

                            TotalLine("Subtotal", invoice.TotalAmount);
                            if (invoice.BillDiscount != 0)
                                TotalLine("Bill discount", -invoice.BillDiscount);
                            totals.Item().LineHorizontal(0.8f);
                            TotalLine("Grand Total", invoice.GrandTotal, bold: true);
                            if (data.PaidAmount != 0)
                            {
                                TotalLine("Paid", data.PaidAmount);
                                TotalLine("Credit balance", credit, bold: credit > 0);
                            }
                        });
                    });

                    content.Item().PaddingTop(40).Row(row =>
                    {
                        foreach (var label in new[] { "Received by", "Checked by", "Authorized" })
                        {
                            row.RelativeItem().PaddingHorizontal(12).Column(sig =>
                            {
                                sig.Item().LineHorizontal(0.8f).LineColor(Colors.Grey.Medium);
                                sig.Item().AlignCenter().Text(label)
                                    .FontSize(8).FontColor(Colors.Grey.Darken1);
                            });
                        }
                    });
                });

                page.Footer().AlignCenter()
                    .Text($"Generated by InventoMIS — {DateTime.Now:yyyy-MM-dd HH:mm}")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
            });
        }).GeneratePdf();
    }
}
