namespace Domain.Entities;

/// <summary>The typed answers for Schedule C Part IV, one row per tax year. Miles come from the trip log, not from here.</summary>
public class VehicleAnswers
{
    public int TaxYear { get; set; }
    public DateOnly? PlacedInService { get; set; }
    public bool? PersonalUse { get; set; }
    public bool? OtherVehicle { get; set; }
    public bool? Evidence { get; set; }
    public bool? WrittenEvidence { get; set; }
}
