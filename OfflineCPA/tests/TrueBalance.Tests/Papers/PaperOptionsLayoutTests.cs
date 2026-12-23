using Application.Papers;
using Domain.Enums;
using Domain.Ledger;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-245: the amount layout a template stores must resolve to the layout the person picked.
/// A code name parses, a layout saved as its map-screen label still resolves (templates saved
/// before the fix carry label text), and anything else is refused with a plain sentence instead
/// of silently falling back to Signed.
/// </summary>
public sealed class PaperOptionsLayoutTests
{
    private static PaperOptions Options(string? amountLayout)
        => new(null, amountLayout, false, null, null, null);

    [Theory]
    [InlineData("Signed", AmountLayout.Signed)]
    [InlineData("SignedReversed", AmountLayout.SignedReversed)]
    [InlineData("DebitCredit", AmountLayout.DebitCredit)]
    [InlineData("Indicator", AmountLayout.Indicator)]
    [InlineData("signedReversed", AmountLayout.SignedReversed)]
    public void The_stored_code_name_resolves(string stored, AmountLayout expected)
        => Assert.Equal(expected, Options(stored).Layout);

    [Theory]
    [InlineData("One signed amount", AmountLayout.Signed)]
    [InlineData("One signed amount, signs swapped", AmountLayout.SignedReversed)]
    [InlineData("Separate debit and credit columns", AmountLayout.DebitCredit)]
    [InlineData("Amount plus a plus or minus sign", AmountLayout.Indicator)]
    public void A_layout_saved_as_its_map_screen_label_still_resolves(string label, AmountLayout expected)
        => Assert.Equal(expected, Options(label).Layout);

    [Fact]
    public void No_layout_stored_keeps_the_signed_default()
        => Assert.Equal(AmountLayout.Signed, Options(null).Layout);

    [Fact]
    public void An_unknown_layout_is_refused_with_a_plain_sentence()
    {
        var ex = Assert.Throws<LedgerRuleException>(() => Options("whatever the screen sent").Layout);
        Assert.Equal(
            "That amount layout is not supported. Open the paper's layout and pick the amount layout again.",
            ex.Message);
    }
}
