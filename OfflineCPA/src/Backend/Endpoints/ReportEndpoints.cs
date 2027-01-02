using Application.Interfaces;
using Application.Ledger;
using Application.Reports;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Backend.Endpoints;

public sealed record CpaPacketRequest(int TaxYear);

public sealed class ReportEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<BuildReport>();
        services.AddScoped<CashFlowReport>();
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
        // BG-149: the backend writes the file to disk itself and returns the full path.
        // The audit entry is written only after the file exists and its size is > 0.
        app.MapGet("/api/reports/{name}", async (string name, BuildReport buildReport, IReportExporter exporter,
            IExportFileWriter fileWriter,
            IBookSettingsStore settings, IPiiMasker masker, [FromServices] ILedgerStore ledger, [FromServices] IClock clock, HttpContext http,
            int? year, int? month, int? quarter, DateOnly? from, DateOnly? to, string? format, CancellationToken ct) =>
        {
            if (!TryParseKind(name, out var kind))
            {
                return Results.BadRequest(new
                {
                    error = masker.Mask($"Unknown report '{name}'. Supported: trial-balance, profit-and-loss, " +
                                        "balance-sheet, general-ledger, tax-lines, schedule-c-map, receipts-index, mileage-log, expense-list, " +
                                        "vendor-1099-summary, event-log, cash-flow, reconciliation.")
                });
            }

            var book = await settings.GetAsync(ct);
            var taxYear = year ?? book?.TaxYear ?? clock.Today.Year;
            if (!TryBuildQuery(kind, taxYear, month, quarter, from, to, out var query, out var suffix, out var error))
            {
                return Results.BadRequest(new { error = masker.Mask(error!) });
            }

            var result = await buildReport.HandleAsync(query, ct);
            // Same ReportResult the file export builds. csv and xlsx stay on the branch below.
            if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
            {
                // BG-198: warnings are the app's own sentences (counts and amounts only). Masking them turned
                // "1 staged statement row(s)" into "an address(s)", so user data is masked where it is
                // read, never our own words here.
                return Results.Ok(new ReportResult(result.Report, result.Warnings));
            }

            if (result.Warnings.Count > 0)
            {
                // BG-198: same rule as the JSON branch; warnings are our own words, not user data.
                http.Response.Headers["X-Report-Warnings"] = string.Join(" | ", result.Warnings);
            }

            var csv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
            var bytes = csv
                ? await exporter.ExportCsvAsync(result.Report, ct)
                : await exporter.ExportXlsxAsync(result.Report, ct);
            var fileName = $"{result.Report.Name}-{suffix}.{(csv ? "csv" : "xlsx")}";

            // BG-149: write the file to disk first. Only when it exists and is non-empty
            // do we write the audit entry and tell the screen where it saved.
            string savedPath;
            try
            {
                savedPath = await fileWriter.WriteAsync(fileName, bytes, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Results.Problem(
                    statusCode: 500,
                    title: "Export failed",
                    detail: masker.Mask("The export file could not be saved to disk. No audit entry was written."));
            }

            // BG-161: log every export in the audit trail, but only after the file exists.
            await ledger.AppendAuditAsync(LedgerAuditRecord.For(
                LedgerAction.ReportExported, LedgerAction.ReportExported.ToEventName(), "local", DateTime.UtcNow,
                details: masker.Mask($"Exported {result.Report.Name} as {Path.GetFileName(savedPath)}")), ct);
            await ledger.SaveChangesAsync(ct);

            return Results.Ok(new { savedTo = savedPath, fileName = Path.GetFileName(savedPath) });
        })
        .WithName("GetReport")
        .WithOpenApi();

        // Drill-down behind one Schedule C map line or one account. Read-only GET; the range
        // parses exactly like the main route (year, month, quarter or a from/to pair), and
        // errors are masked.
        app.MapGet("/api/reports/schedule-c-map/drill-down", async (BuildReport buildReport, IBookSettingsStore settings,
            IPiiMasker masker, [FromServices] IClock clock, int? year, int? month, int? quarter, DateOnly? from, DateOnly? to, string? line, string? account, CancellationToken ct) =>
        {
            var book = await settings.GetAsync(ct);
            var taxYear = year ?? book?.TaxYear ?? clock.Today.Year;
            if (!TryBuildQuery(ReportKind.ScheduleCMap, taxYear, month, quarter, from, to, out var query, out _, out var error))
            {
                return Results.BadRequest(new { error = masker.Mask(error!) });
            }

            try
            {
                return Results.Ok(await buildReport.ScheduleCDrillDownAsync(query, line, account, ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return ApiErrors.Map(masker, ex);
            }
        })
        .WithName("GetScheduleCMapDrillDown")
        .WithOpenApi();

        // TD-082: the indirect-method cash-flow report for a date range. Read-only GET.
        app.MapGet("/api/reports/cash-flow", async (CashFlowReport cashFlow, IPiiMasker masker, [FromServices] IClock clock,
            DateOnly? from, DateOnly? to, CancellationToken ct) =>
        {
            var f = from ?? new DateOnly(clock.Today.Year, 1, 1);
            var t = to ?? new DateOnly(clock.Today.Year, 12, 31);
            try
            {
                return Results.Ok(await cashFlow.HandleAsync(f, t, ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return ApiErrors.Map(masker, ex);
            }
        })
        .WithName("GetCashFlow")
        .WithOpenApi();

        app.MapPost("/api/exports/cpa-packet", async (CpaPacketRequest request, ICpaPacketExporter packet,
            IExportFileWriter fileWriter,
            [FromServices] ILedgerStore ledger, IPiiMasker masker, CancellationToken ct) =>
        {
            var bytes = await packet.BuildPacketAsync(request.TaxYear, ct);
            var fileName = $"TrueBalance_CPA_Packet_{request.TaxYear}.zip";

            // BG-149: write the file to disk first; audit only after it exists and is non-empty.
            string savedPath;
            try
            {
                savedPath = await fileWriter.WriteAsync(fileName, bytes, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Results.Problem(
                    statusCode: 500,
                    title: "Export failed",
                    detail: masker.Mask("The CPA packet could not be saved to disk. No audit entry was written."));
            }

            // BG-161: log every export in the audit trail, only after the file exists.
            await ledger.AppendAuditAsync(LedgerAuditRecord.For(
                LedgerAction.ReportExported, LedgerAction.ReportExported.ToEventName(), "local", DateTime.UtcNow,
                details: masker.Mask($"Exported CPA packet as {Path.GetFileName(savedPath)}")), ct);
            await ledger.SaveChangesAsync(ct);

            return Results.Ok(new { savedTo = savedPath, fileName = Path.GetFileName(savedPath) });
        })
        .WithName("ExportCpaPacket")
        .WithOpenApi();
    }

    /// <summary>
    /// Year alone stays Jan 1 through Dec 31. Month, quarter, or from and to narrow it.
    /// A year-only download keeps the old file name.
    /// </summary>
    private static bool TryBuildQuery(ReportKind kind, int taxYear, int? month, int? quarter, DateOnly? from, DateOnly? to,
        out ReportQuery query, out string suffix, out string? error)
    {
        query = new ReportQuery(kind, taxYear);
        suffix = taxYear.ToString(System.Globalization.CultureInfo.InvariantCulture);
        error = null;

        if (from is not null || to is not null)
        {
            if (month is not null || quarter is not null)
            {
                error = "Pass either a custom range or a month or quarter, not both.";
                return false;
            }

            if (from is null || to is null)
            {
                error = "A custom range needs both from and to (yyyy-MM-dd).";
                return false;
            }

            if (to < from)
            {
                error = "The to date is before the from date.";
                return false;
            }

            query = new ReportQuery(kind, from.Value.Year, from, to);
            suffix = $"{from:yyyy-MM-dd}-to-{to:yyyy-MM-dd}";
            return true;
        }

        if (month is not null && quarter is not null)
        {
            error = "Pass a month or a quarter, not both.";
            return false;
        }

        try
        {
            if (month is int m)
            {
                var range = ReportRange.ForMonth(taxYear, m);
                query = new ReportQuery(kind, taxYear, range.From, range.To);
                suffix = $"{taxYear.ToString(System.Globalization.CultureInfo.InvariantCulture)}-{m:00}";
                return true;
            }

            if (quarter is int q)
            {
                var range = ReportRange.ForQuarter(taxYear, q);
                query = new ReportQuery(kind, taxYear, range.From, range.To);
                suffix = $"{taxYear.ToString(System.Globalization.CultureInfo.InvariantCulture)}-Q{q}";
                return true;
            }

            _ = ReportRange.ForYear(taxYear);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            error = "The year, month or quarter is not a real calendar period.";
            return false;
        }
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
            "schedule-c-map" => ReportKind.ScheduleCMap,
            "receipts-index" => ReportKind.ReceiptsIndex,
            "mileage-log" => ReportKind.MileageLog,
            "expense-list" => ReportKind.ExpenseList,
            "vendor-1099-summary" => ReportKind.Vendor1099Summary,
            "event-log" => ReportKind.EventLog,
            "cash-flow" => ReportKind.CashFlow,
            "reconciliation" => ReportKind.Reconciliation,
            _ => (ReportKind)(-1)
        };
        return (int)kind >= 0;
    }
}
