using System.Globalization;
using System.Net;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Layout;

namespace Ofdrw.Converter;

/// <summary>Options controlling pure-managed safe HTML subset to OFD conversion.</summary>
public sealed record SimpleHtmlOfdOptions(
    FlowPage? Page = null,
    double BodyFontSizeMm = 3.8,
    double LineSpacing = 1.35,
    int MaxInputBytes = 1024 * 1024,
    int MaxNodes = 10000,
    int MaxDepth = 64,
    string? AllowedImageDirectory = null,
    byte[]? BoldFontBytes = null,
    byte[]? MonoFontBytes = null,
    FlowPageText? Header = null,
    FlowPageText? Footer = null);

/// <summary>Output of <see cref="SimpleHtmlOfdConverter.Convert"/>.</summary>
public sealed record SimpleHtmlOfdResult(FlowResult Flow, IReadOnlyList<string> Diagnostics);

/// <summary>
/// Pure managed, zero-dependency, bounded safe HTML subset → OFD converter.
/// Supports h1..h6, p, div, br, hr, ul/ol/li, blockquote, pre/code, b/strong/i/em/span,
/// table/thead/tbody/tr/th/td, local/data-URI img, and basic inline style (color, background-color,
/// font-size, text-align, margin-top, margin-bottom).
/// Explicitly strips script, style, iframe, object, embed, and external URLs with diagnostics.
/// </summary>
public static class SimpleHtmlOfdConverter
{
    private static readonly HashSet<string> VoidTags = new(StringComparer.OrdinalIgnoreCase) { "br", "hr", "img", "meta", "link", "input" };
    private static readonly HashSet<string> UnsafeRawTags = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "iframe", "object", "embed", "noscript" };

    private sealed class HtmlNode
    {
        public string Tag = "";
        public string Text = "";
        public Dictionary<string, string> Attrs = new(StringComparer.OrdinalIgnoreCase);
        public List<HtmlNode> Children = [];
        public bool IsText => Tag == "#text";
    }

    /// <summary>Converts a safe HTML subset string into an OFD package using the caller-supplied licensed font.</summary>
    public static SimpleHtmlOfdResult Convert(
        string html,
        ReadOnlyMemory<byte> fontBytes,
        SimpleHtmlOfdOptions? options = null,
        DocumentInfo? info = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        var opts = options ?? new();
        if (opts.MaxInputBytes is < 1 or > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(options));
        if (opts.MaxNodes is < 1 or > 100000 || opts.MaxDepth is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(options));
        if (Encoding.UTF8.GetByteCount(html) > opts.MaxInputBytes)
            throw new InvalidDataException($"HTML input exceeds MaxInputBytes ({opts.MaxInputBytes}).");

        var diagnostics = new List<string>();
        var root = ParseHtml(html, opts.MaxNodes, opts.MaxDepth, diagnostics);
        var body = FindFirst(root, "body") ?? root;

        var docInfo = info ?? new DocumentInfo(Guid.NewGuid().ToString("N"), Creator: "OFDRW.NET Safe HTML");
        var flow = new FlowDocument(opts.Page ?? new FlowPage(), docInfo);
        var bodyFont = flow.AddFont("HtmlBody", fontBytes.Span);
        var boldFont = opts.BoldFontBytes is { Length: > 0 } bf ? flow.AddFont("HtmlBold", bf) : bodyFont;
        var monoFont = opts.MonoFontBytes is { Length: > 0 } mf ? flow.AddFont("HtmlMono", mf) : bodyFont;
        if (opts.Header != null || opts.Footer != null)
            flow.SetHeaderFooter(opts.Header, opts.Footer);

        var allowedDir = string.IsNullOrWhiteSpace(opts.AllowedImageDirectory) ? null : Path.GetFullPath(opts.AllowedImageDirectory);
        var baseStyle = new ParagraphStyle(bodyFont, Size: opts.BodyFontSizeMm, LineSpacing: opts.LineSpacing, Before: 0.5, After: 2.0, Color: new Rgba(30, 34, 40));
        var emitted = false;

        RenderChildren(body, flow, baseStyle, bodyFont, boldFont, monoFont, allowedDir, diagnostics, ref emitted);

        if (!emitted)
            throw new InvalidDataException("Safe HTML input produced no renderable blocks.");

        return new SimpleHtmlOfdResult(flow.Build(), diagnostics.AsReadOnly());
    }

    private static void RenderChildren(
        HtmlNode container,
        FlowDocument flow,
        ParagraphStyle style,
        int bodyFont,
        int boldFont,
        int monoFont,
        string? allowedDir,
        List<string> diagnostics,
        ref bool emitted)
    {
        foreach (var child in container.Children)
        {
            if (child.IsText)
            {
                var t = NormalizeWhitespace(child.Text);
                if (t.Length > 0)
                {
                    flow.AddParagraph(MarkdownOfdConverter.SanitizeFlowText(t, diagnostics), style);
                    emitted = true;
                }
                continue;
            }
            var tag = child.Tag.ToLowerInvariant();
            var s = ApplyInlineStyle(child, style);
            switch (tag)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                {
                    var lvl = tag[1] - '0';
                    var scale = lvl switch { 1 => 1.85, 2 => 1.5, 3 => 1.28, 4 => 1.12, 5 => 1.0, _ => 0.92 };
                    var hStyle = s with { Font = boldFont, Size = style.Size * scale, Before = Math.Max(s.Before, lvl <= 2 ? 3.5 : 2.0), After = Math.Max(s.After, 1.8), KeepTogether = true, Color = s.Color ?? new Rgba(18, 34, 58) };
                    EmitInlineBlock(child, flow, hStyle, bodyFont, boldFont, monoFont, diagnostics, ref emitted);
                    break;
                }
                case "p":
                    EmitInlineBlock(child, flow, s, bodyFont, boldFont, monoFont, diagnostics, ref emitted);
                    break;
                case "div" or "section" or "article" or "header" or "footer" or "main":
                    RenderChildren(child, flow, s, bodyFont, boldFont, monoFont, allowedDir, diagnostics, ref emitted);
                    break;
                case "hr":
                    flow.AddHorizontalRule(thicknessMm: 0.3, beforeMm: 2.2, afterMm: 2.2);
                    emitted = true;
                    break;
                case "br":
                    flow.AddParagraph(" ", style with { Before = 0, After = 0 });
                    emitted = true;
                    break;
                case "blockquote":
                {
                    var txt = MarkdownOfdConverter.SanitizeFlowText(NormalizeWhitespace(CollectText(child)), diagnostics);
                    if (txt.Length > 0)
                    {
                        var bg = TryParseCssColor(child, "background-color") ?? new Rgba(244, 246, 250);
                        flow.AddBoxedParagraph(txt, s with { KeepTogether = true, Color = s.Color ?? new Rgba(70, 78, 92) }, new FlowParagraphBox(
                            Padding: new FlowPadding(2, 3, 2, 3.2),
                            BorderWidth: 0.3,
                            Background: bg,
                            BorderColor: new Rgba(96, 128, 178)) { BorderRadius = 1.0 });
                        emitted = true;
                    }
                    break;
                }
                case "pre":
                {
                    var txt = MarkdownOfdConverter.SanitizeFlowText(CollectText(child, preserveWhitespace: true).Trim('\n'), diagnostics);
                    if (txt.Length == 0) txt = " ";
                    flow.AddBoxedParagraph(txt, s with { Font = monoFont, Size = Math.Max(2.2, style.Size * 0.88), KeepTogether = true }, new FlowParagraphBox(
                        Padding: new FlowPadding(2.2, 2.8, 2.2, 2.8),
                        BorderWidth: 0.25,
                        Background: new Rgba(246, 247, 249),
                        BorderColor: new Rgba(210, 214, 222)) { BorderRadius = 1.2 });
                    emitted = true;
                    break;
                }
                case "ul":
                case "ol":
                {
                    var idx = 1;
                    foreach (var li in child.Children.Where(c => c.Tag.Equals("li", StringComparison.OrdinalIgnoreCase)))
                    {
                        var prefix = tag == "ol" ? $"{idx++}. " : "- ";
                        var liStyle = s with { LeftIndent = s.LeftIndent + 5, Before = 0.4, After = 0.9 };
                        EmitInlineBlock(li, flow, liStyle, bodyFont, boldFont, monoFont, diagnostics, ref emitted, prefix);
                    }
                    break;
                }
                case "table":
                    RenderTable(child, flow, s, bodyFont, boldFont, diagnostics, ref emitted);
                    break;
                case "img":
                {
                    if (child.Attrs.TryGetValue("src", out var src) &&
                        MarkdownOfdConverter.TryLoadLocalImage(src, allowedDir, diagnostics, out var bytes))
                    {
                        flow.AddImage(bytes, after: 2.0);
                        emitted = true;
                    }
                    break;
                }
                case "head" or "title" or "meta" or "link":
                    break;
                default:
                    if (child.Children.Count > 0)
                        RenderChildren(child, flow, s, bodyFont, boldFont, monoFont, allowedDir, diagnostics, ref emitted);
                    break;
            }
        }
    }

    private static void RenderTable(
        HtmlNode table,
        FlowDocument flow,
        ParagraphStyle style,
        int bodyFont,
        int boldFont,
        List<string> diagnostics,
        ref bool emitted)
    {
        var rowNodes = new List<HtmlNode>();
        var headerRowCount = 0;
        foreach (var child in table.Children)
        {
            var t = child.Tag.ToLowerInvariant();
            if (t == "thead")
            {
                foreach (var tr in child.Children.Where(c => c.Tag.Equals("tr", StringComparison.OrdinalIgnoreCase)))
                {
                    rowNodes.Add(tr);
                    headerRowCount++;
                }
            }
            else if (t is "tbody" or "tfoot")
            {
                rowNodes.AddRange(child.Children.Where(c => c.Tag.Equals("tr", StringComparison.OrdinalIgnoreCase)));
            }
            else if (t == "tr")
            {
                rowNodes.Add(child);
            }
        }
        if (rowNodes.Count == 0) return;
        var parsedRows = new List<List<(string Text, bool IsHeader)>>();
        var maxCols = 1;
        foreach (var tr in rowNodes)
        {
            var cells = tr.Children
                .Where(c => c.Tag.Equals("td", StringComparison.OrdinalIgnoreCase) || c.Tag.Equals("th", StringComparison.OrdinalIgnoreCase))
                .Select(c => (MarkdownOfdConverter.SanitizeFlowText(NormalizeWhitespace(CollectText(c)), diagnostics), c.Tag.Equals("th", StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (cells.Count == 0) continue;
            if (cells.Count > 16) { diagnostics.Add("HTML table truncated to 16 columns."); cells = cells.Take(16).ToList(); }
            maxCols = Math.Max(maxCols, cells.Count);
            parsedRows.Add(cells);
        }
        if (parsedRows.Count == 0) return;
        if (headerRowCount == 0 && parsedRows[0].All(c => c.IsHeader)) headerRowCount = 1;

        var tableRows = parsedRows.Select(r =>
        {
            var list = new List<FlowTableCell>(maxCols);
            for (var c = 0; c < maxCols; c++)
            {
                var (txt, isHdr) = c < r.Count ? r[c] : ("", false);
                var cellStyle = new TableTextStyle(isHdr ? boldFont : bodyFont, Size: Math.Max(2.2, style.Size * 0.9), LineSpacing: 1.25, Color: style.Color);
                list.Add(new FlowTableCell(txt, cellStyle, FlowVerticalAlignment.Center));
            }
            return (IReadOnlyList<FlowTableCell>)list;
        }).ToList();

        var weights = Enumerable.Repeat(1.0, maxCols).ToArray();
        var defaultStyle = new TableTextStyle(bodyFont, Size: Math.Max(2.2, style.Size * 0.9), LineSpacing: 1.25, Color: style.Color);
        flow.AddStyledTableWithHeaders(tableRows, weights, defaultStyle, headerRows: Math.Min(headerRowCount, tableRows.Count), padding: 1.6);
        emitted = true;
    }

    private static void EmitInlineBlock(
        HtmlNode node,
        FlowDocument flow,
        ParagraphStyle style,
        int bodyFont,
        int boldFont,
        int monoFont,
        List<string> diagnostics,
        ref bool emitted,
        string? prefix = null)
    {
        var spans = new List<FlowSpan>();
        if (!string.IsNullOrEmpty(prefix))
            spans.Add(new FlowSpan(MarkdownOfdConverter.SanitizeFlowText(prefix, diagnostics)));
        CollectInlineSpans(node, spans, style, bodyFont, boldFont, monoFont, diagnostics);
        var hasText = spans.Any(s => s.Text.Length > 0);
        if (!hasText) return;
        if (spans.Count == 1 && spans[0].Font == null && spans[0].Size == null && spans[0].Color == null)
            flow.AddParagraph(spans[0].Text, style);
        else
            flow.AddRichParagraph(spans, style);
        emitted = true;
    }

    private static void CollectInlineSpans(
        HtmlNode node,
        List<FlowSpan> spans,
        ParagraphStyle style,
        int bodyFont,
        int boldFont,
        int monoFont,
        List<string> diagnostics)
    {
        foreach (var child in node.Children)
        {
            if (child.IsText)
            {
                var t = NormalizeWhitespace(child.Text, preserveSingleBoundarySpace: true);
                if (t.Length == 0) continue;
                var clean = MarkdownOfdConverter.SanitizeFlowText(t, diagnostics);
                if (clean.Length > 0) spans.Add(new FlowSpan(clean));
                continue;
            }
            var tag = child.Tag.ToLowerInvariant();
            if (tag == "br") { spans.Add(new FlowSpan("\n")); continue; }
            var color = TryParseCssColor(child, "color");
            if (tag is "b" or "strong")
            {
                var txt = MarkdownOfdConverter.SanitizeFlowText(NormalizeWhitespace(CollectText(child)), diagnostics);
                if (txt.Length > 0) spans.Add(new FlowSpan(txt, Font: boldFont, Color: color));
            }
            else if (tag is "code" or "tt")
            {
                var txt = MarkdownOfdConverter.SanitizeFlowText(CollectText(child, preserveWhitespace: true), diagnostics);
                if (txt.Length > 0) spans.Add(new FlowSpan(txt, Font: monoFont, Size: Math.Max(2.0, style.Size * 0.9), Color: color ?? new Rgba(156, 48, 36)));
            }
            else if (tag is "i" or "em")
            {
                var txt = MarkdownOfdConverter.SanitizeFlowText(NormalizeWhitespace(CollectText(child)), diagnostics);
                if (txt.Length > 0) spans.Add(new FlowSpan(txt, Color: color ?? new Rgba(70, 78, 92)));
            }
            else
            {
                if (color is { } c)
                {
                    var txt = MarkdownOfdConverter.SanitizeFlowText(NormalizeWhitespace(CollectText(child)), diagnostics);
                    if (txt.Length > 0) spans.Add(new FlowSpan(txt, Color: c));
                }
                else
                {
                    CollectInlineSpans(child, spans, style, bodyFont, boldFont, monoFont, diagnostics);
                }
            }
        }
    }

    private static ParagraphStyle ApplyInlineStyle(HtmlNode node, ParagraphStyle baseStyle)
    {
        if (!node.Attrs.TryGetValue("style", out var css) || string.IsNullOrWhiteSpace(css))
            return baseStyle;
        var s = baseStyle;
        foreach (var decl in css.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = decl.IndexOf(':');
            if (colon <= 0) continue;
            var prop = decl[..colon].Trim().ToLowerInvariant();
            var val = decl[(colon + 1)..].Trim();
            switch (prop)
            {
                case "color":
                    if (ParseColor(val) is { } fg) s = s with { Color = fg };
                    break;
                case "text-align":
                    s = val.ToLowerInvariant() switch
                    {
                        "center" => s with { Alignment = FlowAlignment.Center },
                        "right" => s with { Alignment = FlowAlignment.Right },
                        "justify" => s with { Alignment = FlowAlignment.Justify },
                        "left" => s with { Alignment = FlowAlignment.Left },
                        _ => s
                    };
                    break;
                case "font-size":
                    if (TryParseLengthMm(val, out var fs) && fs is >= 1 and <= 30) s = s with { Size = fs };
                    break;
                case "margin-top":
                    if (TryParseLengthMm(val, out var mt) && mt is >= 0 and <= 50) s = s with { Before = mt };
                    break;
                case "margin-bottom":
                    if (TryParseLengthMm(val, out var mb) && mb is >= 0 and <= 50) s = s with { After = mb };
                    break;
            }
        }
        return s;
    }

    private static Rgba? TryParseCssColor(HtmlNode node, string propName)
    {
        if (!node.Attrs.TryGetValue("style", out var css)) return null;
        foreach (var decl in css.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = decl.IndexOf(':');
            if (colon <= 0) continue;
            if (decl[..colon].Trim().Equals(propName, StringComparison.OrdinalIgnoreCase))
                return ParseColor(decl[(colon + 1)..].Trim());
        }
        return null;
    }

    private static Rgba? ParseColor(string val)
    {
        if (val.StartsWith('#'))
        {
            var hex = val[1..];
            if (hex.Length == 3 &&
                byte.TryParse($"{hex[0]}{hex[0]}", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r3) &&
                byte.TryParse($"{hex[1]}{hex[1]}", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g3) &&
                byte.TryParse($"{hex[2]}{hex[2]}", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b3))
                return new Rgba(r3, g3, b3);
            if (hex.Length == 6 &&
                byte.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r6) &&
                byte.TryParse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g6) &&
                byte.TryParse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b6))
                return new Rgba(r6, g6, b6);
        }
        return val.ToLowerInvariant() switch
        {
            "black" => new Rgba(0, 0, 0),
            "white" => new Rgba(255, 255, 255),
            "red" => new Rgba(200, 30, 30),
            "green" => new Rgba(25, 135, 65),
            "blue" => new Rgba(25, 85, 190),
            "gray" or "grey" => new Rgba(120, 125, 132),
            _ => null
        };
    }

    private static bool TryParseLengthMm(string val, out double mm)
    {
        mm = 0;
        var v = val.Trim().ToLowerInvariant();
        if (v.EndsWith("mm", StringComparison.Ordinal)) return double.TryParse(v[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out mm);
        if (v.EndsWith("pt", StringComparison.Ordinal) && double.TryParse(v[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var pt)) { mm = pt * 25.4 / 72.0; return true; }
        if (v.EndsWith("px", StringComparison.Ordinal) && double.TryParse(v[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var px)) { mm = px * 25.4 / 96.0; return true; }
        return false;
    }

    private static HtmlNode ParseHtml(string html, int maxNodes, int maxDepth, List<string> diagnostics)
    {
        var root = new HtmlNode { Tag = "#root" };
        var stack = new Stack<HtmlNode>();
        stack.Push(root);
        var nodeCount = 0;
        var pos = 0;

        while (pos < html.Length)
        {
            if (html[pos] == '<')
            {
                if (html.AsSpan(pos).StartsWith("<!--"))
                {
                    var endComment = html.IndexOf("-->", pos + 4, StringComparison.Ordinal);
                    pos = endComment < 0 ? html.Length : endComment + 3;
                    continue;
                }
                if (html.AsSpan(pos).StartsWith("<!") || html.AsSpan(pos).StartsWith("<?"))
                {
                    var endDecl = html.IndexOf('>', pos + 2);
                    pos = endDecl < 0 ? html.Length : endDecl + 1;
                    continue;
                }
                var endTag = html.IndexOf('>', pos + 1);
                if (endTag < 0) break;
                var inner = html[(pos + 1)..endTag].Trim();
                pos = endTag + 1;
                if (inner.Length == 0) continue;

                if (inner.StartsWith('/'))
                {
                    var closeName = inner[1..].Trim().Split(' ', '\t', '\r', '\n')[0];
                    while (stack.Count > 1)
                    {
                        var top = stack.Pop();
                        if (top.Tag.Equals(closeName, StringComparison.OrdinalIgnoreCase)) break;
                    }
                    continue;
                }

                var selfClosing = inner.EndsWith('/');
                if (selfClosing) inner = inner[..^1].TrimEnd();
                var nameEnd = 0;
                while (nameEnd < inner.Length && !char.IsWhiteSpace(inner[nameEnd])) nameEnd++;
                var tagName = inner[..nameEnd];
                if (tagName.Length == 0) continue;

                if (UnsafeRawTags.Contains(tagName))
                {
                    diagnostics.Add($"Stripped unsafe HTML element <{tagName}>.");
                    if (!selfClosing)
                    {
                        var closeToken = $"</{tagName}>";
                        var closePos = html.IndexOf(closeToken, pos, StringComparison.OrdinalIgnoreCase);
                        pos = closePos < 0 ? html.Length : closePos + closeToken.Length;
                    }
                    continue;
                }

                if (++nodeCount > maxNodes) throw new InvalidDataException($"HTML node limit exceeded ({maxNodes}).");
                var node = new HtmlNode { Tag = tagName };
                ParseAttributes(inner[nameEnd..], node.Attrs);
                stack.Peek().Children.Add(node);

                if (!selfClosing && !VoidTags.Contains(tagName))
                {
                    if (stack.Count >= maxDepth) throw new InvalidDataException($"HTML nesting depth limit exceeded ({maxDepth}).");
                    stack.Push(node);
                }
            }
            else
            {
                var nextLt = html.IndexOf('<', pos);
                var rawText = nextLt < 0 ? html[pos..] : html[pos..nextLt];
                pos = nextLt < 0 ? html.Length : nextLt;
                var decoded = WebUtility.HtmlDecode(rawText);
                if (decoded.Length > 0)
                {
                    if (++nodeCount > maxNodes) throw new InvalidDataException($"HTML node limit exceeded ({maxNodes}).");
                    stack.Peek().Children.Add(new HtmlNode { Tag = "#text", Text = decoded });
                }
            }
        }
        return root;
    }

    private static void ParseAttributes(string attrText, Dictionary<string, string> attrs)
    {
        var i = 0;
        while (i < attrText.Length)
        {
            while (i < attrText.Length && char.IsWhiteSpace(attrText[i])) i++;
            if (i >= attrText.Length) break;
            var nameStart = i;
            while (i < attrText.Length && !char.IsWhiteSpace(attrText[i]) && attrText[i] != '=') i++;
            var name = attrText[nameStart..i];
            if (name.Length == 0) { i++; continue; }
            while (i < attrText.Length && char.IsWhiteSpace(attrText[i])) i++;
            var val = "";
            if (i < attrText.Length && attrText[i] == '=')
            {
                i++;
                while (i < attrText.Length && char.IsWhiteSpace(attrText[i])) i++;
                if (i < attrText.Length && attrText[i] is '"' or '\'')
                {
                    var quote = attrText[i++];
                    var valStart = i;
                    while (i < attrText.Length && attrText[i] != quote) i++;
                    val = WebUtility.HtmlDecode(attrText[valStart..i]);
                    if (i < attrText.Length) i++;
                }
                else
                {
                    var valStart = i;
                    while (i < attrText.Length && !char.IsWhiteSpace(attrText[i])) i++;
                    val = WebUtility.HtmlDecode(attrText[valStart..i]);
                }
            }
            if (!name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                attrs[name] = val;
        }
    }

    private static HtmlNode? FindFirst(HtmlNode node, string tag)
    {
        if (node.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)) return node;
        foreach (var c in node.Children)
        {
            var found = FindFirst(c, tag);
            if (found != null) return found;
        }
        return null;
    }

    private static string CollectText(HtmlNode node, bool preserveWhitespace = false)
    {
        var sb = new StringBuilder();
        void Walk(HtmlNode n)
        {
            if (n.IsText) sb.Append(n.Text);
            else if (n.Tag.Equals("br", StringComparison.OrdinalIgnoreCase)) sb.Append('\n');
            else foreach (var c in n.Children) Walk(c);
        }
        Walk(node);
        return preserveWhitespace ? sb.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') : sb.ToString();
    }

    private static string NormalizeWhitespace(string s, bool preserveSingleBoundarySpace = false)
    {
        var sb = new StringBuilder(s.Length);
        var prevSpace = !preserveSingleBoundarySpace;
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace) { sb.Append(' '); prevSpace = true; }
            }
            else
            {
                sb.Append(ch);
                prevSpace = false;
            }
        }
        return preserveSingleBoundarySpace ? sb.ToString() : sb.ToString().Trim();
    }
}
