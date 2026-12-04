using BankStatementConverter.Core.Models;

namespace BankStatementConverter.Core.Parsing;

/// <summary>
/// Everything bank-specific lives here. The parsing engine is shared; supporting a new bank (or a
/// changed layout) should mostly mean adding or tweaking a profile.
/// </summary>
public sealed class BankProfile
{
    public required Bank Bank { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>Phrases searched for on page 1. ABNs are the most reliable: they're printed in the legal footer and never appear in transaction text.</summary>
    public IReadOnlyList<string> DetectionPhrases { get; init; } = [];

    // Column header words. A line containing a debit, credit and balance header starts the transaction table.
    public IReadOnlyList<string> DebitHeaders { get; init; } = ["Debit", "Debits", "Withdrawal", "Withdrawals"];
    public IReadOnlyList<string> CreditHeaders { get; init; } = ["Credit", "Credits", "Deposit", "Deposits"];
    public IReadOnlyList<string> BalanceHeaders { get; init; } = ["Balance"];

    /// <summary>Rows that carry the starting balance. Used for the running-balance check, not output.</summary>
    public IReadOnlyList<string> OpeningBalancePhrases { get; init; } =
        ["opening balance", "brought forward", "balance brought"];

    /// <summary>Rows that look like transactions but aren't (totals, closing balance).</summary>
    public IReadOnlyList<string> IgnorePhrases { get; init; } =
        ["closing balance", "carried forward", "balance carried", "total debits", "total credits",
         "totals at end", "transaction totals"];

    public bool AllowShortYearWithMonthName { get; init; }

    /// <summary>Max vertical gap (points) for a line without a date to count as a continuation of the row above.</summary>
    public double MaxRowGap { get; init; } = 18;
}

public static class BankProfiles
{
    public static BankProfile CommBank { get; } = new()
    {
        Bank = Bank.CommBank,
        DisplayName = "CommBank",
        DetectionPhrases = ["Commonwealth Bank", "CommBank", "commbank.com.au", "48 123 123 124"],
    };

    public static BankProfile Westpac { get; } = new()
    {
        Bank = Bank.Westpac,
        DisplayName = "Westpac",
        DetectionPhrases = ["Westpac Banking Corporation", "westpac.com.au", "33 007 457 141"],
    };

    public static BankProfile Nab { get; } = new()
    {
        Bank = Bank.Nab,
        DisplayName = "NAB",
        DetectionPhrases = ["National Australia Bank", "nab.com.au", "12 004 044 937"],
    };

    /// <summary>Fallback for unrecognised banks: same engine, default header words.</summary>
    public static BankProfile Generic { get; } = new()
    {
        Bank = Bank.Unknown,
        DisplayName = "Unknown bank",
    };

    public static IReadOnlyList<BankProfile> All { get; } = [CommBank, Westpac, Nab];
}
