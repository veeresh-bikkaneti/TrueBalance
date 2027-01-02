using System.Text;
using Application.Interfaces;
using Application.Ledger;
using Application.Payroll;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>One line of a payroll run. TaxType and Side are names ("FederalIncome", "Employer"); null is refused at save.</summary>
public sealed record PostPayrollWithholdingRequest(Guid AccountId, string Label, decimal Amount, string? TaxType, string? Side,
    Guid? ExpenseAccountId);

/// <summary>One person's run. PayDate defaults to PeriodEnd; the W-2 boxes default to gross.</summary>
public sealed record PostPayrollRequest(
    string PeriodStart, string PeriodEnd, string? PayDate, string? PersonLabel, decimal Gross, decimal Net,
    Guid WageAccountId, Guid NetAccountId, decimal? Box1Wages, decimal? Box3Wages, decimal? Box5Wages,
    List<PostPayrollWithholdingRequest>? Withholdings);

public sealed record PayrollTaxLineRequest(Guid AccountId, decimal Amount);

/// <summary>Form is "941", "940" or "state". Quarter is 1 to 4, and null for 940.</summary>
public sealed record PayrollTaxPaymentRequest(string DatePaid, string Form, int Year, int? Quarter, Guid PaidFromAccountId,
    List<PayrollTaxLineRequest>? Lines, EntryChoice? Entry, string? Confirmation = null);

/// <summary>
/// The payroll routes: list runs, record one run as a balanced ledger entry, the year summary (W-2, 941, 940, owed), and
/// paying payroll taxes (preview and save). Masked text only; "Unlock the books first." while locked.
/// </summary>
public sealed class PayrollEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<GetPayrollRecords>();
        services.TryAddScoped<PostPayroll>();
        services.TryAddScoped<GetPayrollYear>();
        services.TryAddScoped<PreviewPayrollTaxPayment>();
        services.TryAddScoped<RecordPayrollTaxPayment>();
        services.TryAddScoped<IPayrollTaxPaymentStore, EfPayrollStore>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/payroll", async (GetPayrollRecords useCase, IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, () => useCase.HandleAsync(ct))).WithName("GetPayrollRecords");

        app.MapPost("/api/payroll", async (PostPayrollRequest request, PostPayroll useCase, IPiiMasker masker,
                CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, async () =>
            {
                // BG-157: one date parser for every write path.
                var periodStart = AppDateParser.Parse(request.PeriodStart, "pay period start");
                var periodEnd = AppDateParser.Parse(request.PeriodEnd, "pay period end");
                DateOnly? payDate = string.IsNullOrWhiteSpace(request.PayDate) ? null : AppDateParser.Parse(request.PayDate, "pay date");
                var withholdings = (request.Withholdings ?? new List<PostPayrollWithholdingRequest>())
                    .Select(w => new PostPayrollWithholding(w.AccountId, w.Label, w.Amount, ParseTaxType(w.TaxType), ParseSide(w.Side),
                        w.ExpenseAccountId))
                    .ToList();
                return await useCase.HandleAsync(new PostPayrollCommand(periodStart, periodEnd, payDate, request.PersonLabel,
                    request.Gross, request.Net, request.WageAccountId, request.NetAccountId, withholdings,
                    request.Box1Wages, request.Box3Wages, request.Box5Wages, "local"), ct);
            })).WithName("PostPayroll");

        app.MapGet("/api/payroll/year", async (int year, GetPayrollYear useCase, IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, () => useCase.GetAsync(year, ct))).WithName("GetPayrollYear");

        app.MapGet("/api/payroll/export", async (int year, GetPayrollYear useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunResultAsync(masker, async () =>
            {
                var summary = await useCase.GetAsync(year, ct);
                return Results.File(Encoding.UTF8.GetBytes(PayrollYearCsv.Build(summary)), "text/csv",
                    $"payroll-year-end-{year}.csv");
            }))
            .WithName("ExportPayrollYear");

        app.MapPost("/api/payroll/taxes/preview", async (PayrollTaxPaymentRequest request, PreviewPayrollTaxPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, async () => await useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewPayrollTaxPayment");

        app.MapPost("/api/payroll/taxes", async (PayrollTaxPaymentRequest request, RecordPayrollTaxPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, async () => await useCase.HandleAsync(ToInput(request), ct)))
            .WithName("RecordPayrollTaxPayment");
    }

    private static PayrollTaxPaymentInput ToInput(PayrollTaxPaymentRequest r) => new(
        AppDateParser.Parse(r.DatePaid, "date paid"), ParseForm(r.Form), r.Year, r.Quarter, r.PaidFromAccountId,
        (r.Lines ?? new List<PayrollTaxLineRequest>()).Select(l => new PayrollTaxLineInput(l.AccountId, l.Amount)).ToList(),
        r.Entry, r.Confirmation);

    private static PayrollTaxType? ParseTaxType(string? value)
        => string.IsNullOrWhiteSpace(value) ? null
            : Enum.TryParse<PayrollTaxType>(value.Trim(), ignoreCase: true, out var type) ? type
            : throw new LedgerRuleException("That tax type is not one the payroll screen offers.");

    private static PayrollSide? ParseSide(string? value)
        => string.IsNullOrWhiteSpace(value) ? null
            : Enum.TryParse<PayrollSide>(value.Trim(), ignoreCase: true, out var side) ? side
            : throw new LedgerRuleException("The side must be Employee or Employer.");

    private static PayrollForm ParseForm(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "941" => PayrollForm.Form941,
        "940" => PayrollForm.Form940,
        "state" => PayrollForm.StateIncome,
        _ => throw new LedgerRuleException("Pick the form: 941, 940 or state income tax.")
    };
}
