namespace InventoMIS.Core.Contracts;

/// <summary>
/// Generic tabular report: every report produces this shape, and the shared exporters turn it
/// into the web grid, an XLSX (ClosedXML) or a PDF (QuestPDF). Cells are pre-formatted
/// strings; <see cref="ReportColumn.IsNumeric"/> drives alignment and Excel typing.
/// </summary>
public record ReportTable(
    string Title,
    string Subtitle,
    List<ReportColumn> Columns,
    List<List<string>> Rows,
    List<string>? TotalsRow);

public record ReportColumn(string Header, bool IsNumeric = false);

/// <summary>The report catalog; keys appear in URLs (/reports/{key}).</summary>
public static class ReportKeys
{
    public const string Stock = "stock";
    public const string Sales = "sales";
    public const string Purchases = "purchases";
    public const string PurchaseOrders = "purchase-orders";
    public const string ProductSales = "product-sales";
    public const string Aging = "aging";
    public const string Transfers = "transfers";
    public const string LocationParties = "location-parties";
}

/// <summary>Filters shared by the report endpoints; unused fields are ignored per report.</summary>
public record ReportFilter(
    DateTime? From = null,
    DateTime? To = null,
    int? GodownId = null,
    string? PartyKind = null);
