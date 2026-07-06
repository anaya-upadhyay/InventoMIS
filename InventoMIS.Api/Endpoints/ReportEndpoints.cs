using InventoMIS.Api.Infrastructure;
using InventoMIS.Core.Contracts;
using InventoMIS.Data;
using InventoMIS.Data.Services;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Api.Endpoints;

/// <summary>
/// One endpoint serves every report: JSON for the web grid, or XLSX/PDF downloads via
/// ?format=xlsx|pdf (the browser hits these links directly; the auth cookie rides along
/// because cookies are host-scoped, not port-scoped).
/// </summary>
public static class ReportEndpoints
{
    public static void MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reports/{key}", async (
            string key,
            ReportService reports,
            AppDbContext db,
            DateTime? from,
            DateTime? to,
            int? godownId,
            string? partyKind,
            string? format,
            CancellationToken ct) =>
        {
            var table = await reports.BuildAsync(
                key, new ReportFilter(from, to, godownId, partyKind), ct);

            if (string.IsNullOrEmpty(format) || format == "json")
                return Results.Ok(table);

            var companyName = await db.CompanySettings.AsNoTracking()
                .Select(s => s.CompanyName).FirstOrDefaultAsync(ct) ?? "InventoMIS";
            var fileStem = $"{key}-{DateTime.Now:yyyyMMdd-HHmm}";

            return format switch
            {
                "xlsx" => Results.File(
                    ExcelReportExporter.Render(table, companyName),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"{fileStem}.xlsx"),
                "pdf" => Results.File(
                    PdfReportExporter.Render(table, companyName),
                    "application/pdf",
                    $"{fileStem}.pdf"),
                _ => Results.BadRequest(new { detail = "format must be json, xlsx or pdf." }),
            };
        });
    }
}
