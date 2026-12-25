using Application.Papers;
using Application.Papers.Ports;

namespace TrueBalance.Tests.Papers.Templates;

/// <summary>Tests for the live guesser, Application.Papers.MapGuesser, that IPaperKind.GuessMap calls.</summary>
public sealed class MapGuesserTests
{
    private static readonly IReadOnlyList<PaperField> Fields = new[]
    {
        new PaperField("date", true, "", PaperFieldType.Date),
        new PaperField("description", true, "", PaperFieldType.Text),
        new PaperField("paidTo", false, "", PaperFieldType.Text),
        new PaperField("amount", true, "", PaperFieldType.Amount),
        new PaperField("debit", false, "", PaperFieldType.Amount),
        new PaperField("credit", false, "", PaperFieldType.Amount),
        new PaperField("balance", false, "", PaperFieldType.Balance),
        new PaperField("destination", false, "", PaperFieldType.Text),
    };

    [Fact]
    public void Total_amount_guesses_amount_and_never_destination()
    {
        var guess = MapGuesser.Guess(Fields, ["Total Amount"]);

        Assert.Equal(0, guess["amount"]?.Column);
        Assert.Null(guess["destination"]);
    }

    [Fact]
    public void Standard_headers_still_pick_date_description_debit_credit_and_balance()
    {
        var guess = MapGuesser.Guess(Fields, ["Date", "Description", "Withdrawal", "Deposit", "Balance"]);

        Assert.Equal(0, guess["date"]?.Column);
        Assert.Equal(1, guess["description"]?.Column);
        Assert.Equal(2, guess["debit"]?.Column);
        Assert.Equal(3, guess["credit"]?.Column);
        Assert.Equal(4, guess["balance"]?.Column);
        Assert.Null(guess["amount"]);
        Assert.Null(guess["destination"]);
    }

    [Fact]
    public void Whole_phrases_match_across_punctuation_but_substrings_do_not()
    {
        var guess = MapGuesser.Guess(Fields, ["Vendor Paid", "Totally Unrelated"]);

        Assert.Equal(0, guess["paidTo"]?.Column);
        Assert.Null(guess["amount"]); // "total" inside "Totally" is not the word "total"
        Assert.Null(guess["destination"]);
    }

    [Theory]
    [InlineData(2, "Date", "Memo", "Value", "Total")]
    [InlineData(3, "Posting Date", "Value Date", "Memo", "Total")]
    public void A_value_column_is_the_amount_and_a_value_date_is_not(int amount, params string[] headers)
        => Assert.Equal(amount, MapGuesser.Guess(Fields, headers)["amount"]?.Column);

    [Fact]
    public void An_unknown_header_guesses_nothing()
    {
        var guess = MapGuesser.Guess(Fields, ["Zqxj Wvut"]);

        Assert.All(guess.Values, entry => Assert.Null(entry));
    }
}
