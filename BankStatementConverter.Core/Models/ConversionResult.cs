namespace BankStatementConverter.Core.Models;

public enum Bank
{
    Unknown,
    CommBank,
    Westpac,
    Nab,
}

/// <param name="BankName">Display name of the detected bank, e.g. "CommBank".</param>
/// <param name="Warnings">Non-fatal problems (skipped rows, balance mismatches). Show these to the user.</param>
public sealed record ConversionResult(
    Bank Bank,
    string BankName,
    IReadOnlyList<Transaction> Transactions,
    IReadOnlyList<string> Warnings);

/// <summary>Thrown when a statement can't be converted at all. The message is safe to show to the user.</summary>
public sealed class StatementConversionException(string message, Exception? inner = null)
    : Exception(message, inner);
