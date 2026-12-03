using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds.Trip;

/// <summary>
/// The trip log destination: confirmed trips become mileage log entries. Personal trips are left
/// out of business miles; a business trip with no purpose blocks Add until it is fixed or left out.
/// </summary>
public sealed class TripDestination(IMileageLogStore mileage, IClock clock) : IPaperKindDestination
{
    public string KindId => TripLogKind.KindId;

    public async Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, CancellationToken ct = default)
    {
        if (kind.Id != TripLogKind.KindId)
            throw new LedgerRuleException("This kind of paper has no destination yet.");

        var options = PaperOptions.Parse(template.OptionsJson);
        var trips = records.Select(r => TripLogKind.Parse(r, options)).ToList();

        var added = 0;
        var leftOut = 0;
        foreach (var (trip, index) in trips.Select((t, i) => (t, i)))
        {
            if (trip.IsPersonal) { leftOut++; continue; }
            if (string.IsNullOrWhiteSpace(trip.Purpose))
                throw new LedgerRuleException(
                    $"Trip {index + 1} has no business purpose. Type one on the check screen or leave that trip out.");
            var entry = MileageLogEntry.Record(trip.Date, trip.Purpose, trip.Miles, trip.Start, trip.End,
                trip.Destination, trip.StartingPoint, trip.Vehicle, paper.Id, isPersonal: false);
            await mileage.AddAsync(entry, ct);
            added++;
        }

        _ = clock.UtcNow;
        return new AddPaperResult("mileage-log", paper.Id, added);
    }
}
