using Application.Ledger;
using Application.Interfaces;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Mileage;

public sealed record MileageTripDto(
    Guid Id, DateOnly Date, string Purpose, decimal Miles, decimal StartOdometer, decimal EndOdometer,
    string Destination, string StartingPoint, string Vehicle, Guid? SourcePaperId, bool IsPersonal);

public sealed record VehicleTotal(string Vehicle, decimal BusinessMiles, decimal TotalMiles);

public sealed record MileageYearDto(
    int Year, IReadOnlyList<MileageTripDto> Trips, decimal TotalBusinessMiles, decimal TotalMiles,
    IReadOnlyList<VehicleTotal> ByVehicle);

/// <summary>Lists the mileage log for one year, with business miles and total miles in total and by vehicle. Personal trips count toward total miles only.</summary>
public sealed class GetMileageLog(IMileageLogStore store)
{
    public async Task<MileageYearDto> HandleAsync(int? year, CancellationToken ct = default)
    {
        var all = await store.ListAsync(ct);
        var y = year ?? (all.Count > 0 ? all[^1].Date.Year : DateTime.UtcNow.Year);
        var trips = all.Where(e => e.Date.Year == y)
            .Select(e => new MileageTripDto(e.Id, e.Date, e.Purpose, e.Miles, e.StartOdometer, e.EndOdometer,
                e.Destination, e.StartingPoint, e.Vehicle, e.SourcePaperId, e.IsPersonal))
            .ToList();
        var business = trips.Where(t => !t.IsPersonal).ToList();
        var byVehicle = trips
            .GroupBy(t => t.Vehicle.Length == 0 ? "(no vehicle named)" : t.Vehicle)
            .Select(g => new VehicleTotal(g.Key,
                g.Where(t => !t.IsPersonal).Sum(t => t.Miles),
                g.Sum(t => t.Miles)))
            .OrderByDescending(v => v.BusinessMiles)
            .ToList();
        return new MileageYearDto(y, trips, business.Sum(t => t.Miles),
            trips.Sum(t => t.Miles), byVehicle);
    }
}

public sealed record AddTripCommand(
    DateOnly Date, string Purpose, decimal Miles, decimal StartOdometer = 0m, decimal EndOdometer = 0m,
    string Destination = "", string StartingPoint = "", string Vehicle = "");

/// <summary>Adds one trip by hand with the same rules as a trip-log paper: a business trip needs a purpose,
/// the trip's date must fall in the book's tax year, and the trip's period must not be locked.</summary>
public sealed class AddTrip(IMileageLogStore store, IPiiMasker masker, ILedgerStore ledger, IClock clock, IBookSettingsStore settings)
{
    public async Task<Guid> HandleAsync(AddTripCommand command, CancellationToken ct = default)
    {
        await TripYearGuard.EnsureInTaxYearAsync(settings, command.Date, ct);
        await ledger.EnsureOpenForDateAsync(command.Date, ct);
        var entry = MileageLogEntry.Record(command.Date, masker.Mask(command.Purpose), command.Miles,
            command.StartOdometer, command.EndOdometer, masker.Mask(command.Destination),
            masker.Mask(command.StartingPoint), masker.Mask(command.Vehicle), null, isPersonal: false);
        // The audit row joins the same unit of work, so the store's one save writes the trip and its row.
        await ExpenseTripAudit.TripCreatedAsync(ledger, clock, entry, ct);
        await store.AddAsync(entry, ct);
        return entry.Id;
    }
}

/// <summary>
/// BG-187: deletes one trip. Only in an unlocked year — a locked year's mileage feeds
/// the Schedule C car-and-truck line, so the lock guard refuses before anything is removed.
/// The delete is audit-logged.
/// </summary>
/// <summary>BG-146: change one trip. Both the old and the new date must be in an open year.</summary>
public sealed class UpdateTrip(IMileageLogStore store, IPiiMasker masker, ILedgerStore ledger, IClock clock, IBookSettingsStore settings)
{
    public async Task HandleAsync(Guid id, AddTripCommand command, CancellationToken ct = default)
    {
        var trip = (await store.ListAsync(ct)).FirstOrDefault(t => t.Id == id)
            ?? throw new LedgerRuleException("That trip is not in the mileage log.");
        await TripYearGuard.EnsureInTaxYearAsync(settings, command.Date, ct);
        await ledger.EnsureOpenForDateAsync(trip.Date, ct);
        await ledger.EnsureOpenForDateAsync(command.Date, ct);
        trip.Change(MileageLogEntry.Record(command.Date, masker.Mask(command.Purpose), command.Miles,
            command.StartOdometer, command.EndOdometer, masker.Mask(command.Destination),
            masker.Mask(command.StartingPoint), masker.Mask(command.Vehicle), trip.SourcePaperId, trip.IsPersonal));
        await ExpenseTripAudit.TripChangedAsync(ledger, clock, trip, ct);
        await store.SaveChangesAsync(ct);
        await ledger.SaveChangesAsync(ct);
    }
}

public sealed class DeleteTrip(IMileageLogStore store, ILedgerStore ledger, IClock clock)
{
    public async Task HandleAsync(Guid id, CancellationToken ct = default)
    {
        var trips = await store.ListAsync(ct);
        var trip = trips.FirstOrDefault(t => t.Id == id)
            ?? throw new LedgerRuleException("That trip is not in the mileage log.");
        await ledger.EnsureOpenForDateAsync(trip.Date, ct);
        await store.DeleteAsync(id, ct);
        await ExpenseTripAudit.TripDeletedAsync(ledger, clock, trip, ct);
        await store.SaveChangesAsync(ct);
        await ledger.SaveChangesAsync(ct);
    }
}
