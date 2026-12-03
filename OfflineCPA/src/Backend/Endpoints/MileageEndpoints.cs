using Application.Interfaces;
using Application.Mileage;
using Application.Vendors;
using Domain.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record AddTripRequest(
    string Date, string Purpose, decimal Miles, decimal StartOdometer, decimal EndOdometer,
    string Destination, string StartingPoint, string Vehicle);

/// <summary>
/// The mileage log routes: list one year with totals by vehicle, and add one trip by hand with the
/// same rules as a trip-log paper. Masked text only; "Unlock the books first." while locked.
/// </summary>
public sealed class MileageEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<GetMileageLog>();
        services.TryAddScoped<AddTrip>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mileage", async (int? year, GetMileageLog useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, () => useCase.HandleAsync(year, ct))).WithName("GetMileageLog");

        app.MapPost("/api/mileage", async (AddTripRequest request, AddTrip useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, async () =>
            {
                if (!DateOnly.TryParse(request.Date, out var date))
                    throw new LedgerRuleException("The trip date is not readable. Use yyyy-MM-dd.");
                var id = await useCase.HandleAsync(new AddTripCommand(date, request.Purpose, request.Miles,
                    request.StartOdometer, request.EndOdometer, request.Destination, request.StartingPoint,
                    request.Vehicle), ct);
                return new { id };
            })).WithName("AddTrip");
    }

    internal static async Task<IResult> RunAsync<T>(IPiiMasker masker, Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (LedgerRuleException ex)
        {
            return Results.BadRequest(new { error = masker.Mask(ex.Message) });
        }
        catch (VendorPaymentConflictException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (VendorNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { error = masker.Mask(ex.Message) });
        }
    }
}
