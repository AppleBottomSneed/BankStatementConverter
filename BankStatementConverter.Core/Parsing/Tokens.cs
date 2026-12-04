using System.Globalization;
using System.Text.RegularExpressions;

namespace BankStatementConverter.Core.Parsing;

/// <summary>A date as printed on the statement. Many statements omit the year ("02 Jan").</summary>
internal readonly record struct PartialDate(int Day, int Month, int? Year);

/// <summary>
/// Hand-rolled date parsing rather than DateTime.ParseExact: culture month abbreviations differ
/// (en-AU uses "Sept"/"June"), and year-less "29 Feb" fails in non-leap years.
/// </summary>
internal static partial class DateToken
{
    private static readonly string[] MonthNames =
        ["january", "february", "march", "april", "may", "june",
         "july", "august", "september", "october", "november", "december"];

    [GeneratedRegex(@"^(?<d>\d{1,2})[\s\-]+(?<m>[A-Za-z]{3,9})\.?(?:[\s\-]+(?<y>\d{4}|\d{2}))?$")]
    private static partial Regex MonthNameDate();

    [GeneratedRegex(@"^(?<d>\d{1,2})/(?<m>\d{1,2})/(?<y>\d{4}|\d{2})$")]
    private static partial Regex NumericDate();

    /// <param name="allowShortYearWithMonthName">
    /// Off by default: "01 Jan 24 HOUR FITNESS" would otherwise read "24" as the year.
    /// </param>
    public static bool TryParse(string text, bool allowShortYearWithMonthName, out PartialDate date)
    {
        date = default;
        int day, month;
        int? year = null;

        var m = MonthNameDate().Match(text);
        if (m.Success)
        {
            var monthNumber = MonthFromName(m.Groups["m"].Value);
            if (monthNumber is null) return false;
            month = monthNumber.Value;
            day = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            if (m.Groups["y"].Success)
            {
                var y = m.Groups["y"].Value;
                if (y.Length == 2 && !allowShortYearWithMonthName) return false;
                year = ToFullYear(y);
            }
        }
        else
        {
            var n = NumericDate().Match(text);
            if (!n.Success) return false;
            day = int.Parse(n.Groups["d"].Value, CultureInfo.InvariantCulture);
            month = int.Parse(n.Groups["m"].Value, CultureInfo.InvariantCulture);
            year = ToFullYear(n.Groups["y"].Value);
        }

        // 2000 is a leap year, so 29 Feb is accepted when the year is unknown.
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year ?? 2000, month)) return false;

        date = new PartialDate(day, month, year);
        return true;
    }

    /// <summary>Accepts any prefix of at least 3 letters: "Jan", "Sept", "June", "December".</summary>
    public static int? MonthFromName(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.Length < 3) return null;
        for (var i = 0; i < MonthNames.Length; i++)
        {
            if (MonthNames[i].StartsWith(lower, StringComparison.Ordinal)) return i + 1;
        }
        return null;
    }

    private static int ToFullYear(string y)
    {
        var value = int.Parse(y, CultureInfo.InvariantCulture);
        return y.Length == 2 ? 2000 + value : value;
    }
}

internal static partial class AmountToken
{
    // 1,234.56  1234.56  $1,234.56  -50.00  50.00-  (50.00)  1,234.56CR
    [GeneratedRegex(@"^-?\(?-?\$?(?:\d{1,3}(?:,\d{3})+|\d+)\.\d{2}\)?-?(?:CR|DR)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    /// <summary>Parses a money token. The value is signed: '-', parentheses or a DR suffix make it negative.</summary>
    public static bool TryParse(string token, out decimal value)
    {
        value = 0;
        if (!Pattern().IsMatch(token)) return false;

        var upper = token.ToUpperInvariant();
        var negative = upper.Contains('-') || upper.Contains('(') || upper.EndsWith("DR", StringComparison.Ordinal);
        var digits = new string(upper.Where(c => char.IsDigit(c) || c == '.').ToArray());
        value = decimal.Parse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (negative) value = -value;
        return true;
    }

    public static bool IsSignSuffix(string token) =>
        token.Equals("CR", StringComparison.OrdinalIgnoreCase) || token.Equals("DR", StringComparison.OrdinalIgnoreCase);
}
