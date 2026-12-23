using Domain.Pii;
using Infrastructure.Options;
using Infrastructure.Pii;
using Infrastructure.Pii.Detectors;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Pii.Fixtures;
using Xunit.Abstractions;

namespace TrueBalance.Tests.Pii;

/// <summary>
/// Known person names are masked everywhere. Label text and a marked name field
/// are masked too. A second pass must not nest a token inside a token.
/// Synthetic names only. GL, the register, and export do not share a helper:
/// each must store the policy string.
/// </summary>
public class PersonNameMaskerTests(ITestOutputHelper output)
{
    private static readonly string[] Known = ["Ada Lovelace", "Vendor Person", "Sam Rivera", "Northwind Studio"];
    private const string Business = "Northwind Studio";

    [Fact]
    public void Operating_checking_and_total_expenses_stay_clear()
    {
        var masker = Books();

        Assert.Equal("Operating Checking balance", masker.Mask("Operating Checking balance"));
        Assert.Equal("Total expenses this month", masker.Mask("Total expenses this month"));
        Assert.Contains("Northwind Studio", masker.Mask("Northwind Studio invoice 12"));
        Assert.DoesNotContain("[NAME", masker.Mask("Operating Checking balance"));
    }

    [Fact]
    public void Pay_to_Ada_Lovelace_masks_the_name()
    {
        var masked = Books().Mask("Pay to Ada Lovelace");

        Assert.DoesNotContain("Ada Lovelace", masked);
        Assert.Contains("[NAME", masked);
        Assert.StartsWith("Pay to ", masked);
    }

    [Fact]
    public void A_known_vendor_name_in_a_memo_is_masked()
    {
        var options = Options.Create(new PiiOptions { FingerprintKey = FakePii.TestKeyBase64 });
        var masker = new PiiMasker(options, PiiDetectors.All());

        Assert.Contains("Vendor Person", masker.Mask("Paid Vendor Person for supplies"));
        masker.SetKnownNames(Known, Business);
        var masked = masker.Mask("Paid Vendor Person for supplies");

        Assert.DoesNotContain("Vendor Person", masked);
        Assert.Contains("[NAME", masked);
        Assert.Contains("Northwind Studio", masker.Mask("Northwind Studio invoice 12"));
    }

    [Fact]
    public void An_already_masked_account_token_does_not_nest()
    {
        var masker = new MaskingPiiMasker();
        const string Token = "Fake payment [ACCT ****0123 fp:ab1234567890cdef]";

        var twice = masker.Mask(Token);

        Assert.Equal(Token, twice);
        Assert.DoesNotContain("[SSN", twice);
        Assert.Equal(masker.Mask("Pay to Ada Lovelace"), masker.Mask(masker.Mask("Pay to Ada Lovelace")));
    }

    [Fact]
    public void A_marked_name_field_masks_when_unsure()
    {
        var policy = Policy();

        Assert.Equal("Operating Checking", policy.Mask("Operating Checking").MaskedText);
        var marked = policy.Mask("Operating Checking", nameField: true).MaskedText;
        Assert.DoesNotContain("Operating Checking", marked);
        Assert.Contains("[NAME", marked);
    }

    [Fact]
    public void Policy_string_is_what_gl_register_and_export_must_store()
    {
        // Gap: CreateDraftEntry masks the memo it stores, GetAccountRegister shows that
        // stored memo, and BuildReport masks the memo again before the export reads the
        // report row. No shared helper. The string all three must store is the policy output.
        var policy = Policy();
        var stored = policy.Mask("Pay to Ada Lovelace").MaskedText;

        Assert.Equal(stored, policy.Mask(stored).MaskedText);
        Assert.Contains("[NAME", stored);
        Assert.DoesNotContain("Ada Lovelace", stored);
    }

    [Fact]
    public void Name_corpus_reports_precision_and_recall()
    {
        var samples = Corpus();
        Assert.True(samples.Count >= 30, $"corpus has {samples.Count} lines");

        var masker = Books();
        var tp = 0;
        var fp = 0;
        var fn = 0;
        var tn = 0;
        foreach (var sample in samples)
        {
            var masked = masker.Mask(sample.Text);
            if (sample.Hide.Length == 0)
            {
                if (masked == sample.Text)
                {
                    tn++;
                }
                else
                {
                    fp++;
                }

                continue;
            }

            var hit = true;
            foreach (var span in sample.Hide)
            {
                if (masked.Contains(span, StringComparison.OrdinalIgnoreCase) || !masked.Contains("[NAME", StringComparison.Ordinal))
                {
                    hit = false;
                    fn++;
                }
                else
                {
                    tp++;
                }
            }

            if (sample.Keep is not null && !masked.Contains(sample.Keep, StringComparison.Ordinal))
            {
                fp++;
            }
            else if (hit && sample.Keep is null && masked == sample.Text)
            {
                fn++;
            }
        }

        var precision = tp + fp == 0 ? 0 : (tp * 100) / (tp + fp);
        var recall = tp + fn == 0 ? 0 : (tp * 100) / (tp + fn);
        // Measured on the corpus above: TP=15 FP=0 FN=0 TN=16 precision=100 recall=100.
        output.WriteLine($"TP={tp} FP={fp} FN={fn} TN={tn} precision={precision} recall={recall}");
        Assert.Equal(100, precision);
        Assert.Equal(100, recall);
        Assert.Equal(0, fp);
        Assert.Equal(0, fn);
    }

    private static PiiMasker Books()
    {
        var masker = new PiiMasker(
            Options.Create(new PiiOptions { FingerprintKey = FakePii.TestKeyBase64 }),
            PiiDetectors.All());
        masker.SetKnownNames(Known, Business);
        return masker;
    }

    private static PiiPolicy Policy() =>
        new(Convert.FromBase64String(FakePii.TestKeyBase64), PiiDetectors.All(Known, Business));

    private static List<Sample> Corpus() =>
    [
        new("Pay to Ada Lovelace", ["Ada Lovelace"]),
        new("Name: Ada Lovelace", ["Ada Lovelace"]),
        new("Employee Ada Lovelace starts", ["Ada Lovelace"]),
        new("Bill to Ada Lovelace", ["Ada Lovelace"]),
        new("Name: pat lee", ["pat lee"]),
        new("Name: Jo", ["Jo"]),
        new("Paid Vendor Person for supplies", ["Vendor Person"]),
        new("Name: Taylor Quinn Brooks", ["Taylor Quinn Brooks"]),
        new("Pay to: Chris Ng", ["Chris Ng"]),
        new("Employee: Morgan Blake", ["Morgan Blake"]),
        new("Bill to: Robin Shaw", ["Robin Shaw"]),
        new("Wire Ada Lovelace today", ["Ada Lovelace"]),
        new("Customer Sam Rivera paid", ["Sam Rivera"]),
        new("Thanks Vendor Person", ["Vendor Person"]),
        new("Name: Operating Checking", ["Operating Checking"]),
        new("Operating Checking balance", []),
        new("Total expenses this month", []),
        new("Employee count is three", []),
        new("Bill to arrive Friday", []),
        new("Name the file Operating Checking", []),
        new("Northwind Studio invoice 12", [], "Northwind Studio"),
        new("The rent is due", []),
        new("Posted to Operating Checking", []),
        new("Hello from the team", []),
        new("Invoice for supplies only", []),
        new("Nothing personal in this memo", []),
        new("See Operating Checking and savings", []),
        new("Total expenses rose", []),
        new("A note about Operating Checking", []),
        new("Paid the vendor on Friday", []),
        new("Northwind Studio paid the rent", [], "Northwind Studio"),
    ];

    private sealed record Sample(string Text, string[] Hide, string? Keep = null);
}
