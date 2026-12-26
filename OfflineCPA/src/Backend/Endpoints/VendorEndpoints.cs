using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Application.Uploads;
using Application.Vendors;

using Domain.Enums;
using Domain.Ledger;

namespace Backend.Endpoints;

public sealed record AddVendorRequest(string? Name, bool Issue1099, string? TaxIdType, string? TaxId, VendorTaxDetails? Tax = null);

public sealed record EditVendorRequest(string? Name, bool Issue1099, VendorTaxDetails? Tax = null);

public sealed record ReplaceTaxIdRequest(string? TaxIdType, string? TaxId);

public sealed record LinkPaymentsRequest(IReadOnlyList<PaymentLinkInput> Payments);

public sealed record ChangePaymentPaidByRequest(PaidBy PaidBy);

/// <summary>Vendor routes, including the 1099 summary and payment links. A response never holds a full tax ID.</summary>
public sealed class VendorEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<VendorUseCases>();
        services.AddScoped<LinkPayments>();
        services.AddScoped<UnlinkPayment>();
        services.AddScoped<ChangePaymentPaidBy>();
        services.AddScoped<Get1099Summary>();
        services.AddScoped<GetPaymentSuggestions>();
        services.AddScoped<GetContractLaborCheck>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/vendors", async (VendorUseCases vendors, CancellationToken ct) =>
            Results.Ok(new { vendors = (await vendors.ListAsync(ct)).Select(Row) }));

        app.MapPost("/api/vendors", async (AddVendorRequest request, VendorUseCases vendors, CancellationToken ct) =>
            await WriteAsync(() => vendors.AddAsync(request.Name, request.Issue1099, request.TaxIdType, request.TaxId, ct, request.Tax)));

        app.MapPut("/api/vendors/{id:guid}", async (Guid id, EditVendorRequest request, VendorUseCases vendors, CancellationToken ct) =>
            await WriteAsync(() => vendors.EditAsync(id, request.Name, request.Issue1099, ct, request.Tax)));

        app.MapPut("/api/vendors/{id:guid}/tax-id", async (Guid id, ReplaceTaxIdRequest request, VendorUseCases vendors, CancellationToken ct) =>
            await WriteAsync(() => vendors.ReplaceTaxIdAsync(id, request.TaxIdType, request.TaxId, ct)));

        // The 1099 vendor summary for one tax year (recordkeeping support only; not tax advice).
        app.MapGet("/api/vendors/1099", async (int? year, Get1099Summary summary, [FromServices] IBookSettingsStore settings, CancellationToken ct) =>
        {
            var taxYear = year ?? (await settings.GetAsync(ct))?.TaxYear ?? DateTime.UtcNow.Year;
            var result = await summary.HandleAsync(taxYear, ct);
            var rows = result.Vendors.Select(VendorRow).ToList();
            return Results.Ok(new
            {
                year = result.Year,
                limit = result.Limit,
                limitSource = result.LimitSource,
                noLimitMessage = result.NoLimitMessage,
                cardNote = result.CardNote,
                notKnownNote = result.NotKnownNote,
                note = "Recordkeeping support only; not tax advice.",
                vendors = rows
            });
        });

        app.MapGet("/api/vendors/contract-labor", async (int? year, GetContractLaborCheck check, [FromServices] IBookSettingsStore settings, CancellationToken ct) =>
        {
            var taxYear = year ?? (await settings.GetAsync(ct))?.TaxYear ?? DateTime.UtcNow.Year;
            var result = await check.HandleAsync(taxYear, ct);
            return Results.Ok(new { year = result.Year, total = result.Total, rows = result.Rows });
        });

        // Suggested payments for a vendor: posted, unreversed, unlinked entries whose memo shares a whole word with the vendor name. Never linked until POSTed.
        app.MapGet("/api/vendors/{id:guid}/payment-suggestions", async (Guid id, int? year, GetPaymentSuggestions suggestions,
                [FromServices] IBookSettingsStore settings, CancellationToken ct) =>
        {
            var taxYear = year ?? (await settings.GetAsync(ct))?.TaxYear ?? DateTime.UtcNow.Year;
            var result = await suggestions.HandleAsync(id, taxYear, ct);
            return Results.Ok(new
            {
                suggestions = result.Select(s => new
                {
                    entryId = s.EntryId,
                    date = s.Date,
                    memo = s.Memo,
                    amount = s.Amount,
                    paidBy = PaidBy.NotKnown,
                    reversed = false
                })
            });
        });

        app.MapPost("/api/vendors/{id:guid}/payments", async (Guid id, LinkPaymentsRequest request, LinkPayments link, CancellationToken ct) =>
            await WriteAsync(async () =>
            {
                var rows = await link.HandleAsync(new LinkPaymentsCommand(id, request.Payments, "local"), ct);
                return new
                {
                    linked = rows.Count,
                    payments = rows.Select(p => (object)new { id = p.Id, entryId = p.EntryId, paidBy = p.PaidBy }).ToList()
                };
            }));

        // Correct how one linked payment was made ("how paid" can be fixed after linking).
        app.MapPut("/api/vendors/{id:guid}/payments/{entryId:guid}", async (Guid id, Guid entryId, ChangePaymentPaidByRequest request, ChangePaymentPaidBy change, CancellationToken ct) =>
            await WriteAsync(async () =>
            {
                var row = await change.HandleAsync(new ChangePaymentPaidByCommand(id, entryId, request.PaidBy, "local"), ct);
                return new { entryId = row.EntryId, paidBy = row.PaidBy };
            }));

        app.MapDelete("/api/vendors/{id:guid}/payments/{entryId:guid}", async (Guid id, Guid entryId, UnlinkPayment unlink, CancellationToken ct) =>
            await WriteAsync(async () =>
            {
                await unlink.HandleAsync(id, entryId, "local", ct);
                return new { unlinked = entryId };
            }));
    }

    private static async Task<IResult> WriteAsync(Func<Task<VendorRow>> action)
    {
        try
        {
            return Results.Ok(Row(await action()));
        }
        catch (VendorDuplicateException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (VendorNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (VendorInputException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (VaultException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static async Task<IResult> WriteAsync(Func<Task<object>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (VendorDuplicateException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (VendorNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (VendorPaymentNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (VendorPaymentConflictException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (VendorInputException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (LedgerRuleException ex)
        {
            // VaultException derives from LedgerRuleException and lands here too.
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static object Row(VendorRow row) => new
    {
        id = row.Id,
        name = row.Name,
        issue1099 = row.Issue1099,
        taxIdType = row.TaxIdType,
        taxIdLastFour = row.TaxIdLastFour,
        tax = row.Tax,
    };

    private static object VendorRow(Vendor1099Row row) => new
    {
        vendorId = row.VendorId,
        name = row.Name,
        issue1099 = row.Issue1099,
        taxIdType = row.TaxIdKind,
        taxIdLastFour = row.TaxIdLastFour,
        taxId = row.TaxId,
        paidTotal = row.PaidTotal,
        countedTotal = row.CountedTotal,
        cardTotal = row.CardTotal,
        hasNotKnown = row.HasNotKnown,
        hasReversed = row.HasReversed,
        status = row.Status,
        payments = row.Payments.Select(p => new
        {
            entryId = p.EntryId,
            date = p.Date,
            amount = p.Amount,
            paidBy = p.PaidBy,
            reversed = p.Reversed
        })
    };
}
