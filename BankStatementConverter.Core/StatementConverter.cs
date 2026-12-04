using BankStatementConverter.Core.Models;
using BankStatementConverter.Core.Parsing;
using BankStatementConverter.Core.Pdf;

namespace BankStatementConverter.Core;

/// <summary>
/// Entry point for the UI: PDF stream in, transactions out.
/// PDF bytes -> text lines with positions -> detect bank -> parse with that bank's profile.
/// </summary>
public sealed class StatementConverter(IReadOnlyList<BankProfile> profiles)
{
    public StatementConverter() : this(BankProfiles.All) { }

    /// <summary>Runs off the UI thread. Throws <see cref="StatementConversionException"/> with a user-facing message on failure.</summary>
    public async Task<ConversionResult> ConvertAsync(Stream pdf, CancellationToken cancellationToken = default)
    {
        // Picker streams on Android/iOS aren't always seekable; PdfPig needs random access.
        using var buffer = new MemoryStream();
        await pdf.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.ToArray();
        return await Task.Run(() => Convert(bytes), cancellationToken).ConfigureAwait(false);
    }

    public ConversionResult Convert(byte[] pdfBytes) => Convert(PdfTextExtractor.ExtractLines(pdfBytes));

    public ConversionResult Convert(IReadOnlyList<TextLine> lines)
    {
        if (lines.Count == 0)
        {
            throw new StatementConversionException(
                "This PDF has no text layer (it's probably a scan or photo). Download the statement from internet banking instead.");
        }
        return new StatementParser(DetectBank(lines)).Parse(lines);
    }

    /// <summary>Scores each profile by how many of its phrases appear on page 1. No hits means the generic profile.</summary>
    public BankProfile DetectBank(IReadOnlyList<TextLine> lines)
    {
        var firstPage = string.Join(' ', lines.Where(l => l.Page == lines[0].Page).Select(l => l.Text));
        var normalised = string.Join(' ', firstPage.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return profiles
            .Select(p => (Profile: p, Score: p.DetectionPhrases.Count(ph => normalised.Contains(ph, StringComparison.OrdinalIgnoreCase))))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Select(x => x.Profile)
            .FirstOrDefault() ?? BankProfiles.Generic;
    }
}
