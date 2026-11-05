using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;
internal static class RichVariationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Rich variation clusters retain UTF16 source bounds spacing style and indivisible wrapping",Wrapping),
        ("Rich variation opt-in retains ordinary bytes CRLF empty lines and single-span paragraph equivalence",Compatibility),
        ("Rich variation rejects split clusters unknown sequences placeholders and exact resource limits",Invalid),
        ("Positioned rich variation uses selected glyph hulls and serialized output-glyph advances",Positioned),
        ("Rich variation remains atomic in spanning cells and ordered cell content",Spanning),
        ("Chinese rich variation forms preserve repeated headers spans boxes table flow PDF and edit merge",Documents)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf"));
    static byte[] Cjk()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static string Assets=>Path.Combine(ThirdTests.AssetDirectory,"rich-variation");
    const string Pattern="一\U000E0101二\U000E0100\U00020000\U000E0101A\uFE00";
    static void Yes(bool v){if(!v)throw new Exception("Rich variation assertion failed");}
    static void Same(byte[]a,byte[]b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected rich variation refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static FlowDocument Flow(FlowLimits? limits=null,FlowPage? page=null)
    {var f=new FlowDocument(page??new(70,60,5,8,5,8),new("rich-variation220",Title:"中文异体字表单"),limits);f.AddFont("Owned variations",Font());f.AddFont("OFL CJK",Cjk());return f;}
    static FlowSpan U(string text,double? size=null,double spacing=0)=>new(text,Size:size,LetterSpacing:spacing){UnicodeVariations=true};
    static void Wrapping()
    {
        var text=string.Concat(Enumerable.Repeat(Pattern,12));var f=Flow().AddRichParagraph([U(text,8,.3)],new(1,8,FirstLineIndent:3,Alignment:FlowAlignment.Center));var r=f.Build();Directory.CreateDirectory(Assets);File.WriteAllText(Path.Combine(Assets,"wrapping.json"),JsonSerializer.Serialize(new{source=text,size=8,spacing=.3,r.PageCount,r.Lines}));Yes(r.PageCount>1);Yes(string.Concat(r.Lines.Select(l=>l.Text))==text);
        var end=0;foreach(var l in r.Lines){Yes(l.SourceStart==end&&l.SourceLength==l.Text.Length);Yes(!l.Text.StartsWith("\uFE00",StringComparison.Ordinal)&&!l.Text.StartsWith("\U000E0101",StringComparison.Ordinal));end+=l.SourceLength;Yes(l.X>=5&&l.X+l.Width<=65+1e-8);}
        using var reader=Open(r.Package);for(var p=1;p<=r.PageCount;p++){_=PageRasterizer.Render(reader,p,140,120);_=SvgPageExporter.Build(reader,p);}Yes(PdfExporter.Build(reader).Length>500);
        // One base-selector pair is one output glyph, but two source scalars.
        Yes(Flow(new(MaxScalars:2,MaxOutputGlyphs:1)).AddRichParagraph([U("A\uFE00")],new(1)).Build().Lines.Count==1);
    }
    static void Compatibility()
    {
        foreach(var align in Enum.GetValues<FlowAlignment>())
        {
            var style=new ParagraphStyle(1,8,After:0,Alignment:align);
            Same(Bytes(Flow().AddRichParagraph([new("A一二"),new("A\r"),new("\nA\n\n")],style).Build().Package),Bytes(Flow().AddRichParagraph([U("A一二"),U("A\r"),U("\nA\n\n")],style).Build().Package));
            var source=Pattern+Pattern+"\n\n"+Pattern;var ordinary=Flow().AddVariationParagraph(source,style).Build();var rich=Flow().AddRichParagraph([U(source)],style).Build();Yes(ordinary.Lines.SequenceEqual(rich.Lines));using var a=Open(ordinary.Package);using var b=Open(rich.Package);for(var p=1;p<=a.GetPageCount();p++)Same(PageRasterizer.Render(a,p,140,120),PageRasterizer.Render(b,p,140,120));
        }
        var list=new List<FlowSpan>{U(Pattern)};var f=Flow().AddRichParagraph(list,new(1));list[0]=new("unavailable");Yes(f.Build().Lines.Single().Text==Pattern);
    }
    static void Invalid()
    {
        foreach(var spans in new FlowSpan[][]{[new(Pattern)],[U("一\U000E0102")],[U("\uFE00")],[U("A"),U("\uFE00")],[U("\ud800")],[U("A\u0301")],[new(""){UnicodeVariations=true,PlaceholderWidth=10}]})Reject(()=>Flow().AddRichParagraph(spans,new(1)).Build());
        foreach(var limits in new[]{new FlowLimits(MaxScalars:1),new(MaxWork:1000),new(MaxGlyphs:1),new(MaxOutputGlyphs:1),new(MaxTextObjects:1)})Reject(()=>Flow(limits).AddRichParagraph([U("A\uFE00"),U("一\U000E0101")],new(1)).Build());
        var page=new FlowPage(5000,30,1,3,1,3);Yes(Flow(page:page).AddRichParagraph([U(string.Concat(Enumerable.Repeat("A\uFE00",1024)))],new(1,.1)).Build().Lines.Count==1);Reject(()=>Flow(page:page).AddRichParagraph([U(string.Concat(Enumerable.Repeat("A\uFE00",1025)))],new(1,.1)).Build());
        Reject(()=>Flow(page:new(10,30,4,3,4,3)).AddRichParagraph([U("一\U000E0101")],new(1,10)).Build());
    }
    static void Positioned()
    {
        foreach(var align in Enum.GetValues<FlowAlignment>())
        {
            var style=new ParagraphStyle(1,5,After:0,KeepTogether:true,Alignment:align);var frame=new Box(8,10,50,25);
            var spans=new[]{U("一\U000E0101A\uFE00",spacing:.4) with{Underline=new(.8,.2)},U("\U00020000\U000E0101",6) with{Color=new(30,100,180)}};
            var r=Flow().AddPositionedRichParagraph(spans,style,frame).Build();Yes(r.PositionedParagraphs!.Count==1);using var reader=Open(r.Package);_=PageRasterizer.Render(reader,1,140,120);_=PdfExporter.Build(reader);
            Reject(()=>Flow().AddPositionedRichParagraph(spans,style,new Box(frame.X,frame.Y,1,frame.Height)).Build());
        }
    }
    static void Spanning()
    {
        var rows=new List<IReadOnlyList<FlowTableCell>>{
            new[]{new FlowTableCell(""){RowSpan=2,Spans=[U(Pattern,5)]},new FlowTableCell(""){Content=[new(Spans:[U("一\U000E0101",5)]),new(Spans:[U("A\uFE00",6)])]}},
            new[]{new FlowTableCell(""){Spans=[U("二\U000E0100",5)]}},
            new[]{new FlowTableCell(""){ColumnSpan=2,Spans=[U(Pattern+Pattern,6)]}}};
        var r=Flow().AddStyledTable(rows,[1,1],new(1,5),padding:1,repeatHeader:false).Build();Yes(r.Lines.Any(l=>l.ContentIndex==1));using var doc=Open(r.Package);_=PdfExporter.Build(doc);_=PageRasterizer.Render(doc,1,140,120);Yes(r.Lines.Any(l=>l.Row==2&&l.Text==Pattern+Pattern));
    }
    static FlowResult Sample()
    {
        var f=Flow();f.SetHeaderFooter(new("中文表单",2,3));f.AddRichParagraph([new("中文表单",Font:2,Size:4),U(Pattern,5,.2) with{Underline=new(.8,.2),Color=new(40,80,160)}],new(1,5,After:2));
        f.AddBoxedRichParagraph([U(Pattern,5)],new(1,5,KeepTogether:true),new(Padding:new(1,1,1,1),BorderWidth:.2,Background:new(245,245,255)));
        var rows=new List<IReadOnlyList<FlowTableCell>>{new[]{new FlowTableCell(""){Spans=[new("中文表单",Font:2)]},new FlowTableCell(""){Spans=[U("一\U000E0101")]}}};
        for(var i=0;i<10;i++)rows.Add(new[]{new FlowTableCell(""){Spans=[U("一\U000E0101",5,.2) with{Underline=new(.8,.2)},U("A\uFE00",6)]},new FlowTableCell(""){Spans=[U("二\U000E0100\U00020000\U000E0101",5)]}});
        f.AddStyledTable(rows,[1,1],new(1,5),padding:1,repeatHeader:true);
        f.AddPageBreak();f.AddPositionedRichParagraph([U(Pattern,5) with{Underline=new(.8,.2)}],new(1,5,After:0,KeepTogether:true,Alignment:FlowAlignment.Right),new(8,10,50,25));
        return f.Build();
    }
    static void Documents()
    {
        var r=Sample();Yes(r.PageCount>=4&&r.Lines.Count(l=>l.Header)>2);Directory.CreateDirectory(Assets);r.Package.Write(Path.Combine(Assets,"source.ofd"),overwrite:true);File.WriteAllText(Path.Combine(Assets,"lines.json"),JsonSerializer.Serialize(new{r.PageCount,r.Lines,r.PageTexts,r.Boxes,r.PositionedParagraphs}));
        using var source=Open(r.Package);var edited=new OfdEditor(source,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(Assets,"edited.ofd"),overwrite:true);using var er=Open(edited);var merged=OfdMerger.Build([new(source),new(er)]);merged.Write(Path.Combine(Assets,"merged.ofd"),overwrite:true);using var mr=Open(merged);
        foreach(var doc in new[]{source,er,mr}){_=PdfExporter.Build(doc);for(var p=1;p<=doc.GetPageCount();p++){_=SvgPageExporter.Build(doc,p);_=PageRasterizer.Render(doc,p,140,120);}}
        var cli=new{page=new{width=70,height=60,left=5,top=8,right=5,bottom=8},info=new{docId="rich-variation-cli",title="中文表单"},paragraphs=new object[]{new{style=new{font=1,size=8,after=0},spans=new[]{new{text=Pattern+Pattern,unicodeVariations=true,letterSpacing=.2}}},new{style=new{font=1,size=5,after=0,keepTogether=true,alignment=2},spans=new[]{new{text=Pattern,unicodeVariations=true}},position=new{x=8,y=35,width=50,height=20}}}};
        File.WriteAllText(Path.Combine(Assets,"plan.json"),JsonSerializer.Serialize(cli));
    }
}
