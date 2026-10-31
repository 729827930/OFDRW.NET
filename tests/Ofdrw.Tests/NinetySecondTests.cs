using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class NinetySecondTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Measured paragraph boxes separate content padding border and outer margins",Geometry),
        ("Explicit box width controls real wrapping without dropping source characters",Wrapping),
        ("Whole paragraph boxes paginate before painting and never truncate oversized content",Pagination),
        ("Box admission uses exact remaining space without legacy epsilon rejection",ExactRemaining),
        ("Boxed rich spans retain fonts placeholders underline alignment and source indices",Rich),
        ("Box registration snapshots data and rejects unsupported geometry and alpha atomically",Validation),
        ("Box work decoration glyph and page quotas refuse before producing a package",Budgets),
        ("Real Chinese framed flow produces searchable native PDF edited and merged documents",Workflow)
    ];
    private static readonly string Font=Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf");
    private static FlowDocument New(FlowPage? page=null,FlowLimits? limits=null)
    {var d=new FlowDocument(page??new(80,60,8,8,8,8),new("boxes92",CreationDate:new(2026,10,31)),limits);d.AddFont("Owned OFL layout",File.ReadAllBytes(Font));return d;}
    private static ParagraphStyle Style=>new(1,4,Before:1,After:2,KeepTogether:true);
    private static OfdReader Open(FlowResult r){using var s=new MemoryStream();r.Package.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}");}
    private static void Near(double expected,double actual){if(Math.Abs(expected-actual)>1e-10)throw new Exception($"Expected {expected:R}, actual {actual:R}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or IOException or NotSupportedException or InvalidOperationException or OverflowException){return;}throw new Exception("Expected rejection");}
    private static void Geometry()
    {
        var r=New().AddBoxedParagraph("中文测试",Style,new(Padding:new(1,2,3,4),BorderWidth:.5,Background:new(240,230,220),BorderColor:new(10,20,30))).Build();Eq(1,r.PageCount);var b=r.Boxes!.Single();var line=r.Lines.Single();Eq(0,b.Block);Eq(1,b.Lines);Near(8,b.Outer.X);Near(9,b.Outer.Y);Near(64,b.Outer.Width);Near(57,b.Content.Width);Near(12.5,b.Content.X);Near(10.5,b.Content.Y);Near(line.Height+5,b.Outer.Height);Near(8.5,b.Padding.X);Near(9.5,b.Padding.Y);Near(63,b.Padding.Width);Near(line.Height+4,b.Padding.Height);
        using var reader=Open(r);var objects=reader.GetPage(1).Objects;Eq("PathObject",objects[0].Kind);Eq("PathObject",objects[1].Kind);Eq("TextObject",objects[2].Kind);Eq(b.Padding,objects[0].Boundary!.Value);Eq(b.Outer,objects[1].Boundary!.Value);Eq(.5,objects[1].Style.LineWidth!.Value);
        var c=New().AddParagraph("中文测试",Style).Build();Eq<IReadOnlyList<FlowBoxTrace>?>(null,c.Boxes);Refuse(()=>((IList<FlowBoxTrace>)r.Boxes!).Clear());
    }
    private static void Wrapping()
    {
        var text=string.Concat(Enumerable.Repeat("中文测试",4));var r=New(new(80,120,8,8,8,8)).AddBoxedParagraph(text,Style,new(Width:20,Padding:new(1,1,1,1),BorderWidth:.5)).Build();Eq(1,r.PageCount);Eq(text,string.Concat(r.Lines.Select(l=>l.Text)));Eq(true,r.Lines.Count>1);Eq(20d,r.Boxes!.Single().Content.Width);Eq(23d,r.Boxes.Single().Outer.Width);Eq(text.Length,r.Lines.Sum(l=>l.SourceLength));Eq(true,r.Lines.All(l=>l.Width<=20));
    }
    private static void Pagination()
    {
        var text="中文测试中文测试中文测试中文测试";var box=new FlowParagraphBox(Width:20,Padding:new(2,2,2,2),BorderWidth:.5,Background:new(240,240,250));var r=New().AddBoxedParagraph(text,Style,box).AddBoxedParagraph(text,Style,box).Build();Eq(2,r.PageCount);Eq(true,r.Boxes!.Select(b=>b.Page).SequenceEqual([1,2]));Eq(true,r.Boxes.All(b=>b.Outer.Y==9));
        Refuse(()=>New(new(40,20,4,4,4,4)).AddBoxedParagraph(text,Style,box).Build());
        var repeated=New().AddPageBreak().AddBoxedParagraph("中文",Style,box).AddPageBreak().Build();Eq(2,repeated.PageCount);Eq(2,repeated.Boxes!.Single().Page);
    }
    private static void ExactRemaining()
    {
        var s=Style with{Before=0,After=0};var baseline=New().AddParagraph("中",s).Build();var line=baseline.Lines.Single().Height;var h=44d;var r=New().AddParagraph("中",s).AddBoxedParagraph("中",s,new(Padding:new(Bottom:h-2*line+1e-10))).Build();Eq(2,r.PageCount);Eq(2,r.Boxes!.Single().Page);Near(8,r.Boxes.Single().Outer.Y);
    }
    private static void Rich()
    {
        FlowSpan[] spans=[new("中文",Color:new(180,0,0)){Integrity=true},new(""){PlaceholderWidth=3},new("测试",Size:3){Underline=new(1.2,.2)}];
        var r=New().AddBoxedRichParagraph(spans,Style with{Alignment=FlowAlignment.Center},new(Width:40,Padding:new(2,3,2,3),BorderWidth:.5,Background:new(230,245,230))).Build();Eq("中文测试",string.Concat(r.Lines.Select(l=>l.Text)));using var reader=Open(r);Eq("中文测试",string.Concat(reader.ExtractText().Select(t=>t.Text)));Eq(true,reader.GetPage(1).Objects.Count>=5);Eq(true,r.Lines[0].X>r.Boxes![0].Content.X);
    }
    private static void Validation()
    {
        var d=New();foreach(var b in new[]{new FlowParagraphBox(Width:0),new(Width:65),new(BorderWidth:101),new(Padding:new(Left:double.NaN)),new(BorderWidth:.0001),new(Background:new(0,0,0,128)),new(BorderColor:new(0,0,0,0)),new(Padding:new(Left:64))})Refuse(()=>d.AddBoxedParagraph("中文",Style,b));
        Refuse(()=>d.AddBoxedParagraph("中文",Style with{KeepTogether=false},new()));Eq(1,d.AddBoxedParagraph("中文",Style,new()).Build().PageCount);
        var spans=new[]{new FlowSpan("中文")};var snapshot=New().AddBoxedRichParagraph(spans,Style,new());spans[0]=new("测试");Eq("中文",snapshot.Build().Lines.Single().Text);
    }
    private static void Budgets()
    {
        Refuse(()=>New(limits:new(){MaxDecorations=1}).AddBoxedParagraph("中文",Style,new(Background:new(230,230,230),BorderWidth:.5)).Build());
        Refuse(()=>New(limits:new(MaxWork:1)).AddBoxedParagraph("中文",Style,new()).Build());
        Refuse(()=>New(limits:new(MaxOutputGlyphs:1)).AddBoxedParagraph("中文",Style,new()).Build());
        var b=new FlowParagraphBox(Width:20,Padding:new(2,2,2,2),BorderWidth:.5);Refuse(()=>New(limits:new(MaxPages:1)).AddBoxedParagraph("中文测试中文测试中文测试中文测试",Style,b).AddBoxedParagraph("中文测试中文测试中文测试中文测试",Style,b).Build());
        var bounded=New(limits:new(MaxBlocks:1));Refuse(()=>bounded.AddBoxedRichParagraph([new("中文"),new("测试")],Style,new(Padding:new(Left:80))));Eq(1,bounded.AddBoxedParagraph("中文",Style,new()).Build().PageCount);
    }
    private static void Workflow()
    {
        var flow=New(new(100,100,8,14,8,14));flow.SetHeaderFooter(new("中文测试",1,3),new("{page}",1,3));
        for(var i=0;i<8;i++)
        {
            flow.AddBoxedRichParagraph([new("中文",Color:new(0,60,140)),new("测试中文测试中文测试中文测试中文测试中文测试")],Style with{Size=4,FirstLineIndent=4},new(Padding:new(2,3,2,3),BorderWidth:.5,Background:new(235,245,255),BorderColor:new(0,70,130)));
            flow.AddParagraph("中文测试",new(1,3,After:2));
        }
        var result=flow.Build();Eq(true,result.PageCount>1);Eq(8,result.Boxes!.Count);using var reader=Open(result);_=PdfExporter.Build(reader);_=PageRasterizer.Render(reader,1,200,200);var edit=new OfdEditor(reader,modificationDate:new(2026,10,31));edit.DuplicatePage(1,2).RotatePage(2,90);using var s=new MemoryStream();edit.Build().Write(s);s.Position=0;using var edited=OfdReader.Open(s);var merged=OfdMerger.Build([new(reader),new(edited)]);_=merged;
        var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);result.Package.Write(Path.Combine(a,"paragraph-boxes.ofd"),overwrite:true);File.WriteAllText(Path.Combine(a,"paragraph-boxes.json"),System.Text.Json.JsonSerializer.Serialize(new{result.PageCount,result.Lines,result.Boxes,result.PageTexts},new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
    }
}
