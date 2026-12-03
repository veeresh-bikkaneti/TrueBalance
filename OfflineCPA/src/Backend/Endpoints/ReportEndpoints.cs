using Application.Interfaces;
using Application.Reports;
using Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Backend.Endpoints;

public sealed record CpaPacketRequest(int TaxYear);

public sealed class ReportEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<BuildReport>();
        // BuildReport's 1099 vendor summary reads through this use case; the vendor module registers it too.
        services.TryAddScoped<Application.Vendors.Get1099Summary>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/transactions", async (OfflineCPADbContext db) =>
        {
            return await db.Transactions.OrderByDescending(t => t.Date).ToListAsync();
        })
        .WithName("GetTransactions")
        .WithOpenApi();

        // Read-only report downloads, built from posted ledger entries only.
        app.MapGet("/api/reports/{name}", async (string name, BuildReport buildReport, IReportExporter exporter,
            IBookSettingsStore settings, IPiiMasker masker, HttpContext http,
            int? year, string? format, CancellationToken ct) =>
        {
            if (!TryParseKind(name, out var kind))
            {
                return Results.BadRequest(new
                {
                    error = masker.Mask($"Unknown report '{name}'. Supported: trial-balance, profit-and-loss, " +
                                        "balance-sheet, general-ledger, tax-lines, receipts-index, mileage-log, expense-list, " +
                                        "vendor-1099-summary.")
                });
            }

            var book = await settings.GetAsync(ct);
            var taxYear = year ?? book?.TaxYear ?? DateTime.UtcNow.Year;
            var result = await buildReport.HandleAsync(new ReportQuery(kind, taxYear), ct);
            if (result.Warnings.Count > 0)
            {
                http.Response.Headers["X-Report-Warnings"] = string.Join(" | ", result.Warnings.Select(masker.Mask));
            }

            var csv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
            var bytes = csv
                ? await exporter.ExportCsvAsync(result.Report, ct)
                : await exporter.ExportXlsxAsync(result.Report, ct);
            return Results.File(
                bytes,
                csv ? "text/csv" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"{result.Report.Name}-{taxYear}.{(csv ? "csv" : "xlsx")}");
        })
        .WithName("GetReport")
        .WithOpenApi();

        app.MapPost("/api/exports/cpa-packet", async (CpaPacketRequest request, ICpaPacketExporter packet, CancellationToken ct) =>
        {
            var bytes = await packet.BuildPacketAsync(request.TaxYear, ct);
            return Results.File(bytes, "application/zip", $"TrueBalance_CPA_Packet_{request.TaxYear}.zip");
        })
        .WithName("ExportCpaPacket")
        .WithOpenApi();
    }

    private static bool TryParseKind(string name, out ReportKind kind)
    {
        kind = name switch
        {
            "trial-balance" => ReportKind.TrialBalance,
            "profit-and-loss" => ReportKind.ProfitAndLoss,
            "balance-sheet" => ReportKind.BalanceSheet,
            "general-ledger" => ReportKind.GeneralLedger,
            "tax-lines" => ReportKind.TaxLineSummary,
            "receipts-index" => ReportKind.ReceiptsIndex,
            "mileage-log" => ReportKind.MileageLog,
            "expense-list" => ReportKind.ExpenseList,
            "vendor-1099-summary" => ReportKind.Vendor1099Summary,
            _ => (ReportKind)(-1)
        };
        return (int)kind >= 0;
    }
}
