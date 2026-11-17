using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class KeywordPositionsTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("KeywordsExtractor computes exact world Box coordinates across multiple pages and DeltaX runs", ExactBoxesAcrossPages),
        ("KeywordsExtractor handles embedded SFNT fonts, CTM transforms, multi-keywords & page filters", EmbeddedFontCtmAndMultiKeyword),
        ("KeywordsExtractor template inclusion flag includes/excludes template text cleanly", TemplateInclusionToggle),
        ("KeywordsExtractor rejects empty/surrogate/too-many keywords, bad pages & tight budgets", Refusals)
    ];

    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Near(double expected, double actual, double tol = 0.05)
    {
        if (Math.Abs(expected - actual) > tol)
            throw new Exception($"Expected ~{expected} (±{tol}); actual {actual}");
    }
    static void Refuse(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is ArgumentException or ArgumentOutOfRangeException or InvalidDataException or NotSupportedException) { return; }
        throw new Exception("Expected bounded keyword position refusal.");
    }

    private static void ExactBoxesAcrossPages()
    {
        var b = new FixedDocumentBuilder(new DocumentInfo("kw-pos-309", Title: "关键词坐标"));
        var f = b.AddFont("Noto Sans CJK SC");
        b.AddPage().AddText("中文表单测试项目", new Box(20, 30, 120, 12), f, 5, y: 5, advances: [5, 5, 5, 5, 5, 5, 5]);
        b.AddPage().AddText("项目说明表格测试", new Box(15, 50, 120, 12), f, 6, y: 6, advances: [6, 6, 6, 6, 6, 6, 6]);

        using var ms = new MemoryStream();
        b.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));

        var hits = KeywordsExtractor.GetKeyWordPositionList(reader, "测试");
        Yes(hits.Count == 2, $"Expected 2 hits across 2 pages, got {hits.Count}.");

        // Page 1: "测试" starts at index 4 (offset 4 * 5 = 20mm from box X=20 -> X=40), width = 2 * 5 = 10mm
        var h1 = hits[0];
        Yes(h1.PageNumber == 1, "Hit 1 page");
        Near(40.0, h1.Box.X);
        Near(10.0, h1.Box.Width);
        Yes(h1.Box.Y >= 30.0 && h1.Box.Y + h1.Box.Height <= 42.0, "Hit 1 Y inside boundary");

        // Page 2: "测试" starts at index 6 (offset 6 * 6 = 36mm from box X=15 -> X=51), width = 2 * 6 = 12mm
        var h2 = hits[1];
        Yes(h2.PageNumber == 2, "Hit 2 page");
        Near(51.0, h2.Box.X);
        Near(12.0, h2.Box.Width);
        Yes(h2.Box.Y >= 50.0 && h2.Box.Y + h2.Box.Height <= 62.0, "Hit 2 Y inside boundary");
    }

    private static void EmbeddedFontCtmAndMultiKeyword()
    {
        var b = new FixedDocumentBuilder(new DocumentInfo("kw-pos-embed"));
        var font = b.AddEmbeddedFont("CallerFont", Font());
        var p1 = b.AddPage();
        p1.AddText("中文表单", new Box(10, 20, 80, 12), font, 5, y: 5, advances: [5, 5, 5]);
        p1.AddText("项目", new Box(10, 40, 40, 12), font, 5, y: 5, advances: [5],
            style: new GraphicStyle(Transform: new AffineMatrix(1, 0, 0, 1, 15, 5)));
        b.AddPage().AddText("表单说明", new Box(12, 18, 80, 12), font, 5, y: 5, advances: [5, 5, 5]);

        using var ms = new MemoryStream();
        b.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));

        var multi = KeywordsExtractor.GetKeyWordPositionList(reader, ["表单", "项目"]);
        Yes(multi.Count == 3, $"Expected 3 hits, got {multi.Count}.");

        // Transformed object: box(10,40) + CTM translate(15,5) -> X >= 25, Y >= 45
        var shifted = multi.Single(m => m.Keyword == "项目");
        Yes(shifted.PageNumber == 1, "Transformed hit page");
        Near(25.0, shifted.Box.X);
        Yes(shifted.Box.Width > 5.0 && shifted.Box.Width <= 12.0, $"Unexpected embedded-font width {shifted.Box.Width}.");
        Yes(shifted.Box.Y >= 45.0, "Transformed Y missing CTM dy");

        // Page filter [2] only
        var p2Only = KeywordsExtractor.GetKeyWordPositionList(reader, ["表单", "项目"], pageNumbers: [2]);
        Yes(p2Only.Count == 1 && p2Only[0].PageNumber == 2 && p2Only[0].Keyword == "表单", "Page filter failed.");
    }

    private static void TemplateInclusionToggle()
    {
        var b = new FixedDocumentBuilder(new DocumentInfo("kw-tpl"));
        var f = b.AddFont("Noto Sans CJK SC");
        var tpl = b.AddTemplate("Header");
        tpl.AddText("表头", new Box(10, 5, 40, 10), f, 4, y: 4, advances: [4]);
        b.AddPage().UseTemplate(tpl.Id, LayerType.Background)
            .AddText("正文中文", new Box(10, 25, 40, 10), f, 4, y: 4, advances: [4, 4, 4]);

        using var ms = new MemoryStream();
        b.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));

        var bodyOnly = KeywordsExtractor.GetKeyWordPositionList(reader, "表头", includeTemplatesAndComposites: false);
        Yes(bodyOnly.Count == 0, "Template text should be excluded by default.");

        var withTpl = KeywordsExtractor.GetKeyWordPositionList(reader, "表头", includeTemplatesAndComposites: true);
        Yes(withTpl.Count == 1 && withTpl[0].PageNumber == 1 && Math.Abs(withTpl[0].Box.X - 10.0) < 0.05, "Template text should be found when enabled.");
    }

    private static void Refusals()
    {
        var b = new FixedDocumentBuilder(new DocumentInfo("kw-refuse"));
        var f = b.AddFont("Noto Sans CJK SC");
        b.AddPage().AddText("中文测试中文测试", new Box(10, 10, 100, 10), f, 5, y: 5, advances: [5, 5, 5, 5, 5, 5, 5]);
        using var ms = new MemoryStream();
        b.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));

        Refuse(() => KeywordsExtractor.GetKeyWordPositionList(reader, Array.Empty<string>()));
        Refuse(() => KeywordsExtractor.GetKeyWordPositionList(reader, ""));
        Refuse(() => KeywordsExtractor.GetKeyWordPositionList(reader, "\uD800"));
        Refuse(() => KeywordsExtractor.GetKeyWordPositionList(reader, Enumerable.Range(0, 17).Select(i => $"K{i}").ToArray()));
        Refuse(() => KeywordsExtractor.GetKeyWordPositionList(reader, "测试", pageNumbers: [2]));
        Refuse(() => KeywordsExtractor.GetKeyWordPositionList(reader, "测试", limits: new KeywordPositionLimits(MaxMatches: 1)));
    }
}
