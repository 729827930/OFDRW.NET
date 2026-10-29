using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class FiftySeventhTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        ("source keywords use ordinal nonoverlap and original Unicode scalar indices", Repeated),
        ("source keyword matching precedes regional filtering and never joins omitted or separate codes", Regions),
        ("source keyword baselines retain anchors transforms and source text beyond the page", Geometry),
        ("source keyword failures charge bounded work matches snapshots and reader query budgets", Budgets),
        ("source keyword records are immutable and reader query state is isolated", Isolation),
        ("real Chinese two font template vector search survives PDF native edits and merge", Workflow)
    ];
    private static OfdReader Open(OfdPackageBuilder p)
    { using var m = new MemoryStream(); p.Write(m); m.Position = 0; return OfdReader.Open(m); }
    private static OfdPackageBuilder Raw(TextCode[] codes, AffineMatrix? matrix = null)
    {
        var d = new FixedDocumentBuilder(new("search57"), new(0, 0, 100, 100));
        var f = d.AddFont("Source metadata never resolves this font");
        d.AddPage().AddText("A", new(10, 20, 80, 70), f, 3, x: 1, y: 2);
        using var r = Open(d.BuildPackage()); var b = new OfdPackageBuilder();
        foreach (var name in r.Parts)
        {
            if (name != r.GetPagePath(1)) { b.AddPart(name, r.ReadPart(name)); continue; }
            var xml = r.ReadXmlPart(name); var old = r.GetPage(1).TextObjects.Single();
            var model = old with { Codes = Array.AsReadOnly(codes), Style = new(Transform: matrix) };
            xml.Descendants(OfdXml.Namespace + "TextObject").Single().ReplaceWith(
                OfdPage.Create(new(1), [model]).ToXml().Descendants(OfdXml.Namespace + "TextObject").Single());
            b.AddXml(name, xml);
        }
        return b;
    }
    private static Box All => new(-1000, -1000, 2000, 2000);
    private static void Repeated()
    {
        using var r = Open(Raw([new("aaa中aaa𠀀aaa", 1, 2, "1")]));
        Eq(true, r.FindSourceTextInRegion(1, All, "aa").Select(m => m.Utf16Start).SequenceEqual([0, 4, 9]));
        var supplementary = r.FindSourceTextInRegion(1, All, "𠀀").Single();
        Eq(7, supplementary.Utf16Start); Eq(2, supplementary.Utf16Length);
        Eq(1, supplementary.Characters.Count); Eq(new Point(18, 22), supplementary.Characters[0].Baseline);
        Eq(0, r.FindSourceTextInRegion(1, All, "AA").Count);
        using var spaces = Open(Raw([new("   ", 1, 2), new("A A", 1, 3, "1")]));
        Eq(1, spaces.FindSourceTextInRegion(1, All, " ").Count);
        foreach (var whitespace in new[] { "\u00a0", "\u2003", "\u3000" })
        {
            using var unicodeSpace = Open(Raw([new(whitespace, 1, 2)]));
            Eq(1, unicodeSpace.FindSourceTextInRegion(1, All, whitespace).Count);
        }
        foreach (var word in new[] { "", new string('A', 257), "\ud800", "\udc00", "A\ud800B" })
            Throws(() => r.FindSourceTextInRegion(1, All, word));
    }
    private static void Regions()
    {
        using var a = Open(Raw([new("aaaaa", 1, 2, "1")]));
        Eq(0, a.FindSourceTextInRegion(1, new(12, 20, 20, 10), "aaa").Count);
        Eq(1, a.FindSourceTextInRegion(1, new(11, 22, 3, 1), "aaa").Count);
        Eq(0, a.FindSourceTextInRegion(1, new(11, 22, 2, 1), "aaa").Count);
        using var gaps = Open(Raw([new("ABAB", 1, 2, "20 -20 20")]));
        Eq("AA", gaps.GetPageTextInRegion(1, new(10, 20, 5, 5)).Single().Text);
        Eq(0, gaps.FindSourceTextInRegion(1, new(10, 20, 5, 5), "AA").Count);
        Eq(0, gaps.FindSourceTextInRegion(1, new(10, 20, 5, 5), "AB").Count);
        using var codes = Open(Raw([new("A", 1, 2), new("B", 2, 2)]));
        Eq(0, codes.FindSourceTextInRegion(1, All, "AB").Count);
    }
    private static void Geometry()
    {
        using var r = Open(Raw([new("中𠀀中", 1, 2, "5", "2"), new("", 200, null), new("中", null, 3)], new(2, 1, 3, 4, 7, 11)));
        var hit = r.FindSourceTextInRegion(1, All, "𠀀").Single(); Eq(1, hit.Utf16Start);
        Eq(new Point(41, 53), hit.Characters[0].Baseline);
        var outside = r.FindSourceTextInRegion(1, new(425, 243, 2, 2), "中").Single();
        Eq(2, outside.CodeIndex); Eq(new Point(426, 243), outside.Characters[0].Baseline);
    }
    private static void Budgets()
    {
        foreach (var limit in new[] { new SourceTextSearchLimits(MaxMatches: 1), new(MaxWork: 1), new(MaxOutputReservationBytes: 1) })
        {
            using var r = Open(Raw([new("AAAA", 1, 2, "1")]));
            Throws(() => r.FindSourceTextInRegion(1, All, "A", limits: limit));
            Eq(true, r.SourceTextSearchUsage.Work <= limit.MaxWork);
            Eq(true, r.SourceTextSearchUsage.ReservedOutputBytes <= limit.MaxOutputReservationBytes);
        }
        using var selected = Open(Raw([new("AAAA", 1, 2, "1")]));
        Throws(() => selected.FindSourceTextInRegion(1, new(11, 22, 1, 1), "A", regionLimits: new(MaxSelectedScalars: 1)));
        Eq(1L, selected.TextRegionUsage.SelectedScalars); Eq(0L, selected.SourceTextSearchUsage.Matches);
        using var repeated = Open(Raw([new("A", 1, 2)]));
        for (var i = 0; i < 256; i++) Eq(0, repeated.FindSourceTextInRegion(1, All, "Z").Count);
        Throws(() => repeated.FindSourceTextInRegion(1, All, "Z")); Eq(256L, repeated.SourceTextSearchUsage.Queries);
    }
    private static void Isolation()
    {
        using var first = Open(Raw([new("ABAB", 1, 2, "1")]));
        var matches = first.FindSourceTextInRegion(1, All, "AB"); Eq(2, matches.Count);
        Throws(() => ((IList<SourceTextMatch>)matches)[0] = matches[1]);
        Throws(() => ((IList<TextRegionCharacter>)matches[0].Characters)[0] = matches[1].Characters[0]);
        using var second = Open(Raw([new("AB", 1, 2, "1")])); Eq(0L, second.SourceTextSearchUsage.Queries);
        Eq(new Point(11, 22), matches[0].Characters[0].Baseline);
    }
    private static void Workflow()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
        var other = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf"));
        var d = new FixedDocumentBuilder(new("source-search57", Title: "中文源文字检索", CreationDate: new(2026, 10, 29)), new(0, 0, 100, 80));
        var f = d.AddEmbeddedFont("Owned OFL layout", bytes); var f2 = d.AddEmbeddedFont("Owned OFL draw", other);
        var t = d.AddTemplate("Header", new(0, 0, 100, 80)); t.AddText("中文", new(2, 2, 80, 8), f, 3, x: 1, y: 5, advances: [3]);
        var c = d.AddComposite(24, 12, v => v.AddText("中文", new(0, 0, 22, 10), f, 4, x: 1, y: 6, advances: [4]));
        for (var i = 0; i < 3; i++)
        {
            var page = d.AddPage().UseTemplate(t.Id);
            page.AddText("中文测试 中文测试", new(5, 15, 90, 14), f, 4, x: 2, y: 7, advances: Enumerable.Repeat(4d, 8).ToArray());
            page.AddText("中文", new(5, 35, 80, 12), f2, 4, x: 2, y: 7, advances: [4]);
            page.AddComposite(c, new(60, 55, 24, 12));
        }
        using var reader = Open(d.BuildPackage());
        Eq(3, reader.FindSourceTextInRegion(1, All, "中文").Count);
        var expanded = reader.FindSourceTextInRegion(1, All, "中文", includeTemplatesAndComposites: true); Eq(5, expanded.Count);
        Eq(1, expanded.Count(h => h.IsTemplate)); Eq(1, expanded.Count(h => h.CompositeOwnerId is not null));
        var editor = new OfdEditor(reader, modificationDate: new(2026, 10, 29)); editor.DuplicatePage(1, 2).RotatePage(2, 90);
        using var edited = Open(editor.Build()); Eq(5, edited.FindSourceTextInRegion(2, All, "中文", includeTemplatesAndComposites: true).Count);
        using var merged = Open(OfdMerger.Build([new(reader), new(edited)])); Eq(7, merged.GetPageCount());
        Eq(5, merged.FindSourceTextInRegion(5, All, "中文", includeTemplatesAndComposites: true).Count);
        _ = PdfExporter.Build(merged); _ = PageRasterizer.Render(reader, 1, 200, 160);
        var assets = ThirdTests.AssetDirectory; Directory.CreateDirectory(assets);
        d.BuildPackage().Write(Path.Combine(assets, "source-search.ofd"), overwrite: true);
    }
    private static void Eq<T>(T expected, T actual)
    { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, actual {actual}"); }
    private static void Throws(Action action)
    {
        try { action(); } catch (Exception e) when (e is ArgumentException or InvalidDataException or NotSupportedException or FormatException) { return; }
        throw new Exception("Expected explicit refusal.");
    }
}
