using BankStatementConverter.Core.Export;
using BankStatementConverter.Core.Models;

namespace BankStatementConverter.Core.Tests;

public class CsvExporterTests
{
    private static readonly Transaction[] Rows =
    [
        new(new DateOnly(2025, 1, 2), "Smith, J \"rent\"", 1500m, null, -250.5m),
        new(new DateOnly(2025, 1, 3), "=HYPERLINK(\"http://evil\")", null, 10m, null),
    ];

    [Fact]
    public void CsvQuotesAndNeutralisesFormulas()
    {
        var csv = CsvExporter.ToCsv(Rows);

        Assert.Equal(
            "Date,Description,Debit,Credit,Balance\r\n" +
            "02/01/2025,\"Smith, J \"\"rent\"\"\",1500.00,,-250.50\r\n" +
            "03/01/2025,\"'=HYPERLINK(\"\"http://evil\"\")\",,10.00,\r\n",
            csv);
    }

    [Fact]
    public void ClipboardTextIsTabSeparated()
    {
        var text = CsvExporter.ToClipboardText(Rows, "yyyy-MM-dd");

        Assert.StartsWith("Date\tDescription\tDebit\tCredit\tBalance\r\n", text);
        Assert.Contains("2025-01-02\tSmith, J \"rent\"\t1500.00\t\t-250.50\r\n", text);
    }
}
