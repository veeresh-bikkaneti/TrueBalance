using System.Text;
using Application.Interfaces;
using Application.Ledger;
using Application.Reports;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Pii;
using Infrastructure.Pii.Detectors;
using Infrastructure.Reporting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii.Fixtures;
using TrueBalance.Tests.Vendors;
using Xunit.Abstractions;

namespace TrueBalance.Tests.Pii;

/// <summary>
/// Person names are masked by local rules: known names anywhere, label fields only for the rest.
/// A second pass must not nest a token. Synthetic names only.
/// </summary>
public class PersonNameMaskingTests(ITestOutputHelper output)
{
    private static readonly string[] Known = ["Jane Q Public", "Sam Rivera", "Alex Kim", "Northwind Studio"];
    private const string Business = "Northwind Studio";

    private static MaskingPiiMasker BooksMasker() => new(Known, Business);

    private static string Mask(string text) => BooksMasker().Mask(text);

    [Fact]
    public void Label_patterns_mask_inside_the_name_field()
    {
        var logs = new MaskingPiiMasker();

        Assert.DoesNotContain("Pat Lee", logs.Mask("Name: Pat Lee"));
        Assert.DoesNotContain("Chris Ng", logs.Mask("Pay to: Chris Ng"));
        Assert.DoesNotContain("Morgan Blake", logs.Mask("Employee Morgan Blake starts"));
        Assert.DoesNotContain("Robin Shaw", logs.Mask("Bill to Robin Shaw"));
        Assert.Contains("[NAME", logs.Mask("Name: Jo"));
        Assert.DoesNotContain("Pat Lee", logs.Mask("Name: pat lee"));
        Assert.DoesNotContain("Operating Checking", logs.Mask("Name: Operating Checking"));
    }

    [Fact]
    public void Ordinary_title_case_stays_readable()
    {
        var logs = new MaskingPiiMasker();

        Assert.Equal("Operating Checking balance", logs.Mask("Operating Checking balance"));
        Assert.Equal("Total expenses this month", logs.Mask("Total expenses this month"));
        Assert.Equal("Employee count is three", logs.Mask("Employee count is three"));
        Assert.Equal("Bill to arrive Friday", logs.Mask("Bill to arrive Friday"));
        Assert.Equal("Name the file Operating Checking", logs.Mask("Name the file Operating Checking"));
        Assert.Contains("Sam Rivera", logs.Mask("Paid Sam Rivera"));
    }

    [Fact]
    public void Known_names_are_masked_and_the_business_name_stays()
    {
        var masked = Mask("Northwind Studio paid Jane Q Public");

        Assert.DoesNotContain("Jane Q Public", masked);
        Assert.Contains("Northwind Studio", masked);
        Assert.Contains("[NAME", masked);
        Assert.Equal("Northwind Studio invoice 12", Mask("Northwind Studio invoice 12"));
        Assert.DoesNotContain("sam rivera", Mask("sam rivera sent a bill"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Second_mask_does_not_nest_a_token()
    {
        var masker = new MaskingPiiMasker();
        const string once = "Fake payment [ACCT ****0123 fp:ab1234567890cdef]";

        var twice = masker.Mask(once);

        Assert.Equal(once, twice);
        Assert.DoesNotContain("[SSN", twice);
        Assert.Equal(Mask("Name: Pat Lee"), BooksMasker().Mask(Mask("Name: Pat Lee")));
    }

    [Fact]
    public async Task Gl_register_and_export_emit_the_same_masked_memo()
    {
        var masker = new MaskingPiiMasker();
        var once = masker.Mask("Pay to Ada Lovelace");
        var period = LedgerTestData.YearPeriod();
        var checking = LedgerTestData.Checking();
        var store = LedgerTestData.StoreWith(period);
        var entry = JournalEntry.CreateDraft(
            new DateOnly(2026, 6, 15),
            once,
            period,
            LedgerTestData.Lines((LedgerTestData.Expense(), 10m), (checking, -10m)),
            LedgerTestData.Now);
        entry.Post(period, LedgerTestData.Now);
        await store.AddEntryAsync(entry);

        var lines = await store.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue);
        var register = GetAccountRegister.Build(checking.Id, null, null, lines);
        var registerMemo = Assert.Single(register.Rows).Memo;

        var report = await new BuildReport(
            store,
            new FakeImportStore(),
            new FakeBookSettingsStore(),
            new QuietTaxMaps(),
            masker,
            new FakeMileageLogStore(),
            new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), new QuietTaxMaps()),
            new FakePaperStore()).HandleAsync(new ReportQuery(ReportKind.GeneralLedger, 2026));

        var glMemos = report.Report.Rows.Select(row => row[3]).Distinct().ToList();
        var glMemo = Assert.Single(glMemos);
        var csv = Encoding.UTF8.GetString(await new ReportFileExporter().ExportCsvAsync(report.Report));

        Assert.Equal(once, registerMemo);
        Assert.Equal(registerMemo, glMemo);
        Assert.Contains(registerMemo, csv);
        Assert.DoesNotContain("[SSN", csv);
    }

    [Fact]
    public void Name_corpus_scores_true_and_false_hits()
    {
        var samples = Corpus();
        Assert.True(samples.Count >= 30, $"corpus has {samples.Count} lines");

        var tp = 0;
        var fp = 0;
        var fn = 0;
        foreach (var sample in samples)
        {
            var masked = Mask(sample.Text);
            if (sample.Hide.Length == 0)
            {
                if (!string.Equals(masked, sample.Text, StringComparison.Ordinal) || masked.Contains("[NAME", StringComparison.Ordinal))
                {
                    fp++;
                }

                continue;
            }

            foreach (var span in sample.Hide)
            {
                var leaked = masked.Contains(span, StringComparison.OrdinalIgnoreCase);
                var token = masked.Contains("[NAME", StringComparison.Ordinal);
                if (!leaked && token)
                {
                    tp++;
                }
                else
                {
                    fn++;
                }
            }

            if (sample.Keep is not null && !masked.Contains(sample.Keep, StringComparison.Ordinal))
            {
                fp++;
            }
        }

        output.WriteLine($"TP={tp} FP={fp} FN={fn}");
        var expected = samples.Sum(s => s.Hide.Length);
        Assert.Equal(expected, tp);
        Assert.Equal(0, fp);
        Assert.Equal(0, fn);
    }

    [Fact]
    public void Books_refresh_known_names_for_the_masker()
    {
        var names = new MutableNames();
        var masker = new PiiMasker(
            Options.Create(new Infrastructure.Options.PiiOptions { FingerprintKey = FakePii.TestKeyBase64 }),
            PiiDetectors.All(),
            names);

        Assert.Equal("Paid Sam Rivera", masker.Mask("Paid Sam Rivera"));
        names.Set(["Sam Rivera"]);
        var masked = masker.Mask("Paid Sam Rivera");
        Assert.DoesNotContain("Sam Rivera", masked);
        Assert.Contains("[NAME", masked);
    }

    [Fact]
    public void Logs_without_a_book_still_mask_label_fields()
    {
        var logs = new MaskingPiiMasker();

        Assert.Contains("[NAME", logs.Mask("Employee: Jane Q Public"));
        Assert.Equal("Paid Jane Q Public", logs.Mask("Paid Jane Q Public"));
    }

    [Fact]
    public async Task Vendor_name_on_the_books_stays_plaintext()
    {
        var masker = BooksMasker();
        var store = new FakeVendorStore();
        var use = new VendorUseCases(store, masker, new UnusedCipher());

        var row = await use.AddAsync("Sam Rivera", false, null, null);

        Assert.Contains("[NAME", masker.Mask("Paid Sam Rivera today"));
        Assert.Equal("Sam Rivera", row.Name);
        Assert.Equal("Sam Rivera", Assert.Single(store.Vendors).Name);
    }

    [Fact]
    public void Known_names_come_from_vendors_payees_and_skip_the_business()
    {
        var vendors = new FakeVendorStore();
        vendors.Vendors.Add(new Vendor { Id = Guid.NewGuid(), Name = "Sam Rivera" });
        vendors.Vendors.Add(new Vendor { Id = Guid.NewGuid(), Name = "Northwind Studio" });
        vendors.Vendors.Add(new Vendor { Id = Guid.NewGuid(), Name = "[NAME fp:0123456789abcdef]" });
        var expenses = new FakeExpenseStore();
        expenses.Records.Add(ExpenseRecord.Stage(
            new DateOnly(2026, 6, 15), "Alex Kim", 12m, "supplies", PaidWith.Cash, false, null, LedgerTestData.Now));
        var settings = new FakeBookSettingsStore();
        settings.Book!.BusinessName = "Northwind Studio";
        var services = new ServiceCollection();
        services.AddScoped<IVendorStore>(_ => vendors);
        services.AddScoped<IExpenseStore>(_ => expenses);
        services.AddScoped<IBookSettingsStore>(_ => settings);
        using var provider = services.BuildServiceProvider();
        var known = new BookKnownPersonNames(provider.GetRequiredService<IServiceScopeFactory>());

        var names = known.Current();

        Assert.Contains("Sam Rivera", names);
        Assert.Contains("Alex Kim", names);
        Assert.DoesNotContain(names, n => n.Equals("Northwind Studio", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, n => n.Contains(" fp:", StringComparison.Ordinal));
    }

    private static List<Sample> Corpus() =>
    [
        new("Paid Jane Q Public for supplies", ["Jane Q Public"]),
        new("Name: Sam Rivera", ["Sam Rivera"]),
        new("Pay to Alex Kim today", ["Alex Kim"]),
        new("Employee: Jane Q Public", ["Jane Q Public"]),
        new("Bill to: Sam Rivera", ["Sam Rivera"]),
        new("sam rivera sent a bill", ["sam rivera"]),
        new("Name: Pat Lee", ["Pat Lee"]),
        new("Pay to: Chris Ng", ["Chris Ng"]),
        new("Employee Morgan Blake starts", ["Morgan Blake"]),
        new("Bill to Robin Shaw", ["Robin Shaw"]),
        new("Name: Jo", ["Jo"]),
        new("Wire Jane Q Public today", ["Jane Q Public"]),
        new("Customer Sam Rivera paid", ["Sam Rivera"]),
        new("Thanks Alex Kim", ["Alex Kim"]),
        new("Name: Taylor Quinn Brooks", ["Taylor Quinn Brooks"]),
        new("Pay to Alex Kim and Sam Rivera", ["Alex Kim", "Sam Rivera"]),
        new("Northwind Studio paid Jane Q Public", ["Jane Q Public"], "Northwind Studio"),
        new("Name: pat lee", ["pat lee"]),
        new("Name: Operating Checking", ["Operating Checking"]),
        new("Bill to: Alex Kim", ["Alex Kim"]),
        new("Operating Checking balance", []),
        new("Total expenses this month", []),
        new("Northwind Studio invoice 12", []),
        new("The rent is due", []),
        new("Posted to Operating Checking", []),
        new("Total expenses rose", []),
        new("Hello from the team", []),
        new("Paid the vendor on Friday", []),
        new("Employee count is three", []),
        new("Bill to arrive Friday", []),
        new("Name the file Operating Checking", []),
        new("See Operating Checking and savings", []),
        new("Northwind Studio paid the rent", []),
        new("Nothing personal in this memo", []),
        new("Invoice for supplies only", []),
        new("A note about Operating Checking", []),
    ];

    private sealed record Sample(string Text, string[] Hide, string? Keep = null);

    private sealed class MutableNames : IKnownPersonNames
    {
        private IReadOnlyList<string> _names = [];

        public void Set(IReadOnlyList<string> names) => _names = names;

        public IReadOnlyList<string> Current() => _names;
    }

    private sealed class UnusedCipher : ISecretCipher
    {
        public byte[] Seal(Guid associatedId, byte[] plaintext) => plaintext;

        public byte[] Open(Guid associatedId, byte[] sealedBytes) => sealedBytes;
    }

    private sealed class QuietTaxMaps : ITaxMapCatalog
    {
        public Application.Charts.TaxMap Find(string chart, int taxYear) =>
            new(chart, taxYear, [], new HashSet<string>(), new Dictionary<string, string>(), new Dictionary<string, string>());

        public int LatestYear(string chart) => 2026;

        public IReadOnlyList<int> YearsFor(string chart) => [2026];

        public decimal Form1099Threshold(int taxYear) => 2000m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 0m;
            sourceUrl = null;
            return false;
        }
    }
}
