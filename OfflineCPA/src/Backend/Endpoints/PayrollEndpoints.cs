using Application.Interfaces;
using Application.Payroll;
using Domain.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>One withholding line as the payroll screen sends it.</summary>
public sealed record PostPayrollWithholdingRequest(Guid AccountId, string Label, decimal Amount);

/// <summary>A pay period, its gross and net figures, and the accounts the entry uses.</summary>
public sealed record PostPayrollRequest(
    string PeriodStart, string PeriodEnd, decimal Gross, decimal Net,
    Guid WageAccountId, Guid NetAccountId, List<PostPayrollWithholdingRequest>? Withholdings);

/// <summary>
/// The payroll routes: list the payroll periods already on file, and record one period as a balanced
/// ledger entry (gross debited, net pay and each withholding credited). Masked text only;
/// "Unlock the books first." while locked.
/// </summary>
public sealed class PayrollEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<GetPayrollRecords>();
        services.TryAddScoped<PostPayroll>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/payroll", async (GetPayrollRecords useCase, IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, () => useCase.HandleAsync(ct))).WithName("GetPayrollRecords");

        app.MapPost("/api/payroll", async (PostPayrollRequest request, PostPayroll useCase, IPiiMasker masker,
                CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, async () =>
            {
                if (!DateOnly.TryParse(request.PeriodStart, out var periodStart))
                    throw new LedgerRuleException("The pay period start is not readable. Use yyyy-MM-dd.");
                if (!DateOnly.TryParse(request.PeriodEnd, out var periodEnd))
                    throw new LedgerRuleException("The pay period end is not readable. Use yyyy-MM-dd.");
                var withholdings = (request.Withholdings ?? new List<PostPayrollWithholdingRequest>())
                    .Select(w => new PostPayrollWithholding(w.AccountId, w.Label, w.Amount))
                    .ToList();
                return await useCase.HandleAsync(new PostPayrollCommand(periodStart, periodEnd, request.Gross,
                    request.Net, request.WageAccountId, request.NetAccountId, withholdings, "local"), ct);
            })).WithName("PostPayroll");
    }
}
