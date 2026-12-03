namespace Domain.Entities;

/// <summary>One trip, kept as a record for a CPA. Personal trips stay in the log but out of business miles.</summary>
public class MileageLogEntry
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public DateOnly Date { get; private set; }
    public string Purpose { get; private set; } = string.Empty;
    public decimal Miles { get; private set; }
    public decimal StartOdometer { get; private set; }
    public decimal EndOdometer { get; private set; }
    /// <summary>Where the trip went. IRS Publication 463 chapter 5 lists the business destination as a vehicle element [Moderate 1/1, irs.gov/publications/p463 ch. 5].</summary>
    public string Destination { get; private set; } = string.Empty;
    public string StartingPoint { get; private set; } = string.Empty;
    public string Vehicle { get; private set; } = string.Empty;
    /// <summary>The inbox paper this trip was read from, if any.</summary>
    public Guid? SourcePaperId { get; private set; }
    /// <summary>Trips the paper marks personal stay out of business miles.</summary>
    public bool IsPersonal { get; private set; }

    private MileageLogEntry()
    {
    }

    public static MileageLogEntry Create(DateOnly date, string purpose, decimal miles, decimal startOdometer, decimal endOdometer)
        => Record(date, purpose, miles, startOdometer, endOdometer, string.Empty, string.Empty, string.Empty, null, false);

    /// <summary>
    /// Records a trip. Miles must be above zero and fit between the odometer readings;
    /// a trip with both readings has miles equal to end minus start (checked by the kind, one decimal).
    /// </summary>
    public static MileageLogEntry Record(DateOnly date, string purpose, decimal miles, decimal startOdometer,
        decimal endOdometer, string destination, string startingPoint, string vehicle, Guid? sourcePaperId, bool isPersonal)
    {
        if (!isPersonal && string.IsNullOrWhiteSpace(purpose))
        {
            throw new ArgumentException("A business trip needs a purpose.", nameof(purpose));
        }

        if (startOdometer < 0 || miles <= 0 || miles > endOdometer - startOdometer + 0.05m)
        {
            throw new ArgumentException("Miles must be above zero and fit between the odometer readings.", nameof(miles));
        }

        return new MileageLogEntry
        {
            Date = date,
            Purpose = purpose.Trim(),
            Miles = miles,
            StartOdometer = startOdometer,
            EndOdometer = endOdometer,
            Destination = destination.Trim(),
            StartingPoint = startingPoint.Trim(),
            Vehicle = vehicle.Trim(),
            SourcePaperId = sourcePaperId,
            IsPersonal = isPersonal
        };
    }
}
