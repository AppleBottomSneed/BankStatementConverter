using BankStatementConverter.Core.Models;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace BankStatementConverter.Core.Tests;

/// <summary>Generates a real PDF so the PdfPig extraction + line grouping is exercised too.</summary>
public class EndToEndPdfTests
{
    [Fact]
    public async Task ConvertsGeneratedPdf()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);

        double y = 780;
        void Row(params (string Text, double X)[] cells)
        {
            foreach (var (text, x) in cells) page.AddText(text, 9, new PdfPoint(x, y), font);
            y -= 14;
        }

        Row(("Commonwealth Bank of Australia ABN 48 123 123 124", 40));
        Row(("Statement Period 1 Dec 2025 - 31 Jan 2026", 40));
        y -= 20;
        Row(("Date", 40), ("Transaction", 100), ("Debit", 370), ("Credit", 440), ("Balance", 510));
        Row(("01 Dec 2025", 40), ("OPENING BALANCE", 100), ("$1,000.00 CR", 500));
        Row(("03 Dec", 40), ("Woolworths Sydney", 100), ("45.20", 370), ("$954.80 CR", 505));
        Row(("05 Jan", 40), ("Refund", 100), ("5.20", 445), ("$960.00 CR", 505));

        using var stream = new MemoryStream(builder.Build());
        var result = await new StatementConverter().ConvertAsync(stream);

        Assert.Equal(Bank.CommBank, result.Bank);
        Assert.Empty(result.Warnings);
        Assert.Equal(
        [
            new Transaction(new(2025, 12, 3), "Woolworths Sydney", 45.20m, null, 954.80m),
            new Transaction(new(2026, 1, 5), "Refund", null, 5.20m, 960.00m),
        ], result.Transactions);
    }

    [Fact]
    public void RejectsNonPdf()
    {
        var ex = Assert.Throws<StatementConversionException>(() => new StatementConverter().Convert("not a pdf"u8.ToArray()));
        Assert.Contains("couldn't be read as a PDF", ex.Message);
    }
}
