using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Net;
using Ofdrw.Reader;

internal static class M05LayoutAndMarkupTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M05: Paragraph LeftIndent/RightIndent, rounded box border/fill, and multi-row header RowSpan", ParagraphIndentRoundedBoxAndHeaderRowSpan),
        ("M05: Multi-column flow and left/right float text wrapping with ClearFloats", MultiColumnAndFloatWrapping),
        ("M05: Two-pass deferred anchor backfill resolves dynamic TOC page numbers and total pages", TwoPassDeferredTocBackfill),
        ("M05: Markdown -> OFD renders headings, spans, lists, quote, code, table, local image, and blocks external URL/traversal", MarkdownToOfdAndSecurityGuards),
        ("M05: Safe HTML -> OFD renders subset tags, inline styles, tables, data URI image, and strips scripts/external URLs", SafeHtmlToOfdAndSecurityGuards)
    ];

    static readonly XNamespace Ofd = OfdXml.Namespace;
    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }

    static byte[] AsciiHanFont()
    {
        const int glyphCount = 97; // 0=.notdef, 1..95=ASCII 0x20..0x7E, 96=U+4E2D
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var head = new byte[54]; Put32(head, 0, 0x00010000); Put32(head, 12, 0x5f0f3cf5); Put16(head, 18, 1000); Put16(head, 40, 500); Put16(head, 42, 700); Put16(head, 50, 1);
        tables["head"] = head;
        var hhea = new byte[36]; Put32(hhea, 0, 0x00010000); Put16(hhea, 4, 800); Put16(hhea, 6, unchecked((ushort)-200)); Put16(hhea, 8, 200); Put16(hhea, 10, 1000); Put16(hhea, 34, glyphCount);
        tables["hhea"] = hhea;
        var maxp = new byte[32]; Put32(maxp, 0, 0x00010000); Put16(maxp, 4, glyphCount); Put16(maxp, 6, 4); Put16(maxp, 8, 1); Put16(maxp, 14, 1);
        tables["maxp"] = maxp;
        var hmtx = new byte[glyphCount * 4];
        for (var g = 0; g < glyphCount; g++) Put16(hmtx, g * 4, g == 96 ? 950 : 520);
        tables["hmtx"] = hmtx;
        var os2 = new byte[78]; Put16(os2, 2, 500); Put16(os2, 4, 400); Put16(os2, 6, 5); Put16(os2, 8, 0); Put16(os2, 64, 32); Put16(os2, 66, 65535); Put16(os2, 68, 800); Put16(os2, 70, unchecked((ushort)-200)); Put16(os2, 74, 800); Put16(os2, 76, 200);
        tables["OS/2"] = os2;
        var glyphs = new byte[36 * glyphCount]; var loca = new byte[(glyphCount + 1) * 4];
        for (var g = 0; g < glyphCount; g++)
        {
            var at = g * 36; Put16(glyphs, at, 1); Put16(glyphs, at + 6, 450); Put16(glyphs, at + 8, 700); Put16(glyphs, at + 10, 3);
            for (var i = 0; i < 4; i++) glyphs[at + 14 + i] = 1;
            Put16(glyphs, at + 20, 450); Put16(glyphs, at + 24, unchecked((ushort)-450)); Put16(glyphs, at + 30, 700);
            Put32(loca, g * 4, (uint)at);
        }
        Put32(loca, glyphCount * 4, (uint)glyphs.Length); tables["glyf"] = glyphs; tables["loca"] = loca;
        var post = new byte[32]; Put32(post, 0, 0x00030000); tables["post"] = post;
        var nameStr = Encoding.BigEndianUnicode.GetBytes("M05Test");
        var names = new[] { (Id: 1, B: nameStr), (Id: 2, B: Encoding.BigEndianUnicode.GetBytes("Regular")), (Id: 4, B: nameStr), (Id: 6, B: nameStr) };
        var nameTable = new byte[6 + names.Length * 12 + names.Sum(n => n.B.Length)];
        Put16(nameTable, 2, names.Length); Put16(nameTable, 4, 6 + names.Length * 12);
        var no = 0;
        for (var i = 0; i < names.Length; i++)
        {
            var at = 6 + i * 12; Put16(nameTable, at, 3); Put16(nameTable, at + 2, 1); Put16(nameTable, at + 4, 0x409);
            Put16(nameTable, at + 6, names[i].Id); Put16(nameTable, at + 8, names[i].B.Length); Put16(nameTable, at + 10, no);
            names[i].B.CopyTo(nameTable, 6 + names.Length * 12 + no); no += names[i].B.Length;
        }
        tables["name"] = nameTable;
        var twelve = new byte[4 + 4 + 4 + 4 + 12 * 2];
        Put16(twelve, 0, 12); Put32(twelve, 4, (uint)twelve.Length); Put32(twelve, 12, 2);
        Put32(twelve, 16, 0x20); Put32(twelve, 20, 0x7E); Put32(twelve, 24, 1);
        Put32(twelve, 28, 0x4E2D); Put32(twelve, 32, 0x4E2D); Put32(twelve, 36, 96);
        var cmap = new byte[12 + twelve.Length];
        Put16(cmap, 2, 1); Put16(cmap, 4, 3); Put16(cmap, 6, 10); Put32(cmap, 8, 12);
        twelve.CopyTo(cmap, 12);
        tables["cmap"] = cmap;

        var font = new byte[12 + tables.Count * 16 + tables.Values.Sum(b => (b.Length + 3) & ~3)];
        Put32(font, 0, 0x00010000); Put16(font, 4, tables.Count);
        var pwr = 1; var exp = 0; while (pwr * 2 <= tables.Count) { pwr *= 2; exp++; }
        Put16(font, 6, pwr * 16); Put16(font, 8, exp); Put16(font, 10, tables.Count * 16 - pwr * 16);
        var dataAt = 12 + tables.Count * 16; var recAt = 12;
        foreach (var (tag, data) in tables)
        {
            Encoding.ASCII.GetBytes(tag).CopyTo(font, recAt); Put32(font, recAt + 4, Checksum(data)); Put32(font, recAt + 8, (uint)dataAt); Put32(font, recAt + 12, (uint)data.Length);
            data.CopyTo(font, dataAt); dataAt += (data.Length + 3) & ~3; recAt += 16;
        }
        var headAt = 12 + tables.Keys.ToList().IndexOf("head") * 16;
        var headOff = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(headAt + 8));
        Put32(font, headOff + 8, unchecked(0xb1b0afbau - Checksum(font)));
        return font;
    }

    static void Put16(byte[] b, int o, int v) => BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(o), unchecked((ushort)v));
    static void Put32(byte[] b, int o, uint v) => BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(o), v);
    static uint Checksum(byte[] b)
    {
        uint s = 0;
        for (var i = 0; i < b.Length; i += 4)
        {
            uint w = 0;
            for (var j = 0; j < 4; j++) w = (w << 8) | (i + j < b.Length ? b[i + j] : 0u);
            s = unchecked(s + w);
        }
        return s;
    }

    static byte[] TinyPng(int w = 24, int h = 24, byte r = 40, byte g = 110, byte b = 200)
    {
        var rgba = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++) { rgba[i * 4] = r; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = b; rgba[i * 4 + 3] = 255; }
        return Ofdrw.Writer.PngEncoder.EncodeRgba(w, h, rgba);
    }

    static byte[] ToBytes(FlowResult fr)
    {
        using var ms = new MemoryStream();
        fr.Package.Write(ms);
        return ms.ToArray();
    }

    static void ParagraphIndentRoundedBoxAndHeaderRowSpan()
    {
        var font = AsciiHanFont();
        var flow = new FlowDocument(new FlowPage(210, 297, 20, 20, 20, 20));
        var fi = flow.AddFont("F", font);

        var indented = new ParagraphStyle(fi, Size: 4.0, LineSpacing: 1.3, After: 2) { LeftIndent = 10, RightIndent = 15 };
        flow.AddParagraph("Indented paragraph text wrapping inside narrowed left and right margins.", indented);

        var boxStyle = new ParagraphStyle(fi, Size: 4.0, LineSpacing: 1.3, After: 3, KeepTogether: true);
        flow.AddBoxedParagraph("Rounded card content", boxStyle, new FlowParagraphBox(
            Padding: new FlowPadding(3, 4, 3, 4),
            BorderWidth: 0.4,
            Background: new Rgba(235, 244, 255),
            BorderColor: new Rgba(50, 100, 180)) { BorderRadius = 2.5 });

        var headerStyle = new TableTextStyle(fi, Size: 3.5, LineSpacing: 1.2, Alignment: FlowAlignment.Center);
        var rows = new List<IReadOnlyList<FlowTableCell>>
        {
            new[] { new FlowTableCell("Group", headerStyle) { RowSpan = 2 }, new FlowTableCell("Details", headerStyle) { ColumnSpan = 2 } },
            new[] { new FlowTableCell("Item", headerStyle), new FlowTableCell("Qty", headerStyle) }
        };
        for (var i = 0; i < 40; i++)
            rows.Add([new FlowTableCell($"G{i}"), new FlowTableCell($"Row {i}"), new FlowTableCell($"{i + 1}")]);
        flow.AddStyledTableWithHeaders(rows, [1, 2, 1], headerStyle, headerRows: 2, padding: 1.8);

        var result = flow.Build();
        Yes(result.PageCount >= 2, $"Expected multi-page table with repeated 2-row RowSpan header, got {result.PageCount}");
        Yes(Math.Abs(result.Lines[0].X - 30.0) < 0.05, $"Expected LeftIndent=10 -> X=30mm, got {result.Lines[0].X}");

        var bytes = ToBytes(result);
        using (var reader = OfdReader.Open(new MemoryStream(bytes, writable: false)))
        {
            var xml = reader.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml").ToString();
            Yes(xml.Contains(" B ", StringComparison.Ordinal), "Expected cubic Bezier rounded-rect path commands.");
        }
        Yes(OfdToolkit.ReadText(bytes).Contains("Rounded card content", StringComparison.Ordinal), "Missing boxed text.");
    }

    static void MultiColumnAndFloatWrapping()
    {
        var font = AsciiHanFont();
        var flow = new FlowDocument(new FlowPage(210, 120, 15, 15, 15, 15));
        var fi = flow.AddFont("F", font);
        var st = new ParagraphStyle(fi, Size: 3.5, LineSpacing: 1.25, After: 1.5);

        // Two-column flow
        flow.SetColumns(2, columnGapMm: 8);
        for (var i = 0; i < 14; i++) flow.AddParagraph($"Column paragraph line {i} testing wrap.", st);
        flow.AddColumnBreak();
        flow.AddParagraph("After column break.", st);

        // Switch back to single column + left & right floats
        flow.AddPageBreak();
        flow.SetColumns(1);
        flow.AddFloatingImage(TinyPng(40, 30), FlowFloatSide.Left, widthMm: 30, gapMm: 4);
        flow.AddParagraph(string.Concat(Enumerable.Repeat("Word ", 35)), st);
        flow.ClearFloats();
        flow.AddFloatingBox("Right Float", st with { KeepTogether = true }, new FlowParagraphBox(Width: 30, Padding: new FlowPadding(2, 2, 2, 2), BorderWidth: 0.3, Background: new Rgba(245, 240, 220), BorderColor: new Rgba(160, 120, 40)), FlowFloatSide.Right, gapMm: 4);
        flow.AddParagraph("Text flowing beside the right floating callout box.", st);
        flow.ClearFloats();

        var result = flow.Build();
        Yes(result.Floats is { Count: 2 }, $"Expected 2 floats, got {result.Floats?.Count}");
        var col1Lines = result.Lines.Where(l => l.Page == 1 && l.X < 90).ToList();
        var col2Lines = result.Lines.Where(l => l.Page == 1 && l.X > 100).ToList();
        Yes(col1Lines.Count > 0 && col2Lines.Count > 0, "Expected text in both column 1 and column 2 on page 1.");
        var wrappedBesideLeft = result.Lines.First(l => l.Page == 2 && l.Text.Contains("Word", StringComparison.Ordinal));
        Yes(wrappedBesideLeft.X >= 15 + 30 + 4 - 0.1, $"Expected float wrap X >= 49, got {wrappedBesideLeft.X}");
    }

    static void TwoPassDeferredTocBackfill()
    {
        var font = AsciiHanFont();
        var flow = new FlowDocument(new FlowPage(210, 297, 20, 20, 20, 20));
        var fi = flow.AddFont("F", font);
        var st = new ParagraphStyle(fi, Size: 4.0, LineSpacing: 1.3, After: 2);

        flow.AddParagraph("Table of Contents", st with { Size = 6.0 });
        flow.AddDeferredParagraph((anchors, total) =>
            $"Ch1 p{anchors["ch1"]} Ch2 p{anchors["ch2"]} Total {total}", st, reservedLines: 1);

        flow.AddPageBreak();
        flow.AddAnchor("ch1");
        flow.AddParagraph("Chapter 1 body", st);

        flow.AddPageBreak();
        flow.AddAnchor("ch2");
        flow.AddParagraph("Chapter 2 body", st);

        var result = flow.Build();
        Eq(3, result.PageCount);
        Yes(result.Anchors is { Count: 2 }, "Expected 2 anchor traces.");
        var bytes = ToBytes(result);
        var p1Text = OfdToolkit.ReadPageTexts(bytes, includeTemplates: true)[0];
        Yes(p1Text.Contains("Ch1 p2 Ch2 p3 Total 3", StringComparison.Ordinal), $"Unexpected TOC backfill text: {p1Text}");
    }

    static void MarkdownToOfdAndSecurityGuards()
    {
        var font = AsciiHanFont();
        var tmpDir = Path.Combine(Path.GetTempPath(), "ofdrw-m05-md-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            var imgPath = Path.Combine(tmpDir, "ok.png");
            File.WriteAllBytes(imgPath, TinyPng(20, 20));

            var md = """
                # Report Title
                Intro with **bold**, *em*, and `code`.

                - Alpha
                - Beta

                1. First
                2. Second

                > Quoted note line

                ```
                var x = 42;
                ```

                | ColA | ColB |
                | --- | --- |
                | Val1 | Val2 |

                ---

                ![ok](ok.png)
                ![evil](../secret.png)
                ![remote](https://example.com/pixel.png)
                """;

            var res = MarkdownOfdConverter.Convert(md, font, new MarkdownOfdOptions(AllowedImageDirectory: tmpDir));
            Yes(res.Diagnostics.Any(d => d.Contains("traversal", StringComparison.OrdinalIgnoreCase)), "Expected path traversal block diagnostic.");
            Yes(res.Diagnostics.Any(d => d.Contains("external image URL", StringComparison.OrdinalIgnoreCase)), "Expected external URL block diagnostic.");

            var bytes = OfdToolkit.FromMarkdownToBytes(md, font, new MarkdownOfdOptions(AllowedImageDirectory: tmpDir), title: "MD Test");
            var txt = OfdToolkit.ReadText(bytes);
            Yes(txt.Contains("Report Title", StringComparison.Ordinal), "Missing heading.");
            Yes(txt.Contains("Val1", StringComparison.Ordinal), "Missing table cell.");
            Yes(txt.Contains("var x = 42;", StringComparison.Ordinal), "Missing code block.");
            var pngs = OfdToolkit.ToPngPages(bytes, new OfdImageOptions(Dpi: 72));
            Yes(pngs.Count >= 1 && pngs[0].Bytes.Length > 100, "Expected PNG render of Markdown OFD.");
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, recursive: true);
        }
    }

    static void SafeHtmlToOfdAndSecurityGuards()
    {
        var font = AsciiHanFont();
        var dataUri = "data:image/png;base64," + Convert.ToBase64String(TinyPng(16, 16, 20, 160, 80));
        var html = $$"""
            <html>
              <head><style>body{color:red}</style><script>alert(1)</script></head>
              <body>
                <h1 style="color:#114488;text-align:center">HTML Title</h1>
                <p>Hello <b>strong</b> and <i>italic</i> and <code>inline()</code>.</p>
                <iframe src="https://evil.example"></iframe>
                <ul><li>One</li><li>Two</li></ul>
                <blockquote>Callout text</blockquote>
                <table><thead><tr><th>Name</th><th>Score</th></tr></thead><tbody><tr><td>Alice</td><td>98</td></tr></tbody></table>
                <img src="{{dataUri}}" />
                <img src="https://example.com/tracker.png" />
              </body>
            </html>
            """;

        var res = SimpleHtmlOfdConverter.Convert(html, font);
        Yes(res.Diagnostics.Any(d => d.Contains("<script>", StringComparison.OrdinalIgnoreCase)), "Expected script strip diagnostic.");
        Yes(res.Diagnostics.Any(d => d.Contains("<iframe>", StringComparison.OrdinalIgnoreCase)), "Expected iframe strip diagnostic.");
        Yes(res.Diagnostics.Any(d => d.Contains("external image URL", StringComparison.OrdinalIgnoreCase)), "Expected external URL block diagnostic.");

        var bytes = OfdToolkit.FromHtmlToBytes(html, font, title: "HTML Test");
        var txt = OfdToolkit.ReadText(bytes);
        Yes(!txt.Contains("alert(1)", StringComparison.Ordinal), "Script body leaked into OFD text.");
        Yes(txt.Contains("HTML Title", StringComparison.Ordinal), "Missing h1.");
        Yes(txt.Contains("Alice", StringComparison.Ordinal), "Missing table data.");
        Yes(txt.Contains("Callout text", StringComparison.Ordinal), "Missing blockquote.");
        var pdf = OfdToolkit.ToPdfBytes(bytes);
        Yes(pdf.Length > 200, "Expected non-empty PDF export from HTML OFD.");
    }
}
