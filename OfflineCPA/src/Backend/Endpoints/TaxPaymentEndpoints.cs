using System.Text;
using Application.Interfaces;
using Application.Ledger;
using Application.TaxPayments;
using Domain.Ledger;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record SaveTaxPaymentRequest(
    int TaxYear, string Who, Guid? ShareholderId, bool Federal, string? StateName, string Type, int? Quarter,
    DateOnly DatePaid, decimal Amount, string? Confirmation, Guid? PaidFromAccountId, Guid? CompanyAccountId,
    Guid? PaperId, EntryChoice? Entry, Guid[]? DifferentFromLineIds = null);

public sealed record AddShareholderRequest(string? Name);

/// <summary>TD-038: estimated tax payments, shareholder names, and the CSV export.</summary>
public sealed class TaxPaymentEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<BookLinking>();
        services.TryAddScoped<TaxPaymentUseCases>();
        services.TryAddScoped<ShareholderUseCases>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tax-payments", async (int? taxYear, TaxPaymentUseCases useCases, IPiiMasker masker, [FromServices] IClock clock, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.GetAsync(taxYear ?? clock.Today.Year, ct)))
            .WithName("GetTaxPayments");

        app.MapPost("/api/tax-payments", async (SaveTaxPaymentRequest request, TaxPaymentUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.CreateAsync(ToInput(request), ct)))
            .WithName("CreateTaxPayment");

        app.MapPut("/api/tax-payments/{id:guid}", async (Guid id, SaveTaxPaymentRequest request, TaxPaymentUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.UpdateAsync(id, ToInput(request), ct)))
            .WithName("UpdateTaxPayment");

        app.MapDelete("/api/tax-payments/{id:guid}", async (Guid id, TaxPaymentUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCases.DeleteAsync(id, ct);
                return new { removed = id };
            }))
            .WithName("DeleteTaxPayment");

        app.MapGet("/api/tax-payments/export", async (int? taxYear, TaxPaymentUseCases useCases, IPiiMasker masker, [FromServices] IClock clock, CancellationToken ct)
            => await ApiErrors.RunResultAsync(masker, async () =>
            {
                var year = taxYear ?? clock.Today.Year;
                var overview = await useCases.GetAsync(year, ct);
                return Results.File(Encoding.UTF8.GetBytes(TaxPaymentCsv.Build(overview)), "text/csv",
                    $"tax-payments-{year}.csv");
            }))
            .WithName("ExportTaxPayments");

        app.MapPost("/api/shareholders", async (AddShareholderRequest request, ShareholderUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.AddAsync(request.Name, ct)))
            .WithName("AddShareholder");
    }

    private static TaxPaymentInput ToInput(SaveTaxPaymentRequest r) => new(
        r.TaxYear, r.Who, r.ShareholderId, r.Federal, r.StateName, r.Type, r.Quarter, r.DatePaid, r.Amount,
        r.Confirmation, r.PaidFromAccountId, r.CompanyAccountId, r.PaperId, r.Entry, r.DifferentFromLineIds);
}
