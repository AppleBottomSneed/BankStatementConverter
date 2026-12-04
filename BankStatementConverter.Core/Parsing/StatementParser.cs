using System.Globalization;
using System.Text.RegularExpressions;
using BankStatementConverter.Core.Models;
using BankStatementConverter.Core.Pdf;

namespace BankStatementConverter.Core.Parsing;

/// <summary>
/// Turns positioned text lines into transactions.
///
/// 1. Find the table header ("Debit ... Credit ... Balance") and remember each column's x position.
/// 2. A line starting with a date begins a new row. Money tokens are assigned to whichever column
///    header they sit under; everything else is description.
/// 3. Lines without a date either continue the previous row's description, supply its amounts
///    (when the amounts are printed on the last line of a wrapped row), or are another transaction
///    on the same day (banks that only print the date once per day).
/// 4. Fill in missing years from the statement period, then verify the running balance.
/// </summary>
public sealed partial class StatementParser(BankProfile profile)
{
    // Amounts may be wider than the header above them; allow them to start this far left of it.
    private const double AmountZoneSlack = 40;

    private sealed record ColumnLayout(double DebitX, double CreditX, double BalanceX, double AmountZoneLeft);

    private sealed record Cells(List<string> Description, double? DescriptionLeft, decimal? Debit, decimal? Credit, decimal? Balance)
    {
        public bool HasAmounts => Debit is not null || Credit is not null || Balance is not null;
    }

    private sealed class RawRow(PartialDate date, TextLine line)
    {
        public PartialDate Date { get; } = date;
        public List<string> Description { get; } = [];
        public decimal? Debit { get; set; }
        public decimal? Credit { get; set; }
        public decimal? Balance { get; set; }
        public TextLine LastLine { get; set; } = line;
        /// <summary>Left edge of the description column for this row; continuation lines must line up with it.</summary>
        public double? DescriptionLeft { get; private set; }
        public bool HasAmounts => Debit is not null || Credit is not null || Balance is not null;
        public string Text => string.Join(' ', Description);

        public void Absorb(Cells cells, TextLine line)
        {
            DescriptionLeft ??= cells.DescriptionLeft;
            Description.AddRange(cells.Description);
            Debit ??= cells.Debit;
            Credit ??= cells.Credit;
            Balance ??= cells.Balance;
            LastLine = line;
        }
    }

    public ConversionResult Parse(IReadOnlyList<TextLine> lines)
    {
        var warnings = new List<string>();
        var rows = new List<RawRow>();
        decimal? openingBalance = null;
        ColumnLayout? layout = null;
        RawRow? current = null;
        PartialDate? lastDate = null;
        var page = 0;

        void Commit()
        {
            if (current is null) return;
            if (current.Debit is null && current.Credit is null)
            {
                warnings.Add($"Skipped a row with no debit or credit amount: \"{FormatPartial(current.Date)} {current.Text}\"");
            }
            else
            {
                rows.Add(current);
            }
            current = null;
        }

        foreach (var line in lines)
        {
            if (line.Page != page)
            {
                Commit();
                page = line.Page;
            }

            // Header is repeated on each page; the previous page's layout is kept if it isn't.
            if (TryReadHeader(line, out var header))
            {
                Commit();
                layout = header;
                continue;
            }
            if (layout is null) continue; // account details, address etc. above the table

            var (dateWordCount, date) = ReadLeadingDate(line.Words);
            var cells = SplitCells(line.Words, dateWordCount, layout);
            var lower = line.Text.ToLowerInvariant();

            if (ContainsAny(lower, profile.OpeningBalancePhrases))
            {
                Commit();
                openingBalance ??= cells.Balance;
                lastDate = date ?? lastDate;
                continue;
            }
            if (ContainsAny(lower, profile.IgnorePhrases))
            {
                Commit();
                continue;
            }

            if (date is not null)
            {
                Commit();
                current = new RawRow(date.Value, line);
                current.Absorb(cells, line);
                lastDate = date;
            }
            else if (cells.HasAmounts && current is { HasAmounts: false } && IsContinuation(current, line, cells))
            {
                current.Absorb(cells, line); // wrapped row with the amounts on its last line
            }
            else if (cells.HasAmounts && lastDate is not null && cells.Description.Count > 0)
            {
                Commit();
                current = new RawRow(lastDate.Value, line); // same-day row, date not repeated
                current.Absorb(cells, line);
            }
            else if (!cells.HasAmounts && current is not null && IsContinuation(current, line, cells))
            {
                current.Absorb(cells, line);
            }
            // Anything else (page footers, notes) is dropped.
        }
        Commit();

        var transactions = ResolveDates(rows, lines, warnings);
        CheckRunningBalance(transactions, openingBalance, warnings);

        if (profile.Bank == Bank.Unknown)
        {
            warnings.Insert(0, "The bank wasn't recognised, so a generic layout was used. Check the output carefully.");
        }
        if (transactions.Count == 0)
        {
            throw new StatementConversionException(layout is null
                ? "Couldn't find a transaction table (Debit / Credit / Balance columns) in this PDF."
                : "Found the transaction table but couldn't read any transactions from it.");
        }

        return new ConversionResult(profile.Bank, profile.DisplayName, transactions, warnings);
    }

    private bool TryReadHeader(TextLine line, out ColumnLayout layout)
    {
        layout = null!;
        var debit = FindHeaderWord(line, profile.DebitHeaders);
        var credit = FindHeaderWord(line, profile.CreditHeaders);
        var balance = FindHeaderWord(line, profile.BalanceHeaders);
        if (debit is null || credit is null || balance is null) return false;
        if (line.Words.Any(w => AmountToken.TryParse(w.Text, out _))) return false; // a transaction mentioning "balance"

        var left = Math.Min(debit.Left, Math.Min(credit.Left, balance.Left));
        layout = new ColumnLayout(debit.Center, credit.Center, balance.Center, left - AmountZoneSlack);
        return true;
    }

    private static TextWord? FindHeaderWord(TextLine line, IReadOnlyList<string> aliases) =>
        line.Words.FirstOrDefault(w =>
        {
            var text = w.Text.Trim('(', ')', '$', ':', '.', ' ');
            return aliases.Any(a => a.Equals(text, StringComparison.OrdinalIgnoreCase));
        });

    /// <summary>Tries the first 3, 2, then 1 words, so "02 Jan 2024" wins over "02 Jan".</summary>
    private (int WordCount, PartialDate? Date) ReadLeadingDate(IReadOnlyList<TextWord> words)
    {
        for (var n = Math.Min(3, words.Count); n >= 1; n--)
        {
            var text = string.Join(' ', words.Take(n).Select(w => w.Text));
            if (DateToken.TryParse(text, profile.AllowShortYearWithMonthName, out var date))
            {
                return (n, date);
            }
        }
        return (0, null);
    }

    private static Cells SplitCells(IReadOnlyList<TextWord> words, int skip, ColumnLayout layout)
    {
        var description = new List<string>();
        double? descriptionLeft = null;
        decimal? debit = null, credit = null, balance = null;

        for (var i = skip; i < words.Count; i++)
        {
            var word = words[i];
            var inAmountZone = word.Right >= layout.AmountZoneLeft;

            if (inAmountZone && word.Text == "$") continue;

            if (inAmountZone && AmountToken.TryParse(word.Text, out var value))
            {
                // "1,234.56 CR" is often extracted as two words.
                if (i + 1 < words.Count && AmountToken.IsSignSuffix(words[i + 1].Text))
                {
                    if (words[i + 1].Text.Equals("DR", StringComparison.OrdinalIgnoreCase)) value = -Math.Abs(value);
                    i++;
                }

                var distances = new[]
                {
                    Math.Abs(word.Center - layout.DebitX),
                    Math.Abs(word.Center - layout.CreditX),
                    Math.Abs(word.Center - layout.BalanceX),
                };
                switch (Array.IndexOf(distances, distances.Min()))
                {
                    case 0: debit ??= Math.Abs(value); break;
                    case 1: credit ??= Math.Abs(value); break;
                    default: balance ??= value; break;
                }
                continue;
            }

            descriptionLeft ??= word.Left;
            description.Add(word.Text);
        }

        return new Cells(description, descriptionLeft, debit, credit, balance);
    }

    /// <summary>Directly below the row, and starting in the same column as its description (so page footers aren't swallowed).</summary>
    private bool IsContinuation(RawRow row, TextLine line, Cells cells)
    {
        const double ColumnTolerance = 15;
        var gap = row.LastLine.Y - line.Y;
        var aligned = row.DescriptionLeft is null || cells.DescriptionLeft is null
            || Math.Abs(row.DescriptionLeft.Value - cells.DescriptionLeft.Value) <= ColumnTolerance;
        return row.LastLine.Page == line.Page && gap > 0 && gap <= profile.MaxRowGap && aligned;
    }

    private static bool ContainsAny(string text, IReadOnlyList<string> phrases) =>
        phrases.Any(p => text.Contains(p, StringComparison.OrdinalIgnoreCase));

    // ---- Years ----------------------------------------------------------------------------------

    [GeneratedRegex(@"(?<s>\d{1,2}(?:\s+[A-Za-z]{3,9}\s+|/\d{1,2}/)\d{4})\s*(?:-|–|to|until)\s*(?<e>\d{1,2}(?:\s+[A-Za-z]{3,9}\s+|/\d{1,2}/)\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex PeriodPattern();

    /// <summary>
    /// Statements like CommBank's print "02 Jan" with no year. The year comes from the statement
    /// period ("1 Dec 2025 - 31 Jan 2026"): a date is placed in the start year unless that would put
    /// it well before the period starts, in which case it belongs to the next year.
    /// Without a period, years roll over whenever the month goes backwards (Dec -> Jan).
    /// </summary>
    private static List<Transaction> ResolveDates(List<RawRow> rows, IReadOnlyList<TextLine> lines, List<string> warnings)
    {
        DateOnly? periodStart = null;
        var match = PeriodPattern().Match(string.Join('\n', lines.Select(l => l.Text)));
        if (match.Success && DateToken.TryParse(match.Groups["s"].Value, false, out var s) && s.Year is int sy)
        {
            periodStart = new DateOnly(sy, s.Month, s.Day);
        }

        var needsYear = rows.Any(r => r.Date.Year is null);
        if (needsYear && periodStart is null)
        {
            warnings.Add("Couldn't find the statement period, so years were guessed. Check the dates.");
        }

        var year = periodStart?.Year ?? rows.FirstOrDefault(r => r.Date.Year is not null)?.Date.Year ?? DateTime.Today.Year;
        int? previousMonth = null;
        var result = new List<Transaction>(rows.Count);

        foreach (var row in rows)
        {
            var d = row.Date;
            int resolvedYear;
            if (d.Year is int explicitYear)
            {
                resolvedYear = year = explicitYear;
            }
            else if (periodStart is DateOnly start)
            {
                resolvedYear = start.Year;
                if (IsValid(resolvedYear, d) && new DateOnly(resolvedYear, d.Month, d.Day) < start.AddDays(-7)) resolvedYear++;
            }
            else
            {
                if (previousMonth is int pm && d.Month < pm) year++;
                resolvedYear = year;
            }
            previousMonth = d.Month;

            if (!IsValid(resolvedYear, d))
            {
                warnings.Add($"Skipped a row with an impossible date ({d.Day}/{d.Month}/{resolvedYear}): \"{row.Text}\"");
                continue;
            }
            result.Add(new Transaction(new DateOnly(resolvedYear, d.Month, d.Day), row.Text, row.Debit, row.Credit, row.Balance));
        }
        return result;
    }

    private static bool IsValid(int year, PartialDate d) => d.Day <= DateTime.DaysInMonth(year, d.Month);

    // ---- Validation -----------------------------------------------------------------------------

    /// <summary>
    /// opening - debit + credit should equal the printed balance on every row that has one. A mismatch
    /// almost always means a row was missed or an amount landed in the wrong column, so it's reported.
    /// </summary>
    private static void CheckRunningBalance(List<Transaction> transactions, decimal? openingBalance, List<string> warnings)
    {
        var running = openingBalance;
        foreach (var t in transactions)
        {
            var expected = running - (t.Debit ?? 0) + (t.Credit ?? 0);
            if (expected is decimal e && t.Balance is decimal b && Math.Abs(e - b) > 0.005m)
            {
                warnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Balance doesn't add up at {t.Date:dd/MM/yyyy} \"{t.Description}\": expected {e:0.00}, statement shows {b:0.00}. A row may have been misread."));
            }
            running = t.Balance ?? expected;
        }
    }

    private static string FormatPartial(PartialDate d) =>
        d.Year is int y ? $"{d.Day:00}/{d.Month:00}/{y}" : $"{d.Day:00}/{d.Month:00}";
}
