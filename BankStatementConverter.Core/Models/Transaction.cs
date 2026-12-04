namespace BankStatementConverter.Core.Models;

/// <summary>One row of a bank statement. Debit and Credit are always positive; Balance is signed (negative = overdrawn).</summary>
public sealed record Transaction(
    DateOnly Date,
    string Description,
    decimal? Debit,
    decimal? Credit,
    decimal? Balance);
