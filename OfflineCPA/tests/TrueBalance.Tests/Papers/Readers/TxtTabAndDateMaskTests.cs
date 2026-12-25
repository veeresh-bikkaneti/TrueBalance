using System.Text;

using Infrastructure.Papers.Readers;
using Infrastructure.Pii.Detectors;

namespace TrueBalance.Tests.Papers.Readers;

public class TxtTabAndDateMaskTests
{
    [Theory]
    [InlineData("Date\tDescription\tAmount\n03/03/2026\tSample Coffee Shop\t-4.25\n03/05/2026\tSample Grocery\t-86.40\n03/09/2026\tSample Payroll\t2500.00\n")]
    [InlineData("Posted\tDetails\tAmount\r\n04/01/2026\tSample Rent\t-900.00\r\n04/02/2026\tSample Fuel\t-40.10\r\n04/03/2026\tSample Refund\t12.00\r\n")]
    [InlineData("Sample Bank (demo)\nOpening balance 10.00\nDate\tDescription\tAmount\n05/01/2026\tSample Books\t-1.00\n05/02/2026\tSample Cafe\t-2.00\n05/03/2026\tSample Deli\t-3.00\nClosing balance 4.00\n")]
    public async Task ShortTabSeparatedStatement_MapsItsColumns(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var document = await new TxtPaperReader().ReadAsync(stream, ".txt");

        var table = Assert.Single(document.Tables);
        Assert.True(table.HeadersDetected);
        Assert.Equal("Amount", table.Headers[2]);
        Assert.Equal(3, table.Rows.Count);
    }

    [Theory]
    [InlineData("13/45/2026")]
    [InlineData("99-99-2025")]
    [InlineData("2026/45/13")]
    public void DateShapedValue_IsNotAnAccountNumber(string value)
        => Assert.Empty(new BankAccountNumberDetector().Find($"{value} Sample Parking -6.00"));
}
