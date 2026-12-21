namespace TrueBalance.Tests.Papers.RealWorldLayouts.Fixtures;

/// <summary>
/// The made-up papers the real-world layout pack reads. They are held as text, not as files,
/// because the repository never commits a statement file (.gitignore refuses *.csv, *.ofx and
/// *.qfx), and because a fixture a person cannot read in a diff is not reviewable. Every name
/// says FAKE and every figure is invented. The three PDFs are built in the test from FakePdf.
/// </summary>
internal static class LayoutFixtures
{
    public static readonly IReadOnlyDictionary<string, string> Text = new Dictionary<string, string>
    {
        ["bank-mmddyyyy-signed.csv"] = """
        Date,Description,Amount,Balance
        01/03/2026,FAKE COFFEE CO,-4.50,1095.50
        01/05/2026,FAKE PAYROLL DEPOSIT,1200.00,2295.50
        01/09/2026,FAKE HARDWARE STORE,-31.10,2264.40
        """,
        ["bank-posting-date-payee.csv"] = """
        Posting Date,Payee,Amount
        2026-01-03,FAKE COFFEE CO,-4.50
        2026-01-05,FAKE PAYROLL DEPOSIT,1200.00
        """,
        ["bank-transdate-memo-debit-credit.csv"] = """
        Trans. Date,Memo,Debit,Credit
        01/03/2026,FAKE COFFEE CO,4.50,
        01/05/2026,FAKE PAYROLL DEPOSIT,,1200.00
        """,
        ["card-amount-unsigned-charges.csv"] = """
        Date,Description,Amount
        2026-01-04,FAKE PETROL STATION,31.10
        2026-01-08,FAKE CARD PAYMENT,-200.00
        """,
        ["bank-with-preamble.csv"] = """
        FAKE BANK - STATEMENT OF ACCOUNT
        Account: Checking
        Statement period: Jan 1 2026 to Jan 31 2026
        Date,Description,Amount
        01/03/2026,FAKE COFFEE CO,-4.50
        01/05/2026,FAKE PAYROLL DEPOSIT,1200.00
        """,
        ["bank-debit-credit-details.csv"] = """
        Date,Details,Withdrawals,Deposits,Balance
        01/03/2026,FAKE COFFEE CO,4.50,,1095.50
        01/05/2026,FAKE PAYROLL DEPOSIT,,1200.00,2295.50
        """,
        ["bank-quoted-commas.csv"] = """
        Date,Description,Amount
        01/03/2026,"FAKE COFFEE CO, BRANCH 12",-4.50
        01/06/2026,"FAKE STATIONERS, UNIT 4",-18.75
        """,
        ["bank-trailing-totals.csv"] = """
        Date,Description,Amount
        01/03/2026,FAKE COFFEE CO,-4.50
        01/05/2026,FAKE PAYROLL DEPOSIT,1200.00
        Totals,,-1195.50
        """,
        ["statement.ofx"] = """
        OFXHEADER:100
        DATA:OFXSGML
        <OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKTRANLIST>
        <STMTTRN><TRNTYPE>DEBIT<DTPOSTED>20260103<TRNAMT>-4.50<NAME>FAKE COFFEE CO<MEMO>CARD PURCHASE
        <STMTTRN><TRNTYPE>CREDIT<DTPOSTED>20260105<TRNAMT>1200.00<NAME>FAKE PAYROLL<MEMO>DEPOSIT
        </BANKTRANLIST></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>
        """,
        ["statement.qfx"] = """
        OFXHEADER:100
        DATA:OFXSGML
        <OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKTRANLIST>
        <STMTTRN><TRNTYPE>DEBIT<DTPOSTED>20260111<TRNAMT>-52.25<NAME>FAKE OFFICE SUPPLY<MEMO>INVOICE 7
        <STMTTRN><TRNTYPE>CREDIT<DTPOSTED>20260112<TRNAMT>410.00<NAME>FAKE CLIENT PAYMENT<MEMO>DEPOSIT
        </BANKTRANLIST></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>
        """,
        ["trip-log-date-destination-purpose-miles.csv"] = """
        Date,Destination,Purpose,Miles
        01/06/2026,FAKE WAREHOUSE,Picked up stock,12.4
        01/07/2026,FAKE CLIENT SITE,Onsite quote,31.0
        """,
        ["trip-log-odometer.csv"] = """
        Trip Date,Starting Point,Destination,Purpose,Start Odometer,End Odometer
        01/06/2026,FAKE HOME,FAKE WAREHOUSE,Picked up stock,41020,41032
        01/07/2026,FAKE HOME,FAKE CLIENT SITE,Onsite quote,41032,41063
        """,
        ["expense-report-date-paidto-amount-purpose.csv"] = """
        Date,Paid To,Amount,Purpose
        01/04/2026,FAKE PETROL STATION,31.10,Fuel for client visits
        01/06/2026,FAKE STATIONERS,18.75,Packing tape
        """,
        ["expense-report-payee-purpose-date-paidwith.csv"] = """
        Payee,Purpose,Date,Amount,Paid with
        FAKE PETROL STATION,Fuel for client visits,01/04/2026,31.10,business card
        FAKE STATIONERS,Packing tape,01/06/2026,18.75,cash
        """,
    };
}
