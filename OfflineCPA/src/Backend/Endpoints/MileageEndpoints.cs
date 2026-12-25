using Application.Interfaces;
using Application.Mileage;
using Application.Vendors;
using Domain.Entities;
using Domain.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record AddTripRequest(
    string Date, string Purpose, decimal Miles, decimal StartOdometer, decimal EndOdometer,
    string Destination, string StartingPoint, string Vehicle, string? TripType = null);

public sealed record VehicleAnswersRequest(
    string? PlacedInService, bool? PersonalUse, bool? OtherVehicle, bool? Evidence, bool? WrittenEvidence);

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
        services.TryAddScoped<DeleteTrip>();
        services.TryAddScoped<UpdateTrip>();
        services.TryAddScoped<GetVehicleInfo>();
        services.TryAddScoped<SaveVehicleAnswers>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mileage", async (int? year, GetMileageLog useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, () => useCase.HandleAsync(year, ct))).WithName("GetMileageLog");

        app.MapGet("/api/mileage/vehicle", async (int year, GetVehicleInfo useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, () => useCase.HandleAsync(year, ct))).WithName("GetVehicleInfo");

        app.MapPut("/api/mileage/vehicle", async (int year, VehicleAnswersRequest request, SaveVehicleAnswers useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, async () =>
            {
                var placed = string.IsNullOrWhiteSpace(request.PlacedInService)
                    ? (DateOnly?)null
                    : AppDateParser.Parse(request.PlacedInService, "placed in service date");
                await useCase.HandleAsync(new VehicleAnswers
                {
                    TaxYear = year, PlacedInService = placed, PersonalUse = request.PersonalUse,
                    OtherVehicle = request.OtherVehicle, Evidence = request.Evidence, WrittenEvidence = request.WrittenEvidence,
                }, ct);
                return Results.Ok(new { saved = year });
            })).WithName("SaveVehicleAnswers");

        app.MapPost("/api/mileage", async (AddTripRequest request, AddTrip useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, async () =>
            {
                // BG-157: one date parser for every write path.
                var date = AppDateParser.Parse(request.Date, "trip date");
                var id = await useCase.HandleAsync(new AddTripCommand(date, request.Purpose, request.Miles,
                    request.StartOdometer, request.EndOdometer, request.Destination, request.StartingPoint,
                    request.Vehicle, request.TripType), ct);
                return new { id };
            })).WithName("AddTrip");

        app.MapPut("/api/mileage/{id:guid}", async (Guid id, AddTripRequest request, UpdateTrip useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, async () =>
            {
                var date = AppDateParser.Parse(request.Date, "trip date");
                await useCase.HandleAsync(id, new AddTripCommand(date, request.Purpose, request.Miles,
                    request.StartOdometer, request.EndOdometer, request.Destination, request.StartingPoint,
                    request.Vehicle, request.TripType), ct);
                return Results.Ok(new { updated = id });
            })).WithName("UpdateTrip");

        // BG-187: delete one trip, only in an unlocked year, audit-logged.
        app.MapDelete("/api/mileage/{id:guid}", async (Guid id, DeleteTrip useCase, IPiiMasker masker, CancellationToken ct)
            => await RunAsync(masker, async () =>
            {
                await useCase.HandleAsync(id, ct);
                return Results.Ok(new { deleted = id });
            })).WithName("DeleteTrip");
    }

    internal static async Task<IResult> RunAsync<T>(IPiiMasker masker, Func<Task<T>> action)
        => await ApiErrors.RunAsync(masker, action);
}
