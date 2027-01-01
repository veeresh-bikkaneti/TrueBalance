using System.Text.RegularExpressions;
using Application.Backups;
using Application.Interfaces;
using Application.Ledger;
using Application.Recurring;
using Application.Uploads;
using Application.Vendors;
using Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace Backend.Endpoints;

/// <summary>
/// BG-157: the one error mapper. Every route answers rule violations through here, so no
/// exception type, no parameter name and no raw .NET sentence ever reaches a screen.
/// Known domain refusals keep their status and their plain sentence (masked on the way
/// out); an argument exception loses the " (Parameter 'name')" suffix .NET appends;
/// anything unknown becomes one generic 500 that names no type and quotes no message.
/// </summary>
public static class ApiErrors
{
    // .NET appends " (Parameter 'name')" to argument exception messages; the name is a
    // developer detail, never screen text.
    private static readonly Regex ParameterName = new(@" \(Parameter '[^']*'\)$", RegexOptions.Compiled);

    /// <summary>Runs the action and wraps its value in 200 OK; refusals go through <see cref="Map"/>.</summary>
    public static async Task<IResult> RunAsync<T>(IPiiMasker masker, Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Map(masker, ex);
        }
    }

    /// <summary>Runs an action that already answers an <see cref="IResult"/>; refusals go through <see cref="Map"/>.</summary>
    public static async Task<IResult> RunResultAsync(IPiiMasker masker, Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Map(masker, ex);
        }
    }

    public static IResult Map(IPiiMasker masker, Exception ex) => ex switch
    {
        PeriodReopenConflictException or YearReopenConflictException
            => Results.Conflict(new { error = masker.Mask(Plain(ex.Message)) }),
        VendorPaymentConflictException or BackupConflictException or RecurringConflictException
            => Results.Conflict(new { error = masker.Mask(Plain(ex.Message)) }),
        DbUpdateConcurrencyException
            => Results.Conflict(new { error = "Someone else changed this item first. Reload and try again." }),
        VendorNotFoundException or VendorPaymentNotFoundException
            => Results.NotFound(new { error = masker.Mask(Plain(ex.Message)) }),
        // Fixed sentences that never quote user text; masking them is a no-op but keeps one rule.
        VaultLockedException => Results.BadRequest(new { error = ex.Message }),
        InvalidUploadException or VendorInputException or BackupException or StatementParseException
            or Application.Papers.Ports.PaperReadException
            => Results.BadRequest(new { error = masker.Mask(Plain(ex.Message)) }),
        // Must stay above LedgerRuleException: the screen offers its two choices on this code, never on the sentence.
        PossibleDuplicateException duplicate => Results.BadRequest(new
        {
            error = masker.Mask(Plain(duplicate.Message)), code = "possible_duplicate", matchedLineId = duplicate.MatchedLineId,
            matched = new { date = duplicate.Matched.Date, amount = duplicate.Matched.Amount, memo = masker.Mask(duplicate.Matched.Memo) }
        }),
        LedgerRuleException => Results.BadRequest(new { error = masker.Mask(Plain(ex.Message)) }),
        // Raw .NET argument sentences are never screen text.
        ArgumentOutOfRangeException => Results.BadRequest(new { error = "That number is outside the allowed range." }),
        ArgumentNullException => Results.BadRequest(new { error = "A required value was missing." }),
        ArgumentException => Results.BadRequest(new { error = masker.Mask(Plain(ex.Message)) }),
        _ => Results.Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Something went wrong. Try again; if it keeps happening, restart the app."),
    };

    /// <summary>Strips the " (Parameter '...')" suffix .NET appends to argument exceptions.</summary>
    public static string Plain(string message) => ParameterName.Replace(message, string.Empty);
}
