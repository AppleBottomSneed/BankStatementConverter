using BankStatementConverter.Core.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Exceptions;

namespace BankStatementConverter.Core.Pdf;

/// <summary>
/// Reads the text layer of a PDF and rebuilds visual lines. PDFs store positioned glyphs, not lines or
/// tables, so words are grouped into a line when their baselines are within <see cref="LineTolerance"/>.
/// </summary>
public static class PdfTextExtractor
{
    private const double LineTolerance = 3.0;

    public static IReadOnlyList<TextLine> ExtractLines(byte[] pdfBytes)
    {
        try
        {
            using var document = PdfDocument.Open(pdfBytes);
            var lines = new List<TextLine>();
            foreach (var page in document.GetPages())
            {
                lines.AddRange(GroupIntoLines(page));
            }
            return lines;
        }
        catch (PdfDocumentEncryptedException ex)
        {
            throw new StatementConversionException(
                "This PDF is password protected. Save an unlocked copy and try again.", ex);
        }
        catch (Exception ex) when (ex is not StatementConversionException)
        {
            throw new StatementConversionException("The file couldn't be read as a PDF.", ex);
        }
    }

    private static IEnumerable<TextLine> GroupIntoLines(Page page)
    {
        var words = page.GetWords()
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .OrderByDescending(w => w.BoundingBox.Bottom);

        var current = new List<Word>();
        double currentY = 0;
        foreach (var word in words)
        {
            if (current.Count > 0 && Math.Abs(currentY - word.BoundingBox.Bottom) > LineTolerance)
            {
                yield return ToLine(page.Number, currentY, current);
                current = [];
            }
            if (current.Count == 0)
            {
                currentY = word.BoundingBox.Bottom;
            }
            current.Add(word);
        }
        if (current.Count > 0)
        {
            yield return ToLine(page.Number, currentY, current);
        }
    }

    private static TextLine ToLine(int page, double y, List<Word> words) =>
        new(page, y, words
            .OrderBy(w => w.BoundingBox.Left)
            .Select(w => new TextWord(w.Text, w.BoundingBox.Left, w.BoundingBox.Right))
            .ToList());
}
