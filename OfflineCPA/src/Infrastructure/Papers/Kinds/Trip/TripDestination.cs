using Application.Ledger;
using Application.Interfaces;
using Application.Mileage;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds.Trip;

/// <summary>
/// The trip log destination: confirmed trips become mileage log entries. Personal trips are kept
/// with IsPersonal so the year's total miles exist, but never count as business miles. A business
/// trip with no purpose blocks Add until it is fixed or left out; left-out rows are not saved at all.
/// A trip dated outside the book's tax year is refused by the same guard the by-hand add uses.
/// </summary>
public sealed class TripDestination(IMileageLogStore mileage, ILedgerStore ledger, IClock clock, IBookSettingsStore settings) : IPaperKindDestination
{
    public string KindId => TripLogKind.KindId;

    public async Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, IReadOnlyCollection<int>? skipRows = null,
        CancellationToken ct = default)
    {
        if (kind.Id != TripLogKind.KindId)
            throw new LedgerRuleException("This kind of paper has no destination yet.");

        var options = PaperOptions.Parse(template.OptionsJson);
        var trips = records.Select(r => TripLogKind.Parse(r, options)).ToList();

        var added = 0;
        foreach (var (trip, index) in trips.Select((t, i) => (t, i)))
        {
            if (skipRows is not null && skipRows.Contains(index)) continue;
            if (!trip.IsPersonal && string.IsNullOrWhiteSpace(trip.Purpose))
                throw new LedgerRuleException(
                    $"Trip {index + 1} has no business purpose. Type one on the check screen or leave that trip out.");
            await TripYearGuard.EnsureInTaxYearAsync(settings, trip.Date, ct);
            var entry = MileageLogEntry.Record(trip.Date, trip.Purpose, trip.Miles, trip.Start, trip.End,
                trip.Destination, trip.StartingPoint, trip.Vehicle, paper.Id, trip.IsPersonal, trip.IsCommuting);
            // The audit row joins the store's one save, so the trip and its row land together.
            await ExpenseTripAudit.TripCreatedAsync(ledger, clock, entry, ct);
            await mileage.AddAsync(entry, ct);
            added++;
        }

        return new AddPaperResult("mileage-log", paper.Id, added);
    }

    /// <summary>BG-219: the paper's rows are on file as mileage entries, so a second Add answers where they went.</summary>
    public async Task<AddPaperResult?> AlreadyDeliveredAsync(PaperRecord paper, CancellationToken ct = default)
        => (await mileage.ListAsync(ct)).Any(t => t.SourcePaperId == paper.Id)
            ? new AddPaperResult("mileage-log", paper.Id, 0)
            : null;
}
