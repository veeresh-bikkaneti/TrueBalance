using Infrastructure.Papers.Templates;

namespace TrueBalance.Tests.Papers.Templates;

public sealed class MapGuesserTests
{
    [Fact]
    public void Typical_statement_headers_pick_each_field_column()
    {
        var guess = MapGuesser.Guess(
            ["Date", "Posted", "Description", "Payee", "Amount", "Debit", "Credit", "Balance"]);

        Assert.Equal(0, guess["date"]);
        Assert.Equal(1, guess["posted"]);
        Assert.Equal(2, guess["description"]);
        Assert.Equal(3, guess["payee"]);
        Assert.Equal(4, guess["amount"]);
        Assert.Equal(5, guess["debit"]);
        Assert.Equal(6, guess["credit"]);
        Assert.Equal(7, guess["balance"]);
    }

    [Fact]
    public void Worded_headers_still_pick_date_amount_and_balance()
    {
        var guess = MapGuesser.Guess(["Transaction Date", "Total Amount", "Running Balance"]);

        Assert.Equal(0, guess["date"]);
        Assert.Equal(1, guess["amount"]);
        Assert.Equal(2, guess["balance"]);
    }

    [Fact]
    public void Split_debit_credit_columns_are_picked_and_missing_fields_are_null()
    {
        var guess = MapGuesser.Guess(["Date", "Description", "Withdrawal", "Deposit", "Balance"]);

        Assert.Equal(0, guess["date"]);
        Assert.Equal(1, guess["description"]);
        Assert.Equal(2, guess["debit"]);
        Assert.Equal(3, guess["credit"]);
        Assert.Equal(4, guess["balance"]);
        Assert.Null(guess["posted"]);
        Assert.Null(guess["payee"]);
        Assert.Null(guess["amount"]);
    }

    [Fact]
    public void Every_field_is_present_and_a_column_is_claimed_once()
    {
        var headers = new List<string> { "Date Posted", "Amount" };
        var guess = MapGuesser.Guess(headers);

        Assert.Equal(MapGuesser.Fields.OrderBy(f => f, StringComparer.Ordinal).ToList(),
            guess.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList());
        Assert.Equal(2, guess.Values.Count(v => v is not null));
        Assert.Equal(guess.Values.Where(v => v is not null).Distinct().Count(),
            guess.Values.Count(v => v is not null));
    }
}
