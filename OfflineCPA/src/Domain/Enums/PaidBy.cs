using System.Text.Json.Serialization;

namespace Domain.Enums;

/// <summary>
/// How a payment to a vendor was made. Card payments are reported by the card
/// company, not on the vendor's 1099. Never guessed from an account's name.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaidBy>))]
public enum PaidBy
{
    BankOrCash = 0,
    Card = 1,
    NotKnown = 2
}
