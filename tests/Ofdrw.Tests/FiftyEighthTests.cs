using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class FiftyEighthTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        ("keyword arrays preserve source code then input order and duplicate keywords", Ordering),
        ("keyword arrays preserve whole Unicode indices nonoverlap phase and separate code scope", Unicode),
        ("keyword arrays validate the whole input snapshot before reading source text", Validation),
        ("keyword arrays enforce shared single region and batch budgets with no partial result", Budgets),
        ("keyword array snapshots are immutable and reader counters are isolated bounded", Isolation),
        ("real CJK two font keyword arrays survive template vector PDF native edit and merge", Workflow)
    ];
    private static Box All => new(-1000, -1000, 2000, 2000);
    private static OfdReader Open(OfdPackageBuilder p)
    { using var s = new MemoryStream(); p.Write(s); s.Position = 0; return OfdReader.Open(s); }
    private static OfdPackageBuilder Raw(params string[] codes)
    {
        var d = new FixedDocumentBuilder(new("batch58"), new(0, 0, 100, 100)); var f = d.AddFont("Source text needs no font substitution");
        var page = d.AddPage();
        foreach (var text in codes) page.AddText(text, new(0, 0, 100, 20), f, 3, x: 0, y: 5, advances: Enumerable.Repeat(1d, Math.Max(0, text.EnumerateRunes().Count() - 1)).ToArray());
        return d.BuildPackage();
    }
    private static void Ordering()
    {
        using var r = Open(Raw("ababab", "abab"));
        var hits = r.FindSourceKeywordsInRegion(1, All, ["ab", "ba", "ab"]);
        Eq(true, hits.Select(h => (h.Match.SourceInstance, h.KeywordIndex, h.Match.Utf16Start)).SequenceEqual(
            new[] { (0,0,0),(0,0,2),(0,0,4),(0,1,1),(0,1,3),(0,2,0),(0,2,2),(0,2,4),
                    (1,0,0),(1,0,2),(1,1,1),(1,2,0),(1,2,2) }));
        Eq(3L, r.SourceTextSearchUsage.Queries); Eq(13L, r.SourceKeywordBatchUsage.Matches);
    }
    private static void Unicode()
    {
        using var r = Open(Raw("𠀀aa𠀀aa", "A", "B"));
        var all = r.FindSourceKeywordsInRegion(1, All, ["aa", "𠀀", "AB"]);
        Eq(true, all.Select(h => (h.KeywordIndex, h.Match.Utf16Start)).SequenceEqual(new[] { (0,2),(0,6),(1,0),(1,4) }));
        var region = r.FindSourceKeywordsInRegion(1, new(1, 4, 2, 2), ["aa", "𠀀"]);
        Eq(1, region.Count); Eq(2, region[0].Match.Utf16Start);
        using var phase = Open(Raw("aaaaa")); Eq(0, phase.FindSourceKeywordsInRegion(1, new(1, 4, 10, 2), ["aaa", "aaa"]).Count);
        foreach (var space in new[] { "\u00a0", "\u3000" })
        { using var s = Open(Raw(space)); Eq(2, s.FindSourceKeywordsInRegion(1, All, [space, space]).Count); }
    }
    private static void Validation()
    {
        foreach (var words in new IReadOnlyList<string>[] { Array.Empty<string>(), ["A", null!], ["A", ""], ["A", "\ud800"], ["A", new string('A',257)], Enumerable.Repeat("A",17).ToArray() })
        { using var r = Open(Raw("A")); Throws(() => r.FindSourceKeywordsInRegion(1, All, words)); Eq(0L, r.SourceTextSearchUsage.Queries); }
        using var total = Open(Raw("A")); Throws(() => total.FindSourceKeywordsInRegion(1, All, ["A", "B"], limits: new(MaxTotalKeywordUtf16: 1))); Eq(0L, total.TextRegionUsage.Queries);
        using var page = Open(Raw("A")); Throws(() => page.FindSourceKeywordsInRegion(0, All, ["A"]));
    }
    private static void Budgets()
    {
        foreach (var limits in new[] { new SourceKeywordBatchLimits(MaxMatches:1), new(MaxWork:1), new(MaxOutputReservationBytes:1) })
        {
            using var r = Open(Raw("A")); Throws(() => r.FindSourceKeywordsInRegion(1, All, ["A","A"], limits:limits));
            Eq(true,r.SourceKeywordBatchUsage.Work<=limits.MaxWork);Eq(true,r.SourceKeywordBatchUsage.ReservedOutputBytes<=limits.MaxOutputReservationBytes);
        }
        using var single = Open(Raw("AAAA")); Throws(() => single.FindSourceKeywordsInRegion(1, All, ["A","B"],searchLimits:new(MaxMatches:1)));
        using var region = Open(Raw("AA")); Throws(() => region.FindSourceKeywordsInRegion(1, All, ["A"],regionLimits:new(MaxSelectedScalars:1)));Eq(0L,region.SourceKeywordBatchUsage.Matches);
    }
    private static void Isolation()
    {
        using var r = Open(Raw("AB"));var inputs=new List<string>{"A","B"};var hits=r.FindSourceKeywordsInRegion(1,All,inputs);inputs[0]="changed";Eq("A",hits[0].Match.Keyword);
        Throws(()=>((IList<IndexedSourceTextMatch>)hits)[0]=hits[1]);Throws(()=>((IList<TextRegionCharacter>)hits[0].Match.Characters)[0]=hits[1].Match.Characters[0]);
        using var other=Open(Raw("A"));Eq(0L,other.SourceKeywordBatchUsage.Queries);
        for(var i=0;i<64;i++)Eq(0,other.FindSourceKeywordsInRegion(1,All,["Z"]).Count);
        Throws(()=>other.FindSourceKeywordsInRegion(1,All,["Z"]));Eq(64L,other.SourceKeywordBatchUsage.Queries);
    }
    private static void Workflow()
    {
        byte[] Font(string folder,string name)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures",folder,name));
        var d=new FixedDocumentBuilder(new("batch-keywords58",Title:"中文多关键词检索",CreationDate:new(2026,10,30)),new(0,0,100,80));
        var f=d.AddEmbeddedFont("Owned OFL layout",Font("LayoutFont","OfdrwLayoutCJK-Regular.otf"));
        var f2=d.AddEmbeddedFont("Owned OFL draw",Font("LicensedFonts","OfdrwTestCJK-Regular.otf"));
        var t=d.AddTemplate("Header",new(0,0,100,80));t.AddText("中文",new(2,2,80,8),f,3,x:1,y:5,advances:[3]);
        var c=d.AddComposite(24,12,v=>v.AddText("测试",new(0,0,22,10),f,4,x:1,y:6,advances:[4]));
        for(var i=0;i<2;i++){var page=d.AddPage().UseTemplate(t.Id);page.AddText("中文测试中文",new(5,15,90,14),f,4,x:2,y:7,advances:[4,4,4,4,4]);page.AddText("中文",new(5,35,80,12),f2,4,x:2,y:7,advances:[4]);page.AddComposite(c,new(60,55,24,12));}
        using var reader=Open(d.BuildPackage());string[] words=["中文","测试","中文"];
        Eq(7,reader.FindSourceKeywordsInRegion(1,All,words).Count);var hits=reader.FindSourceKeywordsInRegion(1,All,words,includeTemplatesAndComposites:true);Eq(10,hits.Count);Eq(2,hits.Count(h=>h.Match.IsTemplate));Eq(1,hits.Count(h=>h.Match.CompositeOwnerId is not null));
        using var edited=Open(new OfdEditor(reader,modificationDate:new(2026,10,30)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(10,edited.FindSourceKeywordsInRegion(2,All,words,includeTemplatesAndComposites:true).Count);
        using var merged=Open(OfdMerger.Build([new(reader),new(edited)]));Eq(5,merged.GetPageCount());Eq(10,merged.FindSourceKeywordsInRegion(4,All,words,includeTemplatesAndComposites:true).Count);
        _=PdfExporter.Build(merged);_=PageRasterizer.Render(reader,1,200,160);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);d.BuildPackage().Write(Path.Combine(ThirdTests.AssetDirectory,"source-keywords.ofd"),overwrite:true);
    }
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected{expected},actual{actual}");}
    private static void Throws(Action run){try{run();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected explicit refusal.");}
}
