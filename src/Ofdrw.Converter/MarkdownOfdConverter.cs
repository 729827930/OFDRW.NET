using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ofdrw.Core;
using Ofdrw.Layout;

namespace Ofdrw.Converter;

/// <summary>Options controlling pure-managed Markdown to OFD conversion.</summary>
public sealed record MarkdownOfdOptions(
    FlowPage? Page = null,
    double BodyFontSizeMm = 3.8,
    double LineSpacing = 1.35,
    int MaxInputBytes = 1024 * 1024,
    int MaxBlocks = 4000,
    string? AllowedImageDirectory = null,
    byte[]? BoldFontBytes = null,
    byte[]? MonoFontBytes = null,
    FlowPageText? Header = null,
    FlowPageText? Footer = null);

/// <summary>Output of <see cref="MarkdownOfdConverter.Convert"/>.</summary>
public sealed record MarkdownOfdResult(FlowResult Flow, IReadOnlyList<string> Diagnostics);

/// <summary>
/// Pure managed, zero-dependency, bounded Markdown → OFD converter built on <see cref="FlowDocument"/>.
/// Supports headings (#..######), paragraphs, inline bold/italic/code, bullet and ordered lists,
/// blockquotes, fenced code blocks, pipe tables, horizontal rules, and local images restricted to
/// <see cref="MarkdownOfdOptions.AllowedImageDirectory"/> (zero network requests or script execution).
/// </summary>
public static partial class MarkdownOfdConverter
{
    private static readonly Rgba BodyColor = new(30, 34, 40);
    private static readonly Rgba HeadingColor = new(18, 34, 58);
    private static readonly Rgba CodeColor = new(156, 48, 36);
    private static readonly Rgba QuoteTextColor = new(70, 78, 92);
    private static readonly Rgba QuoteBg = new(244, 246, 250);
    private static readonly Rgba QuoteBorder = new(96, 128, 178);
    private static readonly Rgba CodeBlockBg = new(246, 247, 249);
    private static readonly Rgba CodeBlockBorder = new(210, 214, 222);

    /// <summary>Converts a UTF-8 Markdown string into an OFD package using the caller-supplied licensed font.</summary>
    public static MarkdownOfdResult Convert(
        string markdown,
        ReadOnlyMemory<byte> fontBytes,
        MarkdownOfdOptions? options = null,
        DocumentInfo? info = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var opts = options ?? new();
        if (opts.MaxInputBytes is < 1 or > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(options), "MaxInputBytes must be 1..16MB.");
        if (opts.MaxBlocks is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(options), "MaxBlocks must be 1..10000.");
        if (!double.IsFinite(opts.BodyFontSizeMm) || opts.BodyFontSizeMm is < 1 or > 30) throw new ArgumentOutOfRangeException(nameof(options));
        if (Encoding.UTF8.GetByteCount(markdown) > opts.MaxInputBytes)
            throw new InvalidDataException($"Markdown input exceeds MaxInputBytes ({opts.MaxInputBytes}).");

        var diagnostics = new List<string>();
        var docInfo = info ?? new DocumentInfo(Guid.NewGuid().ToString("N"), Creator: "OFDRW.NET Markdown");
        var flow = new FlowDocument(opts.Page ?? new FlowPage(), docInfo);
        var bodyFont = flow.AddFont("MarkdownBody", fontBytes.Span);
        var boldFont = opts.BoldFontBytes is { Length: > 0 } bf ? flow.AddFont("MarkdownBold", bf) : bodyFont;
        var monoFont = opts.MonoFontBytes is { Length: > 0 } mf ? flow.AddFont("MarkdownMono", mf) : bodyFont;
        if (opts.Header != null || opts.Footer != null)
            flow.SetHeaderFooter(opts.Header, opts.Footer);

        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var allowedDir = string.IsNullOrWhiteSpace(opts.AllowedImageDirectory) ? null : Path.GetFullPath(opts.AllowedImageDirectory);
        var blockCount = 0;
        var anyContent = false;

        void CountBlock()
        {
            if (++blockCount > opts.MaxBlocks)
                throw new InvalidDataException($"Markdown block limit exceeded ({opts.MaxBlocks}).");
            anyContent = true;
        }

        for (var i = 0; i < lines.Length;)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();
            if (trimmed.Length == 0) { i++; continue; }

            // Fenced code block ```
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                var sb = new StringBuilder();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(lines[i]);
                    i++;
                }
                if (i < lines.Length) i++;
                CountBlock();
                var codeText = SanitizeFlowText(sb.ToString(), diagnostics);
                if (codeText.Length == 0) codeText = " ";
                var codeStyle = new ParagraphStyle(monoFont, Size: Math.Max(2.2, opts.BodyFontSizeMm * 0.88), LineSpacing: 1.3, Before: 1.5, After: 2.5, KeepTogether: true, Color: BodyColor);
                flow.AddBoxedParagraph(codeText, codeStyle, new FlowParagraphBox(
                    Padding: new FlowPadding(2.2, 2.8, 2.2, 2.8),
                    BorderWidth: 0.25,
                    Background: CodeBlockBg,
                    BorderColor: CodeBlockBorder) { BorderRadius = 1.2 });
                continue;
            }

            // Horizontal rule --- / *** / ___
            if (IsHorizontalRule(trimmed))
            {
                CountBlock();
                flow.AddHorizontalRule(thicknessMm: 0.3, beforeMm: 2.5, afterMm: 2.5);
                i++;
                continue;
            }

            // Heading #..######
            var hLevel = ParseHeadingLevel(trimmed);
            if (hLevel > 0)
            {
                var hText = trimmed[(hLevel + 1)..].Trim();
                var sizeScale = hLevel switch { 1 => 1.85, 2 => 1.5, 3 => 1.28, 4 => 1.12, 5 => 1.0, _ => 0.92 };
                CountBlock();
                var hStyle = new ParagraphStyle(boldFont, Size: opts.BodyFontSizeMm * sizeScale, LineSpacing: 1.25, Before: hLevel <= 2 ? 4 : 2.5, After: 2, KeepTogether: true, Color: HeadingColor);
                AddInlineOrPlain(flow, hText, hStyle, bodyFont, boldFont, monoFont, diagnostics);
                i++;
                continue;
            }

            // Standalone image ![alt](path)
            var imgMatch = ImageLineRegex().Match(trimmed);
            if (imgMatch.Success)
            {
                var src = imgMatch.Groups[2].Value.Trim();
                if (TryLoadLocalImage(src, allowedDir, diagnostics, out var imgBytes))
                {
                    CountBlock();
                    flow.AddImage(imgBytes, after: 2.5);
                }
                i++;
                continue;
            }

            // Blockquote >
            if (trimmed.StartsWith('>'))
            {
                var qLines = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('>'))
                {
                    var ql = lines[i].TrimStart();
                    qLines.Add(ql.Length > 1 && ql[1] == ' ' ? ql[2..] : ql[1..]);
                    i++;
                }
                var qText = SanitizeFlowText(string.Join('\n', qLines), diagnostics);
                CountBlock();
                var qStyle = new ParagraphStyle(bodyFont, Size: opts.BodyFontSizeMm * 0.95, LineSpacing: opts.LineSpacing, Before: 1.5, After: 2.5, KeepTogether: true, Color: QuoteTextColor);
                flow.AddBoxedParagraph(qText, qStyle, new FlowParagraphBox(
                    Padding: new FlowPadding(1.8, 2.8, 1.8, 3.2),
                    BorderWidth: 0.3,
                    Background: QuoteBg,
                    BorderColor: QuoteBorder) { BorderRadius = 1.0 });
                continue;
            }

            // Pipe table
            if (trimmed.Contains('|') && i + 1 < lines.Length && IsTableSeparator(lines[i + 1].Trim()))
            {
                var headerCells = SplitTableRow(trimmed);
                var colCount = Math.Min(16, Math.Max(1, headerCells.Count));
                var rows = new List<string[]> { NormalizeRow(headerCells, colCount, diagnostics) };
                i += 2;
                while (i < lines.Length)
                {
                    var rt = lines[i].Trim();
                    if (rt.Length == 0 || !rt.Contains('|')) break;
                    rows.Add(NormalizeRow(SplitTableRow(rt), colCount, diagnostics));
                    i++;
                }
                CountBlock();
                var weights = Enumerable.Repeat(1.0, colCount).ToArray();
                flow.AddTable(rows, weights, new TableTextStyle(bodyFont, Size: Math.Max(2.2, opts.BodyFontSizeMm * 0.9), LineSpacing: 1.25, Color: BodyColor), padding: 1.6, repeatHeader: true);
                continue;
            }

            // Bullet list - / * / +
            if (IsBulletItem(trimmed))
            {
                while (i < lines.Length && IsBulletItem(lines[i].Trim()))
                {
                    var itemText = lines[i].Trim()[2..].Trim();
                    CountBlock();
                    var liStyle = new ParagraphStyle(bodyFont, Size: opts.BodyFontSizeMm, LineSpacing: opts.LineSpacing, Before: 0.4, After: 0.9, Color: BodyColor) { LeftIndent = 5 };
                    AddInlineOrPlain(flow, "- " + itemText, liStyle, bodyFont, boldFont, monoFont, diagnostics);
                    i++;
                }
                continue;
            }

            // Ordered list 1. ...
            var olMatch = OrderedItemRegex().Match(trimmed);
            if (olMatch.Success)
            {
                while (i < lines.Length)
                {
                    var m = OrderedItemRegex().Match(lines[i].Trim());
                    if (!m.Success) break;
                    CountBlock();
                    var liStyle = new ParagraphStyle(bodyFont, Size: opts.BodyFontSizeMm, LineSpacing: opts.LineSpacing, Before: 0.4, After: 0.9, Color: BodyColor) { LeftIndent = 5 };
                    AddInlineOrPlain(flow, $"{m.Groups[1].Value}. {m.Groups[2].Value.Trim()}", liStyle, bodyFont, boldFont, monoFont, diagnostics);
                    i++;
                }
                continue;
            }

            // Paragraph (accumulate consecutive plain lines)
            var pParts = new List<string> { trimmed };
            i++;
            while (i < lines.Length)
            {
                var next = lines[i].Trim();
                if (next.Length == 0 || next.StartsWith("```", StringComparison.Ordinal) || next.StartsWith('>') ||
                    ParseHeadingLevel(next) > 0 || IsHorizontalRule(next) || IsBulletItem(next) ||
                    OrderedItemRegex().IsMatch(next) || ImageLineRegex().IsMatch(next) ||
                    (next.Contains('|') && i + 1 < lines.Length && IsTableSeparator(lines[i + 1].Trim())))
                    break;
                pParts.Add(next);
                i++;
            }
            var pText = string.Join(' ', pParts);
            CountBlock();
            var pStyle = new ParagraphStyle(bodyFont, Size: opts.BodyFontSizeMm, LineSpacing: opts.LineSpacing, Before: 0.5, After: 2.2, Color: BodyColor);
            AddInlineOrPlain(flow, pText, pStyle, bodyFont, boldFont, monoFont, diagnostics);
        }

        if (!anyContent)
            throw new InvalidDataException("Markdown input produced no renderable blocks.");

        return new MarkdownOfdResult(flow.Build(), diagnostics.AsReadOnly());
    }

    private static void AddInlineOrPlain(
        FlowDocument flow,
        string text,
        ParagraphStyle style,
        int bodyFont,
        int boldFont,
        int monoFont,
        List<string> diagnostics)
    {
        var spans = ParseInlineSpans(text, style, bodyFont, boldFont, monoFont, diagnostics);
        if (spans.Count == 1 && spans[0].Font == null && spans[0].Size == null && spans[0].Color == null)
            flow.AddParagraph(spans[0].Text, style);
        else
            flow.AddRichParagraph(spans, style);
    }

    private static List<FlowSpan> ParseInlineSpans(
        string raw,
        ParagraphStyle baseStyle,
        int bodyFont,
        int boldFont,
        int monoFont,
        List<string> diagnostics)
    {
        var spans = new List<FlowSpan>();
        var buf = new StringBuilder();
        void FlushPlain()
        {
            if (buf.Length > 0)
            {
                spans.Add(new FlowSpan(SanitizeFlowText(buf.ToString(), diagnostics)));
                buf.Clear();
            }
        }

        for (var i = 0; i < raw.Length;)
        {
            if (raw[i] == '`')
            {
                var close = raw.IndexOf('`', i + 1);
                if (close > i + 1)
                {
                    FlushPlain();
                    var code = SanitizeFlowText(raw[(i + 1)..close], diagnostics);
                    spans.Add(new FlowSpan(code, Font: monoFont, Size: Math.Max(2.0, baseStyle.Size * 0.9), Color: CodeColor));
                    i = close + 1;
                    continue;
                }
            }
            if (i + 3 < raw.Length && raw[i] == '*' && raw[i + 1] == '*')
            {
                var close = raw.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (close > i + 2)
                {
                    FlushPlain();
                    var bold = SanitizeFlowText(raw[(i + 2)..close], diagnostics);
                    spans.Add(new FlowSpan(bold, Font: boldFont, Color: HeadingColor));
                    i = close + 2;
                    continue;
                }
            }
            if (raw[i] == '*' && i + 2 < raw.Length && raw[i + 1] != ' ')
            {
                var close = raw.IndexOf('*', i + 1);
                if (close > i + 1)
                {
                    FlushPlain();
                    var em = SanitizeFlowText(raw[(i + 1)..close], diagnostics);
                    spans.Add(new FlowSpan(em, Color: QuoteTextColor));
                    i = close + 1;
                    continue;
                }
            }
            buf.Append(raw[i++]);
        }
        FlushPlain();
        if (spans.Count == 0) spans.Add(new FlowSpan(" "));
        return spans;
    }

    internal static string SanitizeFlowText(string input, List<string> diagnostics)
    {
        if (string.IsNullOrEmpty(input)) return "";
        var sb = new StringBuilder(input.Length);
        var dropped = 0;
        for (var i = 0; i < input.Length;)
        {
            if (input[i] == '\t') { sb.Append("  "); i++; continue; }
            if (Rune.DecodeFromUtf16(input.AsSpan(i), out var rune, out var used) != System.Buffers.OperationStatus.Done)
            {
                dropped++; i++; continue;
            }
            var cp = rune.Value;
            if (cp == '\n' || cp is >= 32 and <= 0x24F or >= 0x3000 and <= 0x303F or >= 0x3400 and <= 0x9FFF or >= 0xFF01 and <= 0xFF60 or >= 0xFFE0 and <= 0xFFE6 or >= 0x20000 and <= 0x323AF)
            {
                var cat = Rune.GetUnicodeCategory(rune);
                if (cp == '\n' || cat is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control))
                {
                    sb.Append(rune.ToString());
                    i += used;
                    continue;
                }
            }
            // Common ASCII-safe symbol substitutions for Markdown bullets/dashes/quotes.
            if (cp is 0x2022 or 0x2013 or 0x2014 or 0x2018 or 0x2019 or 0x201C or 0x201D)
            {
                sb.Append(cp switch { 0x2022 => '-', 0x2013 or 0x2014 => '-', 0x2018 or 0x2019 => '\'', _ => '"' });
                i += used;
                continue;
            }
            dropped++;
            i += used;
        }
        if (dropped > 0)
            diagnostics.Add($"Replaced/omitted {dropped} unsupported Unicode scalar(s) outside FlowDocument's Latin/Han subset.");
        return sb.ToString();
    }

    internal static bool TryLoadLocalImage(string src, string? allowedDir, List<string> diagnostics, out byte[] bytes)
    {
        bytes = [];
        if (src.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || src.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add($"Blocked external image URL (zero-network policy): {src}");
            return false;
        }
        if (src.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var comma = src.IndexOf(',');
            if (comma > 0 && src[..comma].Contains(";base64", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    bytes = System.Convert.FromBase64String(src[(comma + 1)..]);
                    return true;
                }
                catch (FormatException)
                {
                    diagnostics.Add("Invalid base64 data URI image skipped.");
                    return false;
                }
            }
            diagnostics.Add("Unsupported non-base64 image data URI skipped.");
            return false;
        }
        if (allowedDir is null)
        {
            diagnostics.Add($"Local image skipped because AllowedImageDirectory is not configured: {src}");
            return false;
        }
        var combined = Path.GetFullPath(Path.Combine(allowedDir, src));
        var prefix = allowedDir.EndsWith(Path.DirectorySeparatorChar) ? allowedDir : allowedDir + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add($"Blocked image path traversal outside AllowedImageDirectory: {src}");
            return false;
        }
        if (!File.Exists(combined))
        {
            diagnostics.Add($"Local image file not found: {src}");
            return false;
        }
        bytes = File.ReadAllBytes(combined);
        return true;
    }

    private static int ParseHeadingLevel(string trimmed)
    {
        var count = 0;
        while (count < trimmed.Length && trimmed[count] == '#') count++;
        return count is >= 1 and <= 6 && count < trimmed.Length && trimmed[count] == ' ' ? count : 0;
    }

    private static bool IsHorizontalRule(string trimmed)
    {
        if (trimmed.Length < 3) return false;
        var ch = trimmed[0];
        if (ch is not ('-' or '*' or '_')) return false;
        var count = 0;
        foreach (var c in trimmed)
        {
            if (c == ch) count++;
            else if (c != ' ') return false;
        }
        return count >= 3;
    }

    private static bool IsBulletItem(string trimmed)
        => trimmed.Length >= 2 && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ';

    private static bool IsTableSeparator(string trimmed)
    {
        var cells = SplitTableRow(trimmed);
        return cells.Count > 0 && cells.All(c => c.Length > 0 && c.All(ch => ch is '-' or ':' or ' '));
    }

    private static List<string> SplitTableRow(string trimmed)
    {
        var s = trimmed.Trim();
        if (s.StartsWith('|')) s = s[1..];
        if (s.EndsWith('|')) s = s[..^1];
        return s.Split('|').Select(c => c.Trim()).ToList();
    }

    private static string[] NormalizeRow(List<string> raw, int cols, List<string> diagnostics)
    {
        var row = new string[cols];
        for (var i = 0; i < cols; i++)
            row[i] = i < raw.Count ? SanitizeFlowText(raw[i], diagnostics) : "";
        return row;
    }

    [GeneratedRegex(@"^!\[([^\]]*)\]\(([^)]+)\)$")]
    private static partial Regex ImageLineRegex();

    [GeneratedRegex(@"^(\d+)\.\s+(.+)$")]
    private static partial Regex OrderedItemRegex();
}
