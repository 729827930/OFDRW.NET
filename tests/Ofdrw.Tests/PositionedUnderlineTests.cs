using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Packaging;

internal static class PositionedUnderlineTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Positioned underline supports top and bottom physical margins without moving body flow",Margins),
        ("Positioned underline measures mixed spans placeholders wrapping and exact fixed frames",Rich),
        ("Positioned underline retains unrepresentable multiline wire refusal separately from exact CJK control",WireSums),
        ("Positioned underline shares glyph line work object and decoration bounds",Bounds),
        ("Positioned underline refuses malformed input and exact frame overflow without publishing",Refusals),
        ("Positioned underline preserves deterministic snapshots and old undecorated body output",Isolation),
        ("Positioned underline native PDF rotation duplicate and merge retain paths and source text",Pipeline)
    ];
    static FlowDocument Flow(FlowLimits? limits=null){var f=new FlowDocument(new(80,60,10,10,10,10),new("positioned-underline154"),limits);f.AddFont("Owned",SyntheticFont.Create());return f;}
    static ParagraphStyle Style=>new(1,4,After:0,KeepTogether:true);
    static FlowSpan Span(string text="A中",double offset=1.2,double thickness=.2)=>new(text,Color:new(20,100,220)){Underline=new(offset,thickness)};
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Expected exact bytes");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-10)throw new Exception($"Expected {a}; got {b}");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected explicit positioned underline refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream(Bytes(b));return OfdReader.Open(s);}
    static IReadOnlyList<PathObject> Paths(OfdPage page)=>page.Objects.Where(o=>o.Kind=="PathObject").Select(o=>new PathObject(o.Id!.Value,o.Boundary!.Value,o.Path!,Stroke:(bool?)o.ToXml().Attribute("Stroke")??true,Fill:(bool?)o.ToXml().Attribute("Fill")??false,Style:o.Style)).ToArray();
    static FlowResult Build(FlowLimits? limits=null)=>Flow(limits).AddPositionedRichParagraph([Span()],Style,new(2,52,40,8)).Build();
    static void Margins()
    {
        var f=Flow().AddParagraph("A",new(1,4,After:0)).AddPositionedRichParagraph([Span()],Style,new(2,0,40,8)).AddPositionedRichParagraph([Span("B中")],Style,new(2,52,40,8)).AddParagraph("B",new(1,4,After:0));var r=f.Build();Eq(1,r.PageCount);
        var body=r.Lines.Where(x=>x.Block==0||x.Block==3).ToArray();Near(body[0].Y+body[0].Height,body[1].Y);using var reader=Open(r.Package);var page=reader.GetPage(1);Eq(2,Paths(page).Count);Eq("AA中B中B",string.Concat(reader.ExtractText()));
        foreach(var path in Paths(page))
        {Eq(true,path.Stroke);Eq(false,path.Fill);Eq("Butt",path.Style!.Cap);Near(.2,path.Style!.LineWidth!.Value);var frame=path.Boundary.Y<10?new Box(2,0,40,8):new(2,52,40,8);Eq(true,path.Boundary.X>=frame.X&&path.Boundary.X+path.Boundary.Width<=frame.X+frame.Width&&path.Boundary.Y>=frame.Y&&path.Boundary.Y+path.Boundary.Height<=frame.Y+frame.Height);}
    }
    static void Rich()
    {
        var spans=new[]{Span("A",offset:-.5,thickness:.5),new FlowSpan(""){PlaceholderWidth=3},Span("中B",offset:1,thickness:0)};var r=Flow().AddPositionedRichParagraph(spans,Style with{FirstLineIndent=1,Alignment=FlowAlignment.Right},new(.1,51.1,40,8)).Build();using var reader=Open(r.Package);var paths=Paths(reader.GetPage(1));Eq(2,paths.Count);Near(.5,paths[0].Style!.LineWidth!.Value);Near(.2,paths[1].Style!.LineWidth!.Value);Eq("A中B",string.Concat(reader.ExtractText()));Eq(true,paths[1].Boundary.X+paths[1].Style!.Transform!.Value.E>paths[0].Boundary.X+paths[0].Style!.Transform!.Value.E+paths[0].Data.Commands[1].Operands[0]+2.9);
        var wrap=Flow().AddPositionedRichParagraph([Span("A中A中A中A中")],Style,new(2,2,8,40)).Build();Eq(true,wrap.Lines.Count>1);using var w=Open(wrap.Package);Eq(wrap.Lines.Count,Paths(w.GetPage(1)).Count);Eq("A中A中A中A中",string.Concat(w.ExtractText()));
    }
    static void Bounds()
    {
        Build(new(){MaxDecorations=1});Reject(()=>Flow(new(){MaxDecorations=1}).AddPositionedRichParagraph([Span("A"),Span("中")],Style,new(0,50,40,10)).Build());
        foreach(var limits in new[]{new FlowLimits(MaxOutputGlyphs:1),new(MaxScalars:1),new(MaxLines:1),new(MaxTextObjects:1)})
            Reject(()=>Flow(limits).AddPositionedRichParagraph([Span("A\n中"),Span("B")],Style,new(0,0,40,30)).Build());
        long lo=0,hi=65536;Build(new(MaxWork:hi));while(hi-lo>1){var mid=(lo+hi)/2;try{Build(new(MaxWork:mid));hi=mid;}catch(InvalidDataException){lo=mid;}}Build(new(MaxWork:hi));Reject(()=>Build(new(MaxWork:hi-1)));
    }
    static void WireSums()
    {
        FlowDocument Cjk(){var f=new FlowDocument(new(80,50,8,8,8,8),new("underline154-wire"));f.AddFont("Owned",FourthTests.CjkBytes);return f;}
        var span=new FlowSpan("中文测试中文\nOFD",Color:new(130,50,190)){Underline=new(1.2,0)};
        Reject(()=>Cjk().AddPositionedRichParagraph([span],new(1,4,After:0,KeepTogether:true,Alignment:FlowAlignment.Center),new(8,10,64,30)).Build());
        var separate=Cjk().AddPositionedRichParagraph([span],new(1,5,After:0,KeepTogether:true,Alignment:FlowAlignment.Center),new(8,10,64,30)).Build();Eq(2,separate.Lines.Count);using var reader=Open(separate.Package);Eq(2,Paths(reader.GetPage(1)).Count);
    }
    static void Refusals()
    {
        var f=Flow().AddParagraph("A",new(1,4,After:0));var before=Bytes(f.Build().Package);
        foreach(var underline in new[]{new FlowUnderline(Width:-.1),new(double.NaN,.2),new(0,double.PositiveInfinity)})Reject(()=>f.AddPositionedRichParagraph([new("A"){Underline=underline}],Style,new(0,0,40,10)));Same(before,Bytes(f.Build().Package));
        foreach(var frame in new[]{new Box(0,59,40,1),new Box(79,0,1,40)})Reject(()=>Flow().AddPositionedRichParagraph([Span()],Style,frame).Build());
        Reject(()=>Flow().AddPositionedRichParagraph([Span(offset:100)],Style,new(0,0,40,20)).Build());Reject(()=>Flow().AddPositionedRichParagraph([Span(offset:-100)],Style,new(0,0,40,20)).Build());
        Reject(()=>Flow().AddPositionedRichParagraph([Span()],Style,new(1e-30,0,40,20)));Reject(()=>Flow().AddPositionedRichParagraph([new(""){PlaceholderWidth=3,Underline=new()}],Style,new(0,0,40,20)));
    }
    static void Isolation()
    {
        var spans=new[]{Span()};var f=Flow().AddPositionedRichParagraph(spans,Style,new(0,50,40,10));spans[0]=Span("B");var r=f.Build();Same(Bytes(r.Package),Bytes(f.Build().Package));Eq("A中",r.Lines.Single().Text);
        var plain=Flow().AddRichParagraph([new("A中")],new(1,4,After:0)).Build();using var p=Open(plain.Package);Eq(0,Paths(p.GetPage(1)).Count);
        // The original blanket-refused valid call is now explicitly covered as supported.
        using var accepted=Open(Flow().AddPositionedRichParagraph([new("A"){Underline=new()}],Style,new(0,0,20,20)).Build().Package);Eq(1,Paths(accepted.GetPage(1)).Count);
    }
    static void Pipeline()
    {
        var result=Build();using var reader=Open(result.Package);var pixels=PageRasterizer.Render(reader,1,320,240);Eq(true,pixels.Any(x=>x<255));_=PdfExporter.Build(reader);
        using var edited=Open(new OfdEditor(reader,modificationDate:new(2026,11,4)).RotatePage(1,90).DuplicatePage(1,2).Build());Eq(2,edited.GetPageCount());Eq(1,Paths(edited.GetPage(1)).Count);_=PdfExporter.Build(edited);using var merged=Open(OfdMerger.Build([new(reader),new(edited)]));Eq(3,merged.GetPageCount());Same(pixels,PageRasterizer.Render(merged,1,320,240));Eq("A中A中A中",string.Concat(merged.ExtractText()));_=PdfExporter.Build(merged);
    }
}
