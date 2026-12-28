namespace Domain.Enums;

public enum LedgerAction
{
    DraftCreated = 0,
    Posted = 1,
    Reversed = 2,
    PeriodLocked = 3,
    NetworkGateDenied = 4,
    NetworkGateGranted = 5,
    VendorPaymentLinked = 6,
    VendorPaymentUnlinked = 7,
    VendorPaymentChanged = 8,
    BackupMade = 9,
    BackupRestored = 10,
    BackupOpenFailed = 11,
    PeriodReopened = 12,
    ExpenseCreated = 13,
    ExpenseChanged = 14,
    ExpensePosted = 15,
    TripCreated = 16,
    PostRefused = 17,
    ReportExported = 18,
    PaperLeftOut = 19,
    PaperPutBack = 20,
    Reconciled = 21,
    ReconciliationUndone = 22,
    ProcessedOriginalsSwept = 23,
    DataKeyRotated = 24,
    TripChanged = 25,
    TaxAnswersSaved = 26,
    AccountKindSet = 27,
    BookEntryLinked = 28,
    BookEntryUnlinked = 29
}

/// <summary>One event list: the enum value and its stored string name are the same list.</summary>
public static class LedgerActionNames
{
    public static string ToEventName(this LedgerAction action) => action switch
    {
        LedgerAction.DraftCreated => "EntryDrafted",
        LedgerAction.Posted => "EntryPosted",
        LedgerAction.Reversed => "EntryReversed",
        LedgerAction.PeriodLocked => "PeriodLocked",
        LedgerAction.NetworkGateDenied => "NetworkGateDenied",
        LedgerAction.NetworkGateGranted => "NetworkGateGranted",
        LedgerAction.VendorPaymentLinked => "VendorPaymentLinked",
        LedgerAction.VendorPaymentUnlinked => "VendorPaymentUnlinked",
        LedgerAction.VendorPaymentChanged => "VendorPaymentChanged",
            LedgerAction.BookEntryLinked => "BookEntryLinked",
            LedgerAction.BookEntryUnlinked => "BookEntryUnlinked",
        LedgerAction.BackupMade => "BackupMade",
        LedgerAction.BackupRestored => "BackupRestored",
        LedgerAction.BackupOpenFailed => "BackupOpenFailed",
        LedgerAction.PeriodReopened => "PeriodReopened",
        LedgerAction.ExpenseCreated => "ExpenseCreated",
        LedgerAction.ExpenseChanged => "ExpenseChanged",
        LedgerAction.ExpensePosted => "ExpensePosted",
        LedgerAction.TripCreated => "TripCreated",
        LedgerAction.TripChanged => "TripChanged",
        LedgerAction.PostRefused => "PostRefused",
        LedgerAction.ReportExported => "ReportExported",
        LedgerAction.PaperLeftOut => "PaperLeftOut",
        LedgerAction.PaperPutBack => "PaperPutBack",
        LedgerAction.Reconciled => "Reconciled",
        LedgerAction.ReconciliationUndone => "ReconciliationUndone",
        LedgerAction.ProcessedOriginalsSwept => "ProcessedOriginalsSwept",
        LedgerAction.DataKeyRotated => "DataKeyRotated",
        LedgerAction.TaxAnswersSaved => "TaxAnswersSaved",
        LedgerAction.AccountKindSet => "AccountKindSet",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown ledger action.")
    };
}
