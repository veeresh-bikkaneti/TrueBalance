namespace Application.Reports;

public enum ReportKind
{
    TrialBalance,
    ProfitAndLoss,
    BalanceSheet,
    GeneralLedger,
    TaxLineSummary,
    ScheduleCMap,
    ReceiptsIndex,
    MileageLog,
    ExpenseList,
    Vendor1099Summary,
    EventLog,
    CashFlow,
    Reconciliation
}

/// <summary>
/// Which report to build, for which tax year. From and To together are a custom
/// range; leave both empty for the calendar year. Free text is always masked.
/// </summary>
public sealed record ReportQuery(ReportKind Kind, int TaxYear, DateOnly? From = null, DateOnly? To = null)
{
    /// <summary>Full tax year when the caller did not pass dates, so a year-only call stays put.</summary>
    public ReportRange Range
    {
        get
        {
            if (From is DateOnly from && To is DateOnly to)
                return ReportRange.Custom(from, to);
            if (From is not null || To is not null)
                throw new ArgumentException("A custom range needs both a start and an end date.");
            return ReportRange.ForYear(TaxYear);
        }
    }

    public bool IsCalendarYear =>
        Range.From == new DateOnly(TaxYear, 1, 1) && Range.To == new DateOnly(TaxYear, 12, 31);
}

/// <summary>Inclusive calendar range. Month, quarter and year never use a fiscal start.</summary>
public readonly record struct ReportRange(DateOnly From, DateOnly To)
{
    public static ReportRange ForYear(int year) =>
        new(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));

    public static ReportRange ForMonth(int year, int month)
    {
        if (month is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(month), "Month must be 1 through 12.");
        var from = new DateOnly(year, month, 1);
        return new(from, from.AddMonths(1).AddDays(-1));
    }

    public static ReportRange ForQuarter(int year, int quarter)
    {
        if (quarter is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(quarter), "Quarter must be 1 through 4.");
        var from = new DateOnly(year, (quarter - 1) * 3 + 1, 1);
        return new(from, from.AddMonths(3).AddDays(-1));
    }

    public static ReportRange Custom(DateOnly from, DateOnly to)
    {
        if (to < from)
            throw new ArgumentOutOfRangeException(nameof(to), "The end date is before the start date.");
        return new(from, to);
    }
}

/// <summary>
/// One rendered report: a machine name, a title, column headers and pre-formatted
/// text rows. Money is already a string with two decimals; an exporter never does math.
/// </summary>
public sealed record ReportData(
    string Name,
    string Title,
    string PeriodLabel,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>A report plus the pre-export warnings (unbalanced books, unposted rows, unreconciled accounts).</summary>
public sealed record ReportResult(ReportData Report, IReadOnlyList<string> Warnings, string? Basis = null);
