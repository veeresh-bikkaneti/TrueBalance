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

    /// <summary>TD-046: home to work and back. Counts toward total miles only.</summary>
    public bool IsCommuting { get; private set; }

    public bool IsBusiness => !IsPersonal && !IsCommuting;

    private MileageLogEntry()
    {
    }

    /// <summary>Takes another trip's validated fields. The id and the source paper stay.</summary>
    public void Change(MileageLogEntry to)
    {
        (Date, Purpose, Miles, StartOdometer, EndOdometer) = (to.Date, to.Purpose, to.Miles, to.StartOdometer, to.EndOdometer);
        (Destination, StartingPoint, Vehicle) = (to.Destination, to.StartingPoint, to.Vehicle);
        (IsPersonal, IsCommuting) = (to.IsPersonal, to.IsCommuting);
    }

    public static MileageLogEntry Create(DateOnly date, string purpose, decimal miles, decimal startOdometer, decimal endOdometer)
        => Record(date, purpose, miles, startOdometer, endOdometer, string.Empty, string.Empty, string.Empty, null, false);

    /// <summary>
    /// Records a trip. Miles must be above zero with at most two decimal places; odometer readings
    /// are optional when both are zero, and when given must both be present, non-negative, with
    /// miles fitting between start and end (0.05 tolerance). Every refusal is a plain sentence.
    /// </summary>
    public static MileageLogEntry Record(DateOnly date, string purpose, decimal miles, decimal startOdometer,
        decimal endOdometer, string destination, string startingPoint, string vehicle, Guid? sourcePaperId, bool isPersonal,
        bool isCommuting = false)
    {
        if (!isPersonal && !isCommuting && string.IsNullOrWhiteSpace(purpose))
        {
            throw new ArgumentException("A business trip needs a purpose.");
        }

        if (miles <= 0m)
        {
            throw new ArgumentException("Miles must be greater than zero.");
        }

        if (miles != decimal.Round(miles, 2))
        {
            throw new ArgumentException("Miles can have at most two decimal places.");
        }

        if (startOdometer < 0m || endOdometer < 0m)
        {
            throw new ArgumentException("Odometer readings cannot be negative.");
        }

        if ((startOdometer > 0m) != (endOdometer > 0m))
        {
            throw new ArgumentException("Enter both odometer readings, or leave both blank.");
        }

        if (endOdometer > 0m && (endOdometer < startOdometer || miles > endOdometer - startOdometer + 0.05m))
        {
            throw new ArgumentException("Miles must fit between the odometer readings.");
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
            IsPersonal = isPersonal,
            IsCommuting = isCommuting
        };
    }
}
