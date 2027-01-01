using Domain.Enums;
using Application.Papers.Model;
using Domain.Entities;

namespace Application.Papers.Ports;

/// <summary>One field a kind needs or accepts on a paper.</summary>
public sealed record PaperField(string Name, bool Needed, string Meaning, PaperFieldType Type);

public enum PaperFieldType
{
    Date,
    Text,
    Amount,
    Number,
    Balance
}

/// <summary>A detector's verdict: a score from 0 to 100 and evidence sentences that hold no value from the paper.</summary>
public sealed record KindSuggestion(int Score, IReadOnlyList<string> Evidence);

/// <summary>One typed record: field name to the masked text read for it.</summary>
public sealed record KindRecord(IReadOnlyDictionary<string, string> Values);

public enum PaperCheckStatus
{
    Passed,
    Warning,
    NotChecked
}

/// <summary>One check result. A warning never silently drops a row.</summary>
public sealed record PaperCheck(string Title, PaperCheckStatus Status, string Detail)
{
    /// <summary>Add refuses with this check's own sentence, so the screen says it first.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool BlocksAdd { get; init; }
}

/// <summary>
/// Port for one kind of paper (statement, receipt, trip log, expense report).
/// The pipeline calls <see cref="Score"/> to suggest, <see cref="BuildRecords"/>
/// after the person maps a template, and <see cref="Check"/> before Add. Kinds
/// are rules, never AI: the person always confirms.
/// </summary>
public interface IPaperKind
{
    string Id { get; }

    string DisplayName { get; }

    /// <summary>Where confirmed records go, shown on the kind list, such as "Goes to: Sort and post".</summary>
    string DestinationLabel { get; }

    /// <summary>The primary button's label on the check screen, with the exact count, such as "Add 4 trips to the mileage log".</summary>
    string AddLabel(int count) => $"Add {count} {(count == 1 ? "entry" : "entries")} to Sort and post";

    /// <summary>False for a stub that is listed as "Coming next" and cannot be picked.</summary>
    bool Enabled { get; }

    IReadOnlyList<PaperField> Fields { get; }

    /// <summary>
    /// TD-181/TD-182: a tax form is kept as a masked text copy only. Its original bytes are never saved,
    /// and it posts nothing: Add just marks it added.
    /// </summary>
    bool KeepsMaskedCopyOnly => false;

    /// <summary>Whether a masked document is this form, matched on its official title. Asked only when <see cref="KeepsMaskedCopyOnly"/> is true.</summary>
    bool IsForm(PaperDocument document) => false;

    /// <summary>
    /// The copy stored for a form, built from the raw read and its masked model. It becomes both the
    /// masked model and the kept .txt. The default keeps the masked model whole.
    /// </summary>
    PaperDocument KeptCopy(PaperDocument raw, PaperDocument masked) => masked;

    KindSuggestion Score(PaperDocument document);

    /// <summary>Pre-selects a column for each field from header words. A guess is only a guess.</summary>
    IReadOnlyDictionary<string, FieldMapEntry?> GuessMap(IReadOnlyList<string> headers)
        => MapGuesser.Guess(Fields, headers);

    /// <summary>Maps the document's rows through the template into typed records.</summary>
    IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template);

    /// <summary>
    /// BG-215: rows this kind read but could not turn into a record, with their masked text, so the
    /// check screen lists them under "Lines not read" instead of failing the whole paper on one line.
    /// A kind that drops nothing of its own still lists the balance lines.
    /// </summary>
    IReadOnlyList<NotReadLine> NotRead(PaperDocument document, PaperTemplate template)
        // Balance lines left the table before any kind saw it, so every kind lists them.
        => document.Tables.SelectMany(t => t.BalanceLines)
            .Select(row => new NotReadLine(row[0].Row, string.Join(' ', row.Select(c => c.Text)), "Balance line"))
            .ToList();

    /// <summary>
    /// BG-218: the needed fields this map still leaves without a column. The kind owns the rule,
    /// so a statement can say "amount, or debit and credit" without the save path branching on
    /// which kind of paper it holds.
    /// </summary>
    IReadOnlyList<string> MissingNeeded(IReadOnlyDictionary<string, FieldMapEntry?> map, IReadOnlyList<string> headers)
        => Fields.Where(f => f.Needed)
            .Where(f => !map.TryGetValue(f.Name, out var entry) || entry is null || entry.ResolveColumn(headers) is null)
            .Select(f => f.Name)
            .ToList();

    /// <summary>The kind's own checks over the built records; existing staged rows feed the duplicate check.
    /// Existing expenses and trips (when given) feed the "already on file" checks for the expense and trip kinds.</summary>
    IReadOnlyList<PaperCheck> Check(PaperDocument document, PaperTemplate template,
        IReadOnlyList<KindRecord> records, IReadOnlyList<StagedRow> existingRows,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null,
        AccountType? account = null);

    /// <summary>
    /// BG-186: what this kind refuses at Add that the check screen cannot fix by typing, as the exact
    /// sentence Add gives; null when Add would go ahead. A row the person can fix on the check screen
    /// (a trip with no business purpose) stays Add's own refusal, so the screen keeps letting them type.
    /// </summary>
    string? AddRefusal(PaperRecord paper, IReadOnlyList<KindRecord> records, Guid? bankAccountId,
        IReadOnlyCollection<int>? skipRows) => null;

    /// <summary>One note per record when that row is already on file (for example "Already in Expenses"), else null. Add skips noted rows; the default marks nothing.</summary>
    IReadOnlyList<string?> DuplicateNotes(PaperTemplate template, IReadOnlyList<KindRecord> records,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null)
        => records.Select(_ => (string?)null).ToList();
}
