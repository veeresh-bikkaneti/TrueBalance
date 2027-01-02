# Flows: the shape all five share (BG-376 to BG-380)

`BookLinking` posts two lines only, and `SplitStagedRow` allows one sign only. A loan split or a net card payout needs N signed lines.

## Caller's usage first
```csharp
var lines = LoanSplit.Lines(command, accounts);              // per flow, pure, positive = debit
return Preview.Of(command.PaidFrom, -command.Payment, lines); // the screen's Dr/Cr table
await events.RecordAsync(new MoneyEvent("loan-split", id, date, paidFrom, -payment, lines, memo, entry), ct); // Save
```

## Shape
```csharp
sealed record EventLine(Guid AccountId, decimal Amount);          // signed, positive = debit
sealed record MoneyEvent(string Source, Guid SourceId, DateOnly Date, Guid MoneyAccountId,
    decimal SignedAmount, IReadOnlyList<EventLine> Lines, string Memo, EntryChoice Entry);
// Invariant, checked once: SignedAmount + Lines.Sum(Amount) == 0
class MoneyEventPosting { Task<Guid> RecordAsync(MoneyEvent e, CancellationToken ct); }
//  "new"                   -> post money line + Lines as one entry
//  "existing", pending row -> post the same entry and mark the row posted
//  "existing", posted entry (a BookLinking candidate) -> money stays; post only the difference between Lines
//      and the entry's non-money lines, saved as BookLink.ReclassEntryId (RemoveAsync already reverses it)
class AccountOnFirstUse { Task<Account> EnsureAsync(string code, string name, AccountType type, CancellationToken ct); }
//  reuses an active account with this name and type; never changes a user's own account that holds the code
```
Preview and Save call the same `Lines` builder, so they can't disagree.

## Choice
- **A (chosen):** one `MoneyEventPosting` plus a pure line builder per flow.
- B (rejected): widen `LinkRequest` to N lines. It changes every existing caller.

Accounts and signs are in `votes.md`. Screens follow `docs/mockups/w17-guided-flows.html`.
