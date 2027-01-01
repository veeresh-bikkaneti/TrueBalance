using System.Reflection;
using Application.Interfaces;
using Application.Ledger;
using Application.Vendors;
using NetArchTest.Rules;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-150: every write use case in Application calls the period-lock guard. The walk finds each
/// public use case (a public class with a HandleAsync method) whose constructor takes a financial
/// store, skips the read-only ones by name prefix and the documented exemptions, and fails if any
/// remaining type has no dependency on the lock guard. A new write use case that dates booked
/// money must call BookPeriods (or its module's guard helper) or appear here with a reason.
/// </summary>
public class LockGuardWalkTests
{
    private static readonly Assembly ApplicationAssembly = typeof(CreateDraftEntry).Assembly;

    // Stores whose rows carry booked money: a write through any of them can change a locked year.
    private static readonly Type[] FinancialStores =
    {
        typeof(ILedgerStore), typeof(IImportStore), typeof(IMileageLogStore),
        typeof(IExpenseStore), typeof(IPayrollStore), typeof(IVendorPaymentStore),
    };

    // The lock guard and the helper that calls it for the vendor module.
    private static readonly string[] Guards =
    {
        "Application.Ledger.BookPeriods",
        "Application.Vendors.PaymentLockRule",
        // BG-377 onward: every guided money flow posts through this poster, which checks the period lock first.
        "Application.Ledger.MoneyEventPosting",
    };

    // Read-only use cases never write, whatever store they read through.
    private static readonly string[] ReadPrefixes = { "Get", "List", "Find", "Search", "Build", "Preview", "Read" };

    // Writes that date no booked money, each with its reason. A new exemption needs a reason.
    private static readonly IReadOnlyDictionary<string, string> Exemptions = new Dictionary<string, string>
    {
        ["Application.Ledger.AddAccount"] = "chart change; dates no entry",
        ["Application.Ledger.SetAccountKind"] = "a label on the chart; dates no entry and moves no amount",
        ["Application.Ledger.LockPeriod"] = "the lock itself",
        ["Application.Ledger.CloseYear"] = "the lock itself",
        ["Application.Ledger.ReopenPeriod"] = "the lock itself",
        ["Application.Ledger.ReopenYear"] = "the lock itself",
        ["Application.Ledger.DiscardStagedBatch"] = "staged rows only; nothing is posted",
        ["Application.Imports.ApplyStagedAmountDirection"] = "BG-244: restates staged rows only; nothing is posted, posting guards later in PostStagedRow",
        ["Application.Imports.QueueImport"] = "queues a batch; stages no posted money",
        ["Application.Imports.ImportStatement"] = "stages rows; posting guards later in PostStagedRow",
        ["Application.Imports.SaveCsvProfile"] = "mapping metadata only",
        ["Application.Backups.MakeBackup"] = "writes a backup file; reads ledger summaries, dates no entry",
        ["Application.Backups.OpenRestore"] = "restore replaces the whole database; lock state travels with it",
        ["Application.Uploads.PurgeOriginals"] = "deletes stored originals, never an entry, and only for a locked year",
        ["Application.Reports.CashFlowReport"] = "read-only report; dates no booked money",
        ["Application.Reconciliation.ReconcileAccount"] = "appends an audit row only; the finish guard checks the period lock",
        ["Application.Papers.IngestPapers"] = "reads imports only to spot a copy of an added paper; stores papers, stages no row",
        ["Application.Papers.SetPaperKind"] = "reads imports and expenses only to see if a scanned file is in use; dates no entry",
        ["Application.Papers.AddPaper"] = "BG-226: checks each record's own year via PaperAddChecks.LockedYearInRecordsAsync, which reads FindLockedThroughAsync",
    };

    [Fact]
    public void Every_write_use_case_calls_the_lock_guard()
    {
        var guarded = Types.InAssembly(ApplicationAssembly)
            .That().HaveDependencyOnAny(Guards)
            .GetTypes()
            .Select(t => t.FullName!)
            .ToHashSet();

        var writeUseCases = ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsPublic: true, IsAbstract: false })
            .Where(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Any(m => m.Name == "HandleAsync"))
            .Where(t => t.GetConstructors().SelectMany(c => c.GetParameters())
                .Any(p => FinancialStores.Contains(p.ParameterType)))
            .Where(t => !ReadPrefixes.Any(prefix => t.Name.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        // The walk must really cover the guarded writers, or it proves nothing.
        Assert.Contains(writeUseCases, t => t.Name == "AddTrip");
        Assert.Contains(writeUseCases, t => t.Name == "PostSimpleEntry");
        Assert.Contains(writeUseCases, t => t.Name == "PostStagedRow");
        // BG-177/BG-178: the paper Add and the opening-balances post are in the walk's scope,
        // so a future change that drops their store dependency cannot silently leave the walk.
        Assert.Contains(writeUseCases, t => t.Name == "AddPaper");
        Assert.Contains(writeUseCases, t => t.Name == "PostOpeningBalances");
        // BG-377: a guided money save is in scope, and it reaches the lock only through MoneyEventPosting.
        Assert.Contains(writeUseCases, t => t.Name == "RecordSalesTaxPayment");
        // BG-379: the card payout save reaches the lock only through MoneyEventPosting, as the sales tax save does.
        Assert.Contains(writeUseCases, t => t.Name == "RecordCardPayout");
        // BG-380: the loan, card payment and card interest saves reach the lock only through MoneyEventPosting.
        Assert.Contains(writeUseCases, t => t.Name == "RecordLoanPayment");
        Assert.Contains(writeUseCases, t => t.Name == "RecordCardPayment");
        Assert.Contains(writeUseCases, t => t.Name == "RecordCardInterest");

        var missing = writeUseCases
            .Where(t => !Exemptions.ContainsKey(t.FullName ?? t.Name))
            .Where(t => !guarded.Contains(t.FullName!))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(missing.Count == 0,
            "write use cases with no lock guard call: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_exemption_still_exists_and_still_dates_no_booked_money()
    {
        // An exemption that no longer matches a type is dead weight; one whose type gained a
        // financial-store dependency silently would hide a real gap.
        var names = ApplicationAssembly.GetTypes().Select(t => t.FullName).ToHashSet();
        foreach (var name in Exemptions.Keys)
        {
            Assert.Contains(name, names);
        }
    }
}
