using Application.Interfaces;
using Application.Ledger;
using Domain.Ledger;
using Domain.Entities;

namespace Application.Mileage;

public sealed record VehicleInfoView(
    int Year, DateOnly? PlacedInService, decimal BusinessMiles, decimal CommutingMiles, decimal OtherMiles, decimal TotalMiles,
    bool? PersonalUse, bool? OtherVehicle, bool? Evidence, bool? WrittenEvidence, IReadOnlyList<string> Vehicles);

/// <summary>Schedule C Part IV: lines 44a to 44c from the trip log (all vehicles together), the rest as typed.</summary>
public sealed class GetVehicleInfo(IMileageLogStore trips, IVehicleAnswersStore store)
{
    public async Task<VehicleInfoView> HandleAsync(int year, CancellationToken ct = default)
    {
        var inYear = (await trips.ListAsync(ct)).Where(t => t.Date.Year == year).ToList();
        var commuting = inYear.Where(t => t.IsCommuting).Sum(t => t.Miles);
        var other = inYear.Where(t => t.IsPersonal).Sum(t => t.Miles);
        var total = inYear.Sum(t => t.Miles);
        var a = await store.GetAsync(year, ct) ?? new VehicleAnswers { TaxYear = year };
        return new(year, a.PlacedInService, total - commuting - other, commuting, other, total,
            a.PersonalUse, a.OtherVehicle, a.Evidence, a.WrittenEvidence,
            inYear.Where(t => !string.IsNullOrWhiteSpace(t.Vehicle)).Select(t => t.Vehicle!).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }
}

public sealed class SaveVehicleAnswers(IVehicleAnswersStore store, ILedgerStore ledger, IClock clock)
{
    public async Task HandleAsync(VehicleAnswers answers, CancellationToken ct = default)
    {
        await ledger.EnsureOpenForDateAsync(new DateOnly(answers.TaxYear, 12, 31), ct);
        await store.SaveAsync(answers, ct);
        await ExpenseTripAudit.TaxAnswersSavedAsync(ledger, clock, "Part IV", answers.TaxYear, ct);
        await ledger.SaveChangesAsync(ct);
    }
}
