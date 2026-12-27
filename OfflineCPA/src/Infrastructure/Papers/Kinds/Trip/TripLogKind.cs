using Domain.Enums;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;

namespace Infrastructure.Papers.Kinds.Trip;

/// <summary>
/// The trip log kind: a log of business trips (CSV, text, Word or PDF). Rule-based detector,
/// template-mapped records, and the odometer, purpose and personal-trip checks. Rules, never AI.
/// Fields follow IRS Publication 463 chapter 5: the date of each use, the business destination,
/// the business purpose, and the mileage for each business use [Moderate 1/1, irs.gov/publications/p463 ch. 5].
/// Business miles reach Schedule C line 9 at the IRS standard rate, report-only.
/// </summary>
public sealed class TripLogKind : IPaperKind
{
    public const string KindId = "trip-log";

    public string Id => KindId;
    public string DisplayName => "Trip log (mileage)";
    public string DestinationLabel => "Goes to: Mileage log";
    public bool Enabled => true;

    public string AddLabel(int count) => $"Add {KindParsing.Count(count, "trip")} to the mileage log";

    public IReadOnlyList<PaperField> Fields { get; } = new[]
    {
        new PaperField("date", true, "The day of the trip.", PaperFieldType.Date),
        new PaperField("destination", true, "Where you went.", PaperFieldType.Text),
        new PaperField("purpose", true, "The business purpose of the trip.", PaperFieldType.Text),
        new PaperField("miles", false, "Miles driven, when the log gives miles directly.", PaperFieldType.Number),
        new PaperField("odometerStart", false, "Odometer at the start, when the log gives readings.", PaperFieldType.Number),
        new PaperField("odometerEnd", false, "Odometer at the end, when the log gives readings.", PaperFieldType.Number),
        new PaperField("startingPoint", false, "Where the trip started.", PaperFieldType.Text),
        new PaperField("vehicle", false, "Which vehicle was used.", PaperFieldType.Text),
        new PaperField("personal", false, "A flag column marking personal trips.", PaperFieldType.Text)
    };

    private static readonly string[] MilesWords = { "miles", "mileage", "odometer" };
    private static readonly string[] DestinationWords = { "destination", "where to", "to", "where" };
    private static readonly string[] PurposeWords = { "purpose", "business purpose", "reason" };
    private static readonly string[] DateWords = { "date", "day", "trip date" };
    private static readonly string[] VehicleWords = { "vehicle", "car" };

    public KindSuggestion Score(PaperDocument document)
    {
        var evidence = new List<string>();
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        if (table is null || table.Rows.Count == 0)
            return new KindSuggestion(0, new[] { "No table was found on this paper." });

        var headers = table.Headers.Select(h => h.Trim().ToLowerInvariant()).ToList();
        bool Has(string[] words) => headers.Any(h => words.Any(h.Contains));
        var score = 0;
        if (Has(MilesWords)) { score += 35; evidence.Add("A miles or odometer column."); }
        if (Has(DestinationWords)) { score += 20; evidence.Add("A destination column."); }
        if (Has(PurposeWords)) { score += 20; evidence.Add("A business purpose column."); }
        if (Has(DateWords)) { score += 15; evidence.Add("A date column."); }
        if (Has(VehicleWords)) { score += 5; evidence.Add("A vehicle column."); }
        if (table.Rows.Count >= 2) { score += 5; evidence.Add("Several rows in one table."); }
        return new KindSuggestion(Math.Min(100, score), evidence);
    }

    public IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template)
    {
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()
            ?? throw new PaperReadException("No table was found on this paper.");
        var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
        var columns = new Dictionary<string, int?>();
        foreach (var field in Fields)
        {
            map.TryGetValue(field.Name, out var entry);
            columns[field.Name] = entry?.ResolveColumn(table.Headers);
        }

        // A trip type column left unmapped would count every trip as business, so read it by its header.
        if (columns["personal"] is null)
        {
            var found = table.Headers.ToList().FindIndex(h => h.Trim().ToLowerInvariant() is "trip type" or "type");
            if (found >= 0) columns["personal"] = found;
        }

        var records = new List<KindRecord>();
        foreach (var row in table.Rows)
        {
            string? Cell(int? column) => column is { } c && c < row.Count ? row[c].Text : null;
            var values = Fields.ToDictionary(f => f.Name, f => Cell(columns[f.Name]) ?? string.Empty);
            // A row with no date and no miles or odometer reading is not a trip.
            if (string.IsNullOrWhiteSpace(values["date"])
                && string.IsNullOrWhiteSpace(values["miles"])
                && string.IsNullOrWhiteSpace(values["odometerStart"])
                && string.IsNullOrWhiteSpace(values["odometerEnd"]))
                continue;
            records.Add(new KindRecord(values));
        }
        return records;
    }

    public IReadOnlyList<PaperCheck> Check(PaperDocument document, PaperTemplate template,
        IReadOnlyList<KindRecord> records, IReadOnlyList<StagedRow> existingRows,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null,
        AccountType? account = null)
    {
        var options = PaperOptions.Parse(template.OptionsJson);
        var trips = records.Select(r => Parse(r, options)).ToList();
        var checks = new List<PaperCheck>();

        // Odometer adds up: each trip's end is at or below the next trip's start, and miles equal end minus start.
        var ordered = trips.OrderBy(t => t.Date).ThenBy(t => t.Start).ToList();
        var odometerProblems = 0;
        for (var i = 0; i < ordered.Count; i++)
        {
            var t = ordered[i];
            if (t.HasOdometer && Math.Round(t.End - t.Start, 1) != Math.Round(t.Miles, 1)) odometerProblems++;
            if (i + 1 < ordered.Count && t.HasOdometer && ordered[i + 1].HasOdometer && t.End > ordered[i + 1].Start)
                odometerProblems++;
        }
        checks.Add(odometerProblems == 0
            ? new PaperCheck("Odometer adds up", PaperCheckStatus.Passed, "Miles match the odometer readings, with no gaps or overlaps.")
            : new PaperCheck("Odometer adds up", PaperCheckStatus.Warning,
                $"{odometerProblems} trip(s) have miles that do not equal end minus start, or an overlap with the next trip. Review them before adding."));

        // Every business trip has a business purpose; a missing one blocks Add until fixed or left out.
        var missingPurpose = trips.Count(t => !t.IsPersonal && string.IsNullOrWhiteSpace(t.Purpose));
        checks.Add(missingPurpose == 0
            ? new PaperCheck("Every business trip has a purpose", PaperCheckStatus.Passed, "Each business trip names its business purpose.")
            : new PaperCheck("Every business trip has a purpose", PaperCheckStatus.Warning,
                $"{missingPurpose} business trip(s) have no purpose. Type one on the check screen or leave that trip out; Add stays blocked until then."));

        // Trips already in the mileage log (same date, destination and miles) are marked and Add skips them.
        if (existingTrips is not null)
        {
            var duplicates = DuplicateNotes(template, records, null, existingTrips).Count(n => n is not null);
            checks.Add(duplicates == 0
                ? new PaperCheck("Already in the mileage log", PaperCheckStatus.Passed, "No trip is already in the mileage log.")
                : new PaperCheck("Already in the mileage log", PaperCheckStatus.Warning,
                    $"{duplicates} trip(s) are already in the mileage log and Add will skip them."));
        }

        // Personal trips stay in the log (so the year's total miles exist) but out of business miles.
        var personal = trips.Count(t => t.IsPersonal && !t.UnknownType);
        var commuting = trips.Count(t => t.IsCommuting);
        var unknown = trips.Count(t => t.UnknownType);
        checks.Add(commuting + unknown > 0
            ? new PaperCheck("Personal trips", PaperCheckStatus.Warning,
                $"{personal} personal and {commuting} commuting trip(s) are kept in the log for total miles, never counted as business miles."
                + (unknown > 0 ? $" {unknown} trip(s) have a trip type that is not business or commuting or personal; they are added as personal. Fix the file if that is wrong." : ""))
            : personal == 0
            ? new PaperCheck("Personal trips", PaperCheckStatus.Passed, "No trips are marked personal.")
            : new PaperCheck("Personal trips", PaperCheckStatus.Warning,
                $"{personal} trip(s) are marked personal: kept in the log for total miles, never counted as business miles."));

        // Business miles are only summed once every row has miles the log will accept.
        var badMiles = trips.Count(t => t.Miles <= 0 || decimal.Round(t.Miles, 2) != t.Miles);
        var businessMiles = Math.Round(trips.Where(t => t.IsBusiness).Sum(t => t.Miles), 1);
        checks.Add(badMiles > 0
            ? new PaperCheck("Business miles", PaperCheckStatus.NotChecked,
                $"Not checked: {badMiles} row(s) have miles that are zero, negative or have more than 2 decimals. Leave them out or fix the file.")
            : new PaperCheck("Business miles", PaperCheckStatus.Passed,
                $"{businessMiles:0.0} business miles across {KindParsing.Count(trips.Count(t => t.IsBusiness), "trip")}. They reach Schedule C line 9 at the IRS standard rate."));

        return checks;
    }

    /// <summary>Parses one record into a typed trip. Miles come from the miles column, or end minus start.</summary>
    public static Trip Parse(KindRecord record, PaperOptions options)
    {
        var values = record.Values;
        if (!StatementKind.DateTryParse(values.GetValueOrDefault("date"), options, out var date))
            throw new PaperReadException("A row has no readable date.");
        var hasMiles = KindParsing.NumberTryParse(values.GetValueOrDefault("miles"), out var miles);
        var hasStart = KindParsing.NumberTryParse(values.GetValueOrDefault("odometerStart"), out var start);
        var hasEnd = KindParsing.NumberTryParse(values.GetValueOrDefault("odometerEnd"), out var end);
        if (!hasMiles)
        {
            if (!hasStart || !hasEnd)
                throw new PaperReadException("A row has neither miles nor an odometer start and end.");
            miles = end - start;
        }
        if (!hasStart) start = 0m;
        if (!hasEnd) end = hasStart ? start + miles : 0m;
        var purpose = values.GetValueOrDefault("purpose") ?? string.Empty;
        // The flag column holds yes/no or a trip type. Anything else is never counted as business.
        var flag = (values.GetValueOrDefault("personal") ?? string.Empty).Trim().ToLowerInvariant();
        var commuting = flag == "commuting";
        var unknown = flag is not ("" or "business" or "no" or "n" or "false" or "0" or "commuting" or "personal")
            && !KindParsing.IsPersonal(null, flag);
        var personal = !commuting && (flag == "personal" || unknown || KindParsing.IsPersonal(purpose, flag));
        return new Trip(date, purpose, miles, start, end,
            values.GetValueOrDefault("destination") ?? string.Empty,
            values.GetValueOrDefault("startingPoint") ?? string.Empty,
            values.GetValueOrDefault("vehicle") ?? string.Empty,
            personal,
            hasStart && hasEnd,
            commuting,
            unknown);
    }

    public sealed record Trip(
        DateOnly Date, string Purpose, decimal Miles, decimal Start, decimal End,
        string Destination, string StartingPoint, string Vehicle, bool IsPersonal, bool HasOdometer,
        bool IsCommuting, bool UnknownType)
    {
        public bool IsBusiness => !IsPersonal && !IsCommuting;
    }

    /// <summary>Marks each row that is already in the mileage log (same date, destination and miles, any trip).</summary>
    public IReadOnlyList<string?> DuplicateNotes(PaperTemplate template, IReadOnlyList<KindRecord> records,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null)
    {
        if (existingTrips is null) return records.Select(_ => (string?)null).ToList();
        var options = PaperOptions.Parse(template.OptionsJson);
        return records.Select(r =>
        {
            var t = Parse(r, options);
            var duplicate = existingTrips.Any(e => e.Date == t.Date && e.Miles == t.Miles
                && string.Equals(e.Destination.Trim(), t.Destination.Trim(), StringComparison.OrdinalIgnoreCase));
            return duplicate ? "Already in the mileage log" : (string?)null;
        }).ToList();
    }
}
