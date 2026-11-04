using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Tool;
using Ofdrw.Graphics;

internal static class PositionedParagraphTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Positioned paragraph wraps in absolute frame and never advances surrounding body flow",Placement),
        ("Positioned paragraphs follow explicit page breaks and remain on exactly full active body page",Pages),
        ("Positioned rich spans preserve colour shared baseline placeholders integrity and independent snapshots",Rich),
        ("Positioned overflow invalid decoration geometry and pagination controls refuse explicitly",Refusals),
        ("Positioned paragraphs share source glyph line output work limits and original result contracts",Bounds),
        ("Positioned text actual glyphs survive native PDF rotation duplication and merge",Output)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-10)throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static FlowDocument Flow(FlowLimits? limits=null,FlowPage? page=null){var d=new FlowDocument(page??new(80,60,10,10,10,10),new("positioned-unit"),limits);d.AddFont("Owned",SyntheticFont.Create());return d;}
    static ParagraphStyle Placed(int font=1)=>new(font,4,After:0,KeepTogether:true);
    static OfdReader Open(FlowResult p){using var s=new MemoryStream();p.Package.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void Placement()
    {
        var d=Flow();var body=new ParagraphStyle(1,4,After:0);d.AddParagraph("A",body).AddPositionedParagraph("A中\nB",Placed()with{Alignment=FlowAlignment.Right},new(35,20,20,20)).AddParagraph("B",body);var r=d.Build();Eq(1,r.PageCount);
        var b=r.Lines.Where(l=>l.Block!=1).ToArray();Near(b[0].Y+b[0].Height,b[1].Y);Eq(10d,b[0].Y);
        var t=r.PositionedParagraphs!.Single();Eq(new Box(35,20,20,20),t.Content);Eq(2,t.Lines);var placed=r.Lines.Where(l=>l.Block==1).ToArray();Eq(20d,placed[0].Y);Eq(true,placed.All(l=>l.X>=35&&l.Y>=20&&l.Y+l.Height<=40));
        using var reader=Open(r);Eq("AA中BB",string.Concat(reader.ExtractText()));
        // A trace's virtual last advance is not an emitted delta. Check the actual
        // serialized leaf enclosure, rather than a rounded trace.X+trace.Width sum.
        foreach(var text in reader.GetPage(1).TextObjects.Skip(1).Take(2))
        {Eq(true,text.Boundary.X>=35);Eq(true,decimal.Parse(OfdXml.Number(text.Boundary.X),System.Globalization.CultureInfo.InvariantCulture)+decimal.Parse(OfdXml.Number(text.Boundary.Width),System.Globalization.CultureInfo.InvariantCulture)<=55);}
        var wrapped=Flow().AddPositionedParagraph("A中AB中",Placed(),new(0,0,8,40)).Build();Eq(3,wrapped.Lines.Count);Eq("A中AB中",string.Concat(wrapped.Lines.Select(l=>l.Text)));
    }
    static void Pages()
    {
        var plain=Flow().AddParagraph("A",new(1,4,After:0)).Build();var lineHeight=plain.Lines[0].Height;
        var exact=Flow(page:new(80,20+lineHeight,10,10,10,10));exact.AddParagraph("A",new(1,4,After:0)).AddPositionedParagraph("B",Placed(),new(2,1,20,10));Eq(1,exact.Build().PageCount);
        var d=Flow();d.AddPositionedParagraph("A",Placed(),new(1,1,20,10)).AddPageBreak().AddPositionedParagraph("B",Placed(),new(2,45,20,10)).AddParagraph("A",new(1,4,After:0));var r=d.Build();Eq(2,r.PageCount);Eq(2,r.PositionedParagraphs![1].Page);Eq(10d,r.Lines.Last().Y);
        var empty=Flow().AddPositionedParagraph("",Placed(),new(0,0,20,10)).Build();Eq(1,empty.PageCount);Eq(1,empty.Lines.Count);Eq("",empty.Lines[0].Text);
        var trailing=Flow().AddPositionedParagraph("A\n",Placed(),new(0,0,20,20)).Build();Eq(2,trailing.Lines.Count);
    }
    static void Rich()
    {
        var spans=new[]{new FlowSpan("A",Size:4,Color:new(200,0,0)),new FlowSpan(""){PlaceholderWidth=3},new FlowSpan("中",Size:3,Color:new(0,130,0)){Integrity=true}};
        var d=Flow().AddPositionedRichParagraph(spans,Placed(),new(2,45,40,10));spans[0]=new("B");var r=d.Build();Eq("A中",r.Lines.Single().Text);Eq(1,r.PositionedParagraphs!.Count);
        using var reader=Open(r);var objects=reader.GetPage(1).TextObjects.ToArray();Eq(2,objects.Length);Eq("A",objects[0].Codes[0].Text);Eq("中",objects[1].Codes[0].Text);Near(objects[0].Codes[0].Y!.Value,objects[1].Codes[0].Y!.Value);
        Eq(true,objects[1].Codes[0].X>objects[0].Codes[0].X+3);Eq(true,PdfExporter.Build(reader).Length>500);
    }
    static void Refusals()
    {
        var d=Flow();foreach(var frame in new[]{new Box(-1,0,10,10),new Box(0,-1,10,10),new Box(75,0,10,10),new Box(0,55,10,10)})Refuse<NotSupportedException>(()=>d.AddPositionedParagraph("A",Placed(),frame));
        foreach(var style in new[]{Placed()with{KeepTogether=false},Placed()with{After=1},Placed()with{Before=1},Placed()with{OrphanLines=2},Placed()with{WidowLines=2}})Refuse<NotSupportedException>(()=>d.AddPositionedParagraph("A",style,new(0,0,10,10)));
        Refuse<ArgumentOutOfRangeException>(()=>d.AddPositionedRichParagraph([new("A"){Underline=new(Width:-1)}],Placed(),new(0,0,20,20)));
        Refuse<NotSupportedException>(()=>d.AddPositionedParagraph("A",Placed(),new(1e-30,0,20,20)));
        Refuse<NotSupportedException>(()=>d.AddPositionedParagraph("A",Placed()with{FirstLineIndent=1e-30},new(0,0,20,20)));
        Refuse<NotSupportedException>(()=>Flow(page:new(20,60,1,1,1,1)).AddPositionedParagraph("A",Placed(),new(1e-28,0,20,10)));
        Refuse<NotSupportedException>(()=>Flow().AddPositionedParagraph("A中\nB",Placed(),new(0,0,20,1)).Build());
        Refuse<NotSupportedException>(()=>Flow().AddPositionedParagraph("A",Placed(),new(0,0,.01,10)).Build());
        Refuse<NotSupportedException>(()=>Flow().AddPositionedParagraph("\u0301",Placed(),new(0,0,20,20)).Build());
        var clean=d.AddParagraph("A",new(1,4,After:0)).Build();Eq(null,clean.PositionedParagraphs);Eq(1,clean.Lines.Count);
    }
    static void Bounds()
    {
        Refuse<InvalidDataException>(()=>Flow(new(MaxBlocks:1)).AddPositionedParagraph("A",Placed(),new(0,0,20,10)).AddPositionedParagraph("B",Placed(),new(0,0,20,10)));
        Refuse<InvalidDataException>(()=>Flow(new(MaxScalars:1)).AddPositionedParagraph("A中",Placed(),new(0,0,20,10)).Build());
        Refuse<InvalidDataException>(()=>Flow(new(MaxLines:1)).AddPositionedParagraph("A\nB",Placed(),new(0,0,20,20)).Build());
        Refuse<InvalidDataException>(()=>Flow(new(MaxOutputGlyphs:1)).AddPositionedParagraph("AB",Placed(),new(0,0,20,20)).Build());
        Refuse<InvalidDataException>(()=>Flow(new(MaxTextObjects:1)).AddPositionedRichParagraph([new("A"),new("中",Size:3)],Placed(),new(0,0,20,20)).Build());
        var old=Flow().AddParagraph("A",new(1,4)).Build();var(package,pages,lines)=old;Eq(1,pages);Eq(1,lines.Count);Eq(null,old.PositionedParagraphs);
    }
    static void Output()
    {
        var f=Flow().AddPositionedParagraph("A中\nB",Placed(),new(25,15,30,20)).Build();using var r=Open(f);var pixels=PageRasterizer.Render(r,1,320,240);Eq(true,pixels.Any(b=>b<255));Eq(true,PdfExporter.Build(r).Length>500);
        using var bytes=new MemoryStream();new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,2).Build().Write(bytes);bytes.Position=0;using var e=OfdReader.Open(bytes);Eq(2,e.GetPageCount());Eq(240*320*3,PageRasterizer.Render(e,1,240,320).Length);
        using var mergedBytes=new MemoryStream();OfdMerger.Build([new(r),new(e)]).Write(mergedBytes);mergedBytes.Position=0;using var m=OfdReader.Open(mergedBytes);Eq(3,m.GetPageCount());Eq(true,PageRasterizer.Render(m,1,320,240).SequenceEqual(pixels));Eq(true,PdfExporter.Build(m).Length>500);
    }
}
