namespace BankStatementConverter.Core.Pdf;

/// <summary>A word and its horizontal position on the page, in PDF points.</summary>
public sealed record TextWord(string Text, double Left, double Right)
{
    public double Center => (Left + Right) / 2;
}

/// <summary>Words that share a baseline. Y is in PDF coordinates (larger = higher up the page).</summary>
public sealed record TextLine(int Page, double Y, IReadOnlyList<TextWord> Words)
{
    public string Text => string.Join(' ', Words.Select(w => w.Text));
}
