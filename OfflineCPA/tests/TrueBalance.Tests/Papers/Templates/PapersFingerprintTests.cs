using Application.Papers;
using Application.Papers.Model;
using Domain.Enums;

namespace TrueBalance.Tests.Papers.Templates;

public sealed class PapersFingerprintTests
{
    private static readonly IReadOnlyList<string> Headers = ["Date", "Description", "Amount", "Balance"];

    // A fake statement built in the test, never a real paper.
    private static PaperDocument Statement(params string[][] rows)
    {
        var table = new PaperTable(
            Headers,
            rows.Select(r => (IReadOnlyList<PaperCell>)r.Select((text, c) => new PaperCell(text, 1, 1, c)).ToList()).ToList(),
            1);
        return new PaperDocument(PaperFormat.Csv, [], [table], []);
    }

    [Fact]
    public void Same_headers_with_different_values_share_one_fingerprint()
    {
        var a = Statement(["2026-01-01", "Fake payer one", "10.00", "110.00"]);
        var b = Statement(["2026-02-02", "Fake payer two", "-5.00", "105.00"]);

        Assert.Equal(
            PapersFingerprint.Compute(a.Format, a.Tables[0].Headers),
            PapersFingerprint.Compute(b.Format, b.Tables[0].Headers));
    }

    [Fact]
    public void An_added_column_changes_the_fingerprint()
    {
        var without = PapersFingerprint.Compute(PaperFormat.Csv, ["Date", "Amount"]);
        var with = PapersFingerprint.Compute(PaperFormat.Csv, ["Date", "Amount", "Balance"]);

        Assert.NotEqual(without, with);
    }

    [Fact]
    public void Headers_are_trimmed_lower_cased_and_digits_masked()
    {
        var plain = PapersFingerprint.Compute(PaperFormat.Csv, ["date", "amount"]);
        var messy = PapersFingerprint.Compute(PaperFormat.Csv, [" Date ", "AMOUNT"]);
        var withDigits = PapersFingerprint.Compute(PaperFormat.Csv, ["date", "amount 2026"]);
        var otherDigits = PapersFingerprint.Compute(PaperFormat.Csv, ["date", "amount 2025"]);

        Assert.Equal(plain, messy);
        Assert.Equal(withDigits, otherDigits);
        Assert.NotEqual(plain, withDigits);
    }

    [Fact]
    public void The_format_is_part_of_the_fingerprint_and_the_hash_is_64_hex_chars()
    {
        var csv = PapersFingerprint.Compute(PaperFormat.Csv, ["Date"]);
        var ofx = PapersFingerprint.Compute(PaperFormat.Ofx, ["Date"]);

        Assert.NotEqual(csv, ofx);
        Assert.Equal(64, csv.Length);
        Assert.Matches("^[0-9a-f]{64}$", csv);
    }
}
