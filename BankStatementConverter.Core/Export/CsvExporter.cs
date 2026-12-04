using System.Globalization;
using System.Text;
using BankStatementConverter.Core.Models;

namespace BankStatementConverter.Core.Export;

/// <summary>
/// Two outputs from the same rows:
/// - <see cref="ToCsv"/> for saving a .csv file.
/// - <see cref="ToClipboardText"/> for copy/paste: Excel splits pasted text on TABS, not commas,
///   so pasting CSV would put every row in column A.
/// </summary>
public static class CsvExporter
{
    private static readonly string[] Header = ["Date", "Description", "Debit", "Credit", "Balance"];

    /// <param name="dateFormat">dd/MM/yyyy suits Excel set to Australian regional settings.</param>
    public static string ToCsv(IEnumerable<Transaction> transactions, string dateFormat = "dd/MM/yyyy") =>
        Write(transactions, ",", dateFormat, EscapeCsv);

    public static string ToClipboardText(IEnumerable<Transaction> transactions, string dateFormat = "dd/MM/yyyy") =>
        Write(transactions, "\t", dateFormat, v => v.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));

    private static string Write(IEnumerable<Transaction> transactions, string delimiter, string dateFormat, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(delimiter, Header)).Append("\r\n");
        foreach (var t in transactions)
        {
            string[] fields =
            [
                t.Date.ToString(dateFormat, CultureInfo.InvariantCulture),
                escape(NeutraliseFormula(t.Description)),
                Money(t.Debit),
                Money(t.Credit),
                Money(t.Balance),
            ];
            sb.Append(string.Join(delimiter, fields)).Append("\r\n");
        }
        return sb.ToString();
    }

    // No thousands separators, so Excel reads the value as a number.
    private static string Money(decimal? value) => value?.ToString("0.00", CultureInfo.InvariantCulture) ?? "";

    private static string EscapeCsv(string value) =>
        value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;

    /// <summary>
    /// A description such as "=HYPERLINK(...)" would run as a formula when opened in Excel (CSV injection).
    /// A leading apostrophe makes Excel treat it as text.
    /// </summary>
    private static string NeutraliseFormula(string value) =>
        value.Length > 0 && "=+-@".Contains(value[0]) ? "'" + value : value;
}
