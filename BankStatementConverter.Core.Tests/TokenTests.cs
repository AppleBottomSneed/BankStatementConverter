using BankStatementConverter.Core.Parsing;

namespace BankStatementConverter.Core.Tests;

public class TokenTests
{
    [Theory]
    [InlineData("1,234.56", "1234.56")]
    [InlineData("$1,234.56", "1234.56")]
    [InlineData("50.00", "50.00")]
    [InlineData("-50.00", "-50.00")]
    [InlineData("50.00-", "-50.00")]
    [InlineData("(50.00)", "-50.00")]
    [InlineData("1,234.56CR", "1234.56")]
    [InlineData("1,234.56DR", "-1234.56")]
    public void ParsesAmounts(string token, string expected)
    {
        Assert.True(AmountToken.TryParse(token, out var value));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
    }

    [Theory]
    [InlineData("123456")]
    [InlineData("12.5")]
    [InlineData("ACME")]
    [InlineData("1,23.45")]
    public void RejectsNonAmounts(string token) => Assert.False(AmountToken.TryParse(token, out _));

    [Theory]
    [InlineData("02 Jan", 2, 1, null)]
    [InlineData("2 Sept", 2, 9, null)]
    [InlineData("15 June 2025", 15, 6, 2025)]
    [InlineData("29 Feb", 29, 2, null)]
    [InlineData("03/04/25", 3, 4, 2025)]
    [InlineData("03/04/2025", 3, 4, 2025)]
    [InlineData("03-Apr-2025", 3, 4, 2025)]
    public void ParsesDates(string text, int day, int month, int? year)
    {
        Assert.True(DateToken.TryParse(text, false, out var d));
        Assert.Equal(new PartialDate(day, month, year), d);
    }

    [Theory]
    [InlineData("01 Jan 24")]   // ambiguous: "24 HOUR FITNESS"
    [InlineData("31 Feb")]
    [InlineData("12 Ma")]
    [InlineData("12 Payment")]
    [InlineData("13/13/25")]
    public void RejectsNonDates(string text) => Assert.False(DateToken.TryParse(text, false, out _));
}
