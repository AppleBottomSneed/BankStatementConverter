using BankStatementConverter.Core.Models;
using BankStatementConverter.Core.Pdf;

namespace BankStatementConverter.Core.Tests;

/// <summary>
/// Builds statement pages from text placed at x positions, standing in for PdfTextExtractor output.
/// Columns: date 40, description 100, debit ~380, credit ~450, balance ~530.
/// </summary>
public class ParserTests
{
    private const double Debit = 380, Credit = 450, Balance = 530;

    private sealed class PageBuilder
    {
        private readonly List<TextLine> _lines = [];
        private int _page = 1;
        private double _y = 800;

        public PageBuilder Line(params (string Text, double X)[] cells)
        {
            var words = new List<TextWord>();
            foreach (var (text, x) in cells)
            {
                // Amount columns: x is the centre. Others: x is the left edge.
                var parts = text.Split(' ');
                var width = parts.Sum(p => p.Length * 5.0) + (parts.Length - 1) * 3;
                var left = x >= Debit - 20 ? x - width / 2 : x;
                foreach (var p in parts)
                {
                    words.Add(new TextWord(p, left, left + p.Length * 5.0));
                    left += p.Length * 5.0 + 3;
                }
            }
            _lines.Add(new TextLine(_page, _y, words));
            _y -= 12;
            return this;
        }

        public PageBuilder Gap(double points) { _y -= points; return this; }
        public PageBuilder NewPage() { _page++; _y = 800; return this; }
        public IReadOnlyList<TextLine> Build() => _lines;
    }

    private static PageBuilder CommBankHeader(string period = "1 Dec 2025 - 31 Jan 2026") =>
        new PageBuilder()
            .Line(("Commonwealth Bank of Australia ABN 48 123 123 124", 40))
            .Line(($"Statement Period {period}", 40))
            .Gap(20)
            .Line(("Date", 40), ("Transaction", 100), ("Debit", Debit), ("Credit", Credit), ("Balance", Balance));

    [Fact]
    public void ParsesCommBankStyleStatement()
    {
        var lines = CommBankHeader()
            .Line(("01 Dec 2025", 40), ("OPENING BALANCE", 100), ("$1,000.00 CR", Balance))
            .Line(("03 Dec", 40), ("Woolworths 1234 Sydney", 100), ("45.20", Debit), ("$954.80 CR", Balance))
            .Line(("15 Dec", 40), ("Salary ACME PTY LTD", 100), ("2,500.00", Credit), ("$3,454.80 CR", Balance))
            .Line(("02 Jan", 40), ("Direct Debit 998877", 100))
            .Line(("AAMI INSURANCE", 100), ("120.00", Debit), ("$3,334.80 CR", Balance))
            .Line(("31 Jan", 40), ("CLOSING BALANCE", 100), ("$3,334.80 CR", Balance))
            .Build();

        var result = new StatementConverter().Convert(lines);

        Assert.Equal(Bank.CommBank, result.Bank);
        Assert.Empty(result.Warnings);
        Assert.Collection(result.Transactions,
            t => Assert.Equal(new Transaction(new(2025, 12, 3), "Woolworths 1234 Sydney", 45.20m, null, 954.80m), t),
            t => Assert.Equal(new Transaction(new(2025, 12, 15), "Salary ACME PTY LTD", null, 2500.00m, 3454.80m), t),
            // Year rolls over to 2026; wrapped description with amounts on the second line.
            t => Assert.Equal(new Transaction(new(2026, 1, 2), "Direct Debit 998877 AAMI INSURANCE", 120.00m, null, 3334.80m), t));
    }

    [Fact]
    public void HandlesDateOncePerDayAndBalanceOnlyOnSomeRows()
    {
        var lines = new PageBuilder()
            .Line(("National Australia Bank Limited ABN 12 004 044 937", 40))
            .Line(("Date", 40), ("Particulars", 100), ("Debits", Debit), ("Credits", Credit), ("Balance", Balance))
            .Line(("1 Mar 2025", 40), ("Brought forward", 100), ("500.00 CR", Balance))
            .Line(("2 Mar 2025", 40), ("Coffee", 100), ("5.00", Debit))
            .Line(("Lunch", 100), ("15.00", Debit), ("480.00 CR", Balance))
            .Line(("3 Mar 2025", 40), ("Refund", 100), ("20.00", Credit), ("500.00 CR", Balance))
            .Line(("Carried forward", 100), ("500.00 CR", Balance))
            .Build();

        var result = new StatementConverter().Convert(lines);

        Assert.Equal(Bank.Nab, result.Bank);
        Assert.Empty(result.Warnings);
        Assert.Equal(3, result.Transactions.Count);
        Assert.Equal(new Transaction(new(2025, 3, 2), "Lunch", 15.00m, null, 480.00m), result.Transactions[1]);
    }

    [Fact]
    public void ParsesWestpacNumericDatesAcrossPages()
    {
        var lines = new PageBuilder()
            .Line(("Westpac Banking Corporation ABN 33 007 457 141", 40))
            .Line(("Date", 40), ("Transaction Description", 100), ("Debit", Debit), ("Credit", Credit), ("Balance", Balance))
            .Line(("01/07/25", 40), ("Opening Balance", 100), ("100.00", Balance))
            .Line(("02/07/25", 40), ("Transfer In", 100), ("50.00", Credit), ("150.00", Balance))
            .Line(("Page 1 of 2", 250))
            .NewPage()
            .Line(("Date", 40), ("Transaction Description", 100), ("Debit", Debit), ("Credit", Credit), ("Balance", Balance))
            .Line(("05/07/25", 40), ("Overdrawn Fee", 100), ("200.00", Debit), ("50.00 DR", Balance))
            .Build();

        var result = new StatementConverter().Convert(lines);

        Assert.Equal(Bank.Westpac, result.Bank);
        Assert.Empty(result.Warnings);
        Assert.Equal("Transfer In", result.Transactions[0].Description); // footer not appended
        Assert.Equal(new Transaction(new(2025, 7, 5), "Overdrawn Fee", 200.00m, null, -50.00m), result.Transactions[1]);
    }

    [Fact]
    public void WarnsWhenRunningBalanceDoesNotAddUp()
    {
        var lines = CommBankHeader()
            .Line(("01 Dec 2025", 40), ("OPENING BALANCE", 100), ("$100.00 CR", Balance))
            .Line(("03 Dec", 40), ("Shop", 100), ("10.00", Debit), ("$80.00 CR", Balance))
            .Build();

        var result = new StatementConverter().Convert(lines);

        Assert.Contains(result.Warnings, w => w.Contains("expected 90.00, statement shows 80.00"));
    }

    [Fact]
    public void UnknownBankUsesGenericLayoutWithWarning()
    {
        var lines = new PageBuilder()
            .Line(("Some Credit Union", 40))
            .Line(("Date", 40), ("Details", 100), ("Withdrawals", Debit), ("Deposits", Credit), ("Balance", Balance))
            .Line(("02 Jan 2025", 40), ("Shop", 100), ("10.00", Debit), ("90.00", Balance))
            .Build();

        var result = new StatementConverter().Convert(lines);

        Assert.Equal(Bank.Unknown, result.Bank);
        Assert.Single(result.Transactions);
        Assert.Contains("wasn't recognised", result.Warnings[0]);
    }

    [Fact]
    public void ThrowsWhenNoTableFound()
    {
        var lines = new PageBuilder().Line(("Just a letter", 40)).Build();
        var ex = Assert.Throws<StatementConversionException>(() => new StatementConverter().Convert(lines));
        Assert.Contains("Couldn't find a transaction table", ex.Message);
    }

    [Fact]
    public void ThrowsWhenNoText()
    {
        var ex = Assert.Throws<StatementConversionException>(() => new StatementConverter().Convert(Array.Empty<TextLine>()));
        Assert.Contains("no text layer", ex.Message);
    }
}
