using Domain.Entities;

namespace Application.Ledger;

/// <summary>One account line of a money event. Positive is a debit. A null memo uses the event's memo.</summary>
public sealed record EventLine(Guid AccountId, decimal Amount, string? Memo = null);

/// <summary>
/// Money that moves once through one bank or card account and lands on any number of accounts. Every guided money flow
/// builds one of these and hands it to <see cref="MoneyEventPosting"/>. Invariant, checked once in the constructor: the
/// money line and the lines add up to zero, so every entry balances.
/// </summary>
public sealed class MoneyEvent
{
    /// <param name="signedAmount">The money account's posting: positive is money in, negative is money out.</param>
    /// <param name="noun">What the screen calls this money, such as "payment" or "deposit". Refusal texts use it.</param>
    /// <param name="categoryAccountId">
    /// The account this record is filed under. A pending bank line that this event marks posted gets this account. Required
    /// when there is more than one line, and it must be one of the line accounts. With one line it defaults to that line.
    /// </param>
    public MoneyEvent(string source, Guid sourceId, DateOnly date, Guid moneyAccountId, decimal signedAmount,
        IReadOnlyList<EventLine> lines, string memo, EntryChoice entry, string noun, Guid? categoryAccountId = null)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A money event needs a source.", nameof(source));
        if (string.IsNullOrWhiteSpace(noun)) throw new ArgumentException("A money event needs a noun.", nameof(noun));
        if (signedAmount == 0m) throw new ArgumentException("A money event needs an amount.", nameof(signedAmount));
        if (lines.Count == 0 || lines.Any(l => l.Amount == 0m))
            throw new ArgumentException("Every line needs an amount.", nameof(lines));
        if (lines.Any(l => l.AccountId == moneyAccountId))
            throw new ArgumentException("A line cannot use the money account.", nameof(lines));
        if (signedAmount + lines.Sum(l => l.Amount) != 0m)
            throw new ArgumentException("The entry does not balance.", nameof(lines));
        if (categoryAccountId is null && lines.Count > 1)
            throw new ArgumentException("A money event with more than one line needs a category account.", nameof(categoryAccountId));

        var category = categoryAccountId ?? lines[0].AccountId;
        if (lines.All(l => l.AccountId != category))
            throw new ArgumentException("The category account must be one of the line accounts.", nameof(categoryAccountId));

        Source = source;
        SourceId = sourceId;
        Date = date;
        MoneyAccountId = moneyAccountId;
        SignedAmount = signedAmount;
        Lines = lines;
        Memo = memo;
        Entry = entry;
        Noun = noun;
        CategoryAccountId = category;
    }

    /// <summary>The record kind, such as "sales-tax-payment". Stored on the link so removing the record finds it.</summary>
    public string Source { get; }
    public Guid SourceId { get; }
    public DateOnly Date { get; }
    public Guid MoneyAccountId { get; }
    /// <summary>The money account's posting: positive is money in, negative is money out.</summary>
    public decimal SignedAmount { get; }
    public IReadOnlyList<EventLine> Lines { get; }
    public string Memo { get; }
    public EntryChoice Entry { get; }
    /// <summary>What the screen calls this money, such as "payment" or "deposit". Refusal texts use it.</summary>
    public string Noun { get; }
    /// <summary>The account this record is filed under. A pending bank line that this event marks posted gets this account.</summary>
    public Guid CategoryAccountId { get; }
}

public sealed record PostingPreviewLine(Guid AccountId, string Code, string Name, bool WillBeAdded, string? Memo,
    decimal Debit, decimal Credit);

/// <summary>The Dr/Cr table a screen shows before Save. Debits are listed first, as in the mockups.</summary>
public sealed record EntryPreview(IReadOnlyList<PostingPreviewLine> Lines, decimal Debit, decimal Credit)
{
    public bool Balances => Debit == Credit;

    /// <summary>Accounts missing from the chart appear with the code and name the flow will add. Nothing is created here.</summary>
    public static EntryPreview Of(MoneyEvent e, IReadOnlyDictionary<Guid, Account> accounts, IReadOnlySet<Guid> willBeAdded)
    {
        PostingPreviewLine Line(Guid accountId, decimal amount, string? memo)
        {
            var account = accounts[accountId];
            return new PostingPreviewLine(accountId, account.Code, account.Name, willBeAdded.Contains(accountId), memo,
                Math.Max(amount, 0m), Math.Max(-amount, 0m));
        }

        var all = new List<PostingPreviewLine> { Line(e.MoneyAccountId, e.SignedAmount, e.Memo) };
        all.AddRange(e.Lines.Select(l => Line(l.AccountId, l.Amount, l.Memo ?? e.Memo)));
        var ordered = all.Where(l => l.Debit > 0m).Concat(all.Where(l => l.Debit == 0m)).ToList();
        return new EntryPreview(ordered, ordered.Sum(l => l.Debit), ordered.Sum(l => l.Credit));
    }
}
