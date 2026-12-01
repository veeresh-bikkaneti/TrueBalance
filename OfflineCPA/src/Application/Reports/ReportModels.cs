namespace Application.Reports;

public enum ReportKind
{
    TrialBalance,
    ProfitAndLoss,
    BalanceSheet,
    GeneralLedger,
    TaxLineSummary,
    Vendor1099Summary,
    ReceiptsIndex
}

/// <summary>Which report to build, for which tax year, and whether free text keeps full values.</summary>
public sealed record ReportQuery(ReportKind Kind, int TaxYear, bool IncludeFullTin);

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
public sealed record ReportResult(ReportData Report, IReadOnlyList<string> Warnings);
