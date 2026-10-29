using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Converter;

internal static class FortyNinthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("rich cells wrap across span boundaries without treating styles as separate paragraphs",Wrap),
        ("rich cell runs share measured baselines and retain font size color and spacing",Styles),
        ("rich cell CRLF snapshots empty spans and trailing lines retain source positions",Empty),
        ("late rich cell failures preserve shared span text cell image and block reservations",Atomic),
        ("rich cells reject ambiguous content malformed scalars missing glyphs and fresh-page overflow",Unsupported),
        ("rich spans share paragraph budgets and repeated headers count emitted runs lines and glyphs",Budgets),
        ("real Chinese rich and image table cells reflow and survive PDF editing and merge",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static FlowDocument Create(FlowPage? page=null,FlowLimits? limits=null,bool chinese=false)
    {var d=new FlowDocument(page??new(50,80,5,5,5,5),new("owned-rich-cell-table"),limits);d.AddFont("Owned/licensed",chinese?Font:SyntheticFont.Create());return d;}
    private static FlowTableCell Rich(params FlowSpan[] spans)=>new(""){Spans=spans};
    private static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Wrap()
    {
        var d=Create(new(24.1,60,5,5,5,5));d.AddStyledTable([new[]{Rich(new FlowSpan("A"),new("AAA"))}],[1],new(1,Size:10),padding:1,repeatHeader:false);var f=d.Build();Equal("AA|AA",string.Join('|',f.Lines.Select(l=>l.Text)));using var r=Open(f.Package);var t=r.GetPage(1).TextObjects.ToArray();Equal(3,t.Length);Equal("AAAA",string.Concat(r.GetPageText(1)));Equal(t[0].Codes[0].Y,t[1].Codes[0].Y);Equal(t[0].Boundary,t[1].Boundary);
    }
    private static void Styles()
    {
        var d=Create();var font2=d.AddFont("Second explicit",SyntheticFont.Create());var cell=Rich(new FlowSpan("A",Color:new(220,20,30)),new("B",Font:font2,Size:5,Color:new(10,180,30,127),LetterSpacing:1))with{MinimumHeight=30};d.AddStyledTable([new[]{cell}],[1],new(1,Size:10,Color:new(0,0,220)),padding:1,repeatHeader:false);var f=d.Build();Equal(10.5,f.Lines[0].Width);Equal(23d,f.Lines[0].Baseline);using var r=Open(f.Package);var t=r.GetPage(1).TextObjects.ToArray();Equal(2,t.Length);Equal(10d,t[0].Size);Equal(5d,t[1].Size);Equal(true,t[0].Font!=t[1].Font);Equal(0d,t[0].Codes[0].X!.Value);Equal(6d,t[1].Codes[0].X!.Value);Equal(t[0].Codes[0].Y,t[1].Codes[0].Y);Equal((byte)127,t[1].Style!.FillColor!.Alpha);Equal("10,180,30",string.Join(',',t[1].Style!.FillColor!.Values!));
        var delta=Create();delta.AddStyledTable([new[]{Rich(new FlowSpan("AA",LetterSpacing:1),new("A"))}],[1],new(1,Size:5),repeatHeader:false);using var dr=Open(delta.Build().Package);var ts=dr.GetPage(1).TextObjects.ToArray();Equal(4d,OfdXml.ParseNumber(ts[0].Codes[0].DeltaX!));Equal(8d,ts[1].Codes[0].X!.Value);
    }
    private static void Empty()
    {
        FlowSpan[] spans=[new("A\r"),new("\n"),new(""),new("B\n")];var d=Create();d.AddStyledTable([new[]{new FlowTableCell(""){Spans=spans}}],[1],new(1,Size:4),repeatHeader:false);spans[0]=new("MISSING");var f=d.Build();Equal("A\nB\n",string.Concat(f.Lines.Select(l=>l.Text+(l.HardBreak?"\n":""))));Equal("0,2,4",string.Join(',',f.Lines.Select(l=>l.SourceStart)));Equal("1,1,0",string.Join(',',f.Lines.Select(l=>l.SourceLength)));
        var empty=Create();empty.AddStyledTable([new[]{Rich(new FlowSpan("",Size:4),new("",Size:20))with{MinimumHeight=30}}],[1],new(1),repeatHeader:false);var e=empty.Build();Equal(1,e.Lines.Count);Equal(4.8,e.Lines[0].Height);using var er=Open(e.Package);Equal(0,er.GetPage(1).TextObjects.Count());
    }
    private static void Atomic()
    {
        foreach(var bad in new[]{Rich(new FlowSpan("B",Font:2)),Rich(new FlowSpan("B",LetterSpacing:double.NaN)),Rich(new FlowSpan(null!)),Rich(new FlowSpan[]{null!}),Rich()})
        {var d=Create(limits:new(MaxBlocks:1,MaxCells:2,MaxSpans:2,MaxScalars:2));Throws<ArgumentException>(()=>d.AddStyledTable([new[]{Rich(new FlowSpan("A")),bad}],[1,1],new(1)));d.AddStyledTable([new[]{Rich(new FlowSpan("A")),Rich(new FlowSpan("B"))}],[1,1],new(1),repeatHeader:false);Equal("AB",string.Concat(d.Build().Lines.Select(l=>l.Text)));}
        var image=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[230,20,30]));var photo=new FlowTableCell(""){Image=new(image,8,6)};var mixed=Create(limits:new(MaxImages:1,MaxCells:2,MaxSpans:1));Throws<ArgumentException>(()=>mixed.AddStyledTable([new[]{photo,Rich(new FlowSpan("A",LetterSpacing:-1))}],[1,1],new(1)));mixed.AddStyledTable([new[]{photo,Rich(new FlowSpan("A"))}],[1,1],new(1),repeatHeader:false);Equal(1,mixed.Build().PageCount);
    }
    private static void Unsupported()
    {
        var d=Create();Throws<ArgumentException>(()=>d.AddStyledTable([new[]{Rich(new FlowSpan("A"))with{Text="B"}}],[1],new(1)));var image=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[0,0,0]));Throws<ArgumentException>(()=>d.AddStyledTable([new[]{Rich(new FlowSpan("A"))with{Image=new(image,8,6)}}],[1],new(1)));
        foreach(var value in new[]{"A\u0301","\U0001f600","文"}){var no=Create();no.AddStyledTable([new[]{Rich(new FlowSpan(value))}],[1],new(1));Throws<NotSupportedException>(()=>no.Build());}
        var broken=Create();broken.AddStyledTable([new[]{Rich(new FlowSpan("\ud840"),new("\udc00"))}],[1],new(1));Throws<ArgumentException>(()=>broken.Build());
        var overflow=Create(new(30,15,2,2,2,2));overflow.AddStyledTable([new[]{Rich(new FlowSpan("A\nB\nC",Size:10))}],[1],new(1));using var stream=new MemoryStream();stream.WriteByte(7);Throws<NotSupportedException>(()=>overflow.Write(stream));Equal((byte)7,stream.ToArray().Single());
    }
    private static void Budgets()
    {
        var one=Create(limits:new(MaxSpans:1));one.AddRichParagraph([new("A")],new(1));Throws<InvalidDataException>(()=>one.AddStyledTable([new[]{Rich(new FlowSpan("B"))}],[1],new(1)));Equal(1,one.Build().PageCount);var reverse=Create(limits:new(MaxSpans:1));reverse.AddStyledTable([new[]{Rich(new FlowSpan(""))}],[1],new(1),repeatHeader:false);Throws<InvalidDataException>(()=>reverse.AddRichParagraph([new("A")],new(1)));Equal(1,reverse.Build().PageCount);
        foreach(var limit in new[]{new FlowLimits(MaxSpans:3),new(MaxScalars:3),new(MaxTextObjects:5),new(MaxOutputGlyphs:5),new(MaxLines:3),new(MaxWork:1),new(MaxPages:1),new(MaxCells:2)})
        {var d=Create(new(40,40,2,2,2,2),limit);Throws<InvalidDataException>(()=>{d.AddStyledTable([new[]{Rich(new FlowSpan("A"),new("B"))with{MinimumHeight=8}},new[]{Rich(new FlowSpan("A"))with{MinimumHeight=20}},new[]{Rich(new FlowSpan("B"))with{MinimumHeight=20}}],[1],new(1,Size:4),padding:1);d.Build();});}
    }
    private static FlowResult Form(double width)
    {
        var d=Create(new(width,100,8,8,8,8),chinese:true);var second=d.AddFont("Second explicit licensed",Font);var image=new FlowImageAsset(File.ReadAllBytes(Path.Combine(ThirdTests.AssetDirectory,"cell-logo.png")));IReadOnlyList<FlowTableCell>[] rows=[new[]{Rich(new FlowSpan("编"),new("号",Font:second))with{MinimumHeight=12},Rich(new FlowSpan("内",Size:5,Color:new(220,20,30)),new("容",Font:second,Size:3,Color:new(10,150,30))),new FlowTableCell(""){Image=new(image,8,6,FlowAlignment.Center)}},..Enumerable.Range(1,8).Select(i=>(IReadOnlyList<FlowTableCell>)new[]{new FlowTableCell(i.ToString(System.Globalization.CultureInfo.InvariantCulture),VerticalAlignment:FlowVerticalAlignment.Bottom,MinimumHeight:20),Rich(new FlowSpan("中文",Font:second,Size:5,Color:new(220,20,30)),new("表格自动分页，",Size:4),new("内容不能丢失。",Size:3,Color:new(10,150,30),LetterSpacing:.1))with{Style=new(1,Size:4,Color:new(10,80,180))},new FlowTableCell(""){Image=new(image,8,6,(FlowAlignment)(i%3)),VerticalAlignment=(FlowVerticalAlignment)(i%3)}})];d.AddStyledTable(rows,[1,3,2],new(1,Size:4),padding:1.5);d.AddParagraph("分页结束。",new(1,Size:4));return d.Build();
    }
    private static void Fixtures()
    {
        var a=Form(120);var b=Form(60);Equal(3,a.PageCount);Equal(4,b.PageCount);Equal(true,b.Lines.Count>a.Lines.Count);foreach(var(name,f)in new[]{("source",a),("narrow",b)}){f.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"rich-table-"+name+".ofd"),overwrite:true);using var r=Open(f.Package);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"rich-table-"+name+".pdf"),PdfExporter.Build(r));var ed=new Ofdrw.Tool.OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90);using var e=Open(ed.Build());using var m=Open(Ofdrw.Tool.OfdMerger.Build([new(r),new(e)]));Equal(f.PageCount*2+1,m.GetPageCount());Equal(8,string.Concat(Enumerable.Range(1,r.GetPageCount()).SelectMany(n=>r.GetPageText(n))).Split("中文表格自动分页，内容不能丢失。",StringSplitOptions.None).Length-1);}
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
