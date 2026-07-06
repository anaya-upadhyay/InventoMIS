using System.Globalization;
using ClosedXML.Excel;
using InventoMIS.Core.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace InventoMIS.Api.Infrastructure;

/// <summary>Renders any <see cref="ReportTable"/> to XLSX. Replaces legacy Office Interop (L-14).</summary>
public static class ExcelReportExporter
{
    public static byte[] Render(ReportTable report, string companyName)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(Truncate(report.Title, 31));
        var columnCount = report.Columns.Count;

        sheet.Cell(1, 1).Value = companyName;
        sheet.Cell(1, 1).Style.Font.SetBold().Font.FontSize = 14;
        sheet.Range(1, 1, 1, columnCount).Merge();
        sheet.Cell(2, 1).Value = report.Title;
        sheet.Cell(2, 1).Style.Font.SetBold();
        sheet.Range(2, 1, 2, columnCount).Merge();
        sheet.Cell(3, 1).Value = report.Subtitle;
        sheet.Range(3, 1, 3, columnCount).Merge();

        const int headerRow = 5;
        for (var c = 0; c < columnCount; c++)
        {
            var cell = sheet.Cell(headerRow, c + 1);
            cell.Value = report.Columns[c].Header;
            cell.Style.Font.SetBold();
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#e0ecec");
        }

        for (var r = 0; r < report.Rows.Count; r++)
        {
            for (var c = 0; c < columnCount; c++)
                WriteCell(sheet.Cell(headerRow + 1 + r, c + 1), report.Rows[r][c], report.Columns[c].IsNumeric);
        }

        if (report.TotalsRow is not null)
        {
            var totalRow = headerRow + 1 + report.Rows.Count;
            for (var c = 0; c < columnCount; c++)
            {
                var cell = sheet.Cell(totalRow, c + 1);
                WriteCell(cell, report.TotalsRow[c], report.Columns[c].IsNumeric);
                cell.Style.Font.SetBold();
                cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            }
        }

        sheet.Columns(1, columnCount).AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteCell(IXLCell cell, string value, bool numeric)
    {
        if (numeric && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
        {
            cell.Value = number;
            cell.Style.NumberFormat.Format = value.Contains('.') ? "#,##0.00" : "#,##0.##";
        }
        else
        {
            cell.Value = value;
        }
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}

/// <summary>Renders any <see cref="ReportTable"/> to PDF. Replaces legacy PrintDGV (L-14).</summary>
public static class PdfReportExporter
{
    static PdfReportExporter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static byte[] Render(ReportTable report, string companyName)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(report.Columns.Count > 5 ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(t => t.FontSize(9));

                page.Header().Column(header =>
                {
                    header.Item().Text(companyName).FontSize(14).Bold().FontColor("#156064");
                    header.Item().Text(report.Title).FontSize(11).Bold();
                    header.Item().Text(report.Subtitle).FontColor(Colors.Grey.Darken1);
                    header.Item().PaddingTop(6);
                });

                page.Content().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        foreach (var _ in report.Columns)
                            columns.RelativeColumn();
                    });

                    table.Header(headerRow =>
                    {
                        foreach (var column in report.Columns)
                        {
                            headerRow.Cell().Background("#156064").Padding(4)
                                .AlignRight(column.IsNumeric)
                                .Text(column.Header).Bold().FontColor(Colors.White);
                        }
                    });

                    var alternate = false;
                    foreach (var row in report.Rows)
                    {
                        var background = alternate ? "#f2f6f6" : "#ffffff";
                        alternate = !alternate;
                        for (var c = 0; c < report.Columns.Count; c++)
                        {
                            table.Cell().Background(background).Padding(3)
                                .AlignRight(report.Columns[c].IsNumeric)
                                .Text(row[c]);
                        }
                    }

                    if (report.TotalsRow is not null)
                    {
                        for (var c = 0; c < report.Columns.Count; c++)
                        {
                            table.Cell().BorderTop(1).Padding(3)
                                .AlignRight(report.Columns[c].IsNumeric)
                                .Text(report.TotalsRow[c]).Bold();
                        }
                    }
                });

                page.Footer().Row(footer =>
                {
                    footer.RelativeItem().Text(t =>
                    {
                        t.Span($"Generated {DateTime.Now:yyyy-MM-dd HH:mm} — InventoMIS")
                            .FontColor(Colors.Grey.Darken1);
                    });
                    footer.RelativeItem().AlignRight().Text(t =>
                    {
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    private static IContainer AlignRight(this IContainer container, bool numeric) =>
        numeric ? container.AlignRight() : container;
}
