using Domain.Enums;
using Domain.Ledger;

namespace Domain.Entities;

/// <summary>
/// The typed part of Schedule C Part III, one row per tax year. Purchases (line 36) are not here:
/// they come from the posted books. Nothing here is ever posted.
/// </summary>
public class CostOfGoodsAnswers
{
    public int TaxYear { get; set; }
    public InventoryMethod? Method { get; set; }
    public bool? MethodChanged { get; set; }
    public decimal OpeningInventory { get; set; }
    public decimal Labor { get; set; }
    public decimal Materials { get; set; }
    public decimal OtherCosts { get; set; }
    public decimal ClosingInventory { get; set; }

    /// <summary>What lines 35, 37, 38, 39 and 41 add to the posted purchases to reach line 42.</summary>
    public decimal Adjustment => OpeningInventory + Labor + Materials + OtherCosts - ClosingInventory;

    public void EnsureValid()
    {
        foreach (var amount in new[] { OpeningInventory, Labor, Materials, OtherCosts, ClosingInventory })
        {
            if (amount < 0m) throw new LedgerRuleException("Part III amounts cannot be below zero.");
            if (amount > 999_999_999_999m) throw new LedgerRuleException("That amount is too large for Part III.");
            if (decimal.Round(amount, 2) != amount) throw new LedgerRuleException("Use dollars and cents, with at most 2 decimal places.");
        }
        if (Method is { } method && !Enum.IsDefined(method)) throw new LedgerRuleException("Pick how you value closing inventory.");
    }
}
