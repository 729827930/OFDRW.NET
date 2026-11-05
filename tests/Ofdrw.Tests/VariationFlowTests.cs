using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;
internal static class VariationFlowTests
{
    internal static readonly (string,Action)[] Cases=[
        ("Variation flow wraps selected glyph widths without splitting BMP or supplementary clusters",Wrapping),
        ("Variation flow inherits empty hardbreak alignment pagination and ordinary-byte behavior",Compatibility),
        ("Variation flow rejects absent sequences oversized clusters and scalar glyph work limits atomically",Invalid),
        ("Chinese paginated variation flow matches explicit glyph controls through PDF SVG edit merge",Documents)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf"));
    static byte[] Cjk()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static string Asset=>Path.Combine(ThirdTests.AssetDirectory,"variation-flow");
    const string Pattern="一\U000E0101二\U000E0100\U00020000\U000E0101A\uFE00";
    static readonly string Source=string.Concat(Enumerable.Repeat(Pattern,6))+"\n"+string.Concat(Enumerable.Repeat(Pattern,4))+"\n";
    static void Yes(bool v){if(!v)throw new Exception("Variation flow assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected variation flow refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static FlowDocument Flow(FlowLimits? limits=null,FlowPage? page=null)
    {
        var f=new FlowDocument(page??new(50,55,5,8,5,8),new("UVS217",Title:"中文异体字表单",CreationDate:new(2026,11,5)),limits);f.AddFont("Owned variation",Font());return f;
    }
    static FlowResult Sample()
    {
        var f=Flow();var cjk=f.AddFont("OFL title",Cjk());f.SetHeaderFooter(new("中文表单",cjk,3));
        return f.AddVariationParagraph(Source,new(1,8,FirstLineIndent:4,After:0,Alignment:FlowAlignment.Center,OrphanLines:2,WidowLines:2,Color:new(40,80,160,211))).Build();
    }
    static List<(string Text,ushort Glyph,double Advance)> Clusters(string text,double size)
    {
        // Independently authored expected IDs and hmtx widths, no product shaper.
        var result=new List<(string,ushort,double)>();
        for(var at=0;at<text.Length;)
        {
            var length=text.AsSpan(at).StartsWith("\U00020000")?4:3;ushort id;
            if(text.AsSpan(at).StartsWith("一\U000E0101"))id=5;
            else if(text.AsSpan(at).StartsWith("二\U000E0100"))id=6;
            else if(text.AsSpan(at).StartsWith("\U00020000\U000E0101"))id=7;
            else if(text.AsSpan(at).StartsWith("A\uFE00")){id=1;length=2;}
            else if(text.AsSpan(at).StartsWith("A")){id=1;length=1;}
            else if(text.AsSpan(at).StartsWith("一")){id=2;length=1;}
            else if(text.AsSpan(at).StartsWith("二")){id=3;length=1;}
            else if(text.AsSpan(at).StartsWith("\U00020000")){id=4;length=2;}
            else throw new Exception("Unexpected test cluster");
            result.Add((text.Substring(at,length),id,(500+40*id)*size/1000));at+=length;
        }
        return result;
    }
    static void Wrapping()
    {
        var r=Sample();Yes(r.PageCount>=2);var rebuilt=new StringBuilder();
        foreach(var l in r.Lines)
        {
            Yes(Source.Substring(l.SourceStart,l.SourceLength)==l.Text);var clusters=Clusters(l.Text,8);Yes(Math.Abs(clusters.Sum(g=>g.Advance)-l.Width)<1e-8);Yes(l.X>=5&&l.X+l.Width<=45+1e-8);rebuilt.Append(l.Text);if(l.HardBreak)rebuilt.Append('\n');
        }
        Yes(rebuilt.ToString()==Source);Yes(r.Lines[^1].Text=="");
        Directory.CreateDirectory(Asset);File.WriteAllText(Path.Combine(Asset,"flow.json"),JsonSerializer.Serialize(new{source=Source,size=8,r.PageCount,r.Lines,r.PageTexts}));File.WriteAllText(Path.Combine(Asset,"source.txt"),Source,new UTF8Encoding(false));
    }
    static void Compatibility()
    {
        foreach(var alignment in Enum.GetValues<FlowAlignment>())
        {
            var style=new ParagraphStyle(1,8,FirstLineIndent:2,After:0,Alignment:alignment);
            var a=Flow().AddParagraph("A一二\U00020000\n\nA",style).Build();var b=Flow().AddVariationParagraph("A一二\U00020000\n\nA",style).Build();Same(Bytes(a.Package),Bytes(b.Package));Yes(a.Lines.SequenceEqual(b.Lines));
        }
        var empty=Flow().AddVariationParagraph("",new(1)).Build();Yes(empty.PageCount==1&&empty.Lines.Count==1&&empty.Lines[0].Text=="");
        var hard=Flow().AddVariationParagraph("一\U000E0101\r\nA\uFE00\r",new(1)).Build();Yes(hard.Lines.Count==3&&hard.Lines[0].SourceLength==3&&hard.Lines[1].SourceStart==4);
        Reject(()=>Flow().AddParagraph(Pattern,new(1)).Build()); // Legacy path still refuses selectors.
        var limits=new FlowLimits(MaxBlocks:1,MaxScalars:2);var f=Flow(limits);Reject(()=>f.AddVariationParagraph(Pattern,new(99)));f.AddVariationParagraph("一\U000E0101",new(1));Yes(f.Build().Lines.Count==1);Reject(()=>f.AddVariationParagraph("A",new(1)));
        // Mixed ordinary/variant glyphs exercise DeltaX output-prefix addressing.
        var mixed=Flow();mixed.AddFont("OFL title",Cjk());var mr=mixed.AddVariationParagraph("A一\U000E0101二\U00020000\U000E0101A",new(1,8,Color:new(40,80,160,211))).Build();
        using var ma=Open(mr.Package);using var mc=Open(Control(mr));Same(PageRasterizer.Render(ma,1,100,110),PageRasterizer.Render(mc,1,100,110));
    }
    static void Invalid()
    {
        foreach(var text in new[]{"\U000E0101","一\U000E0102","一\U000E0101\U000E0100","一\ud800","A\u0301","一\n\U000E0101"})Reject(()=>Flow().AddVariationParagraph(text,new(1)).Build());
        Reject(()=>Flow(page:new(10,30,4,3,4,3)).AddVariationParagraph("一\U000E0101",new(1,8)).Build());
        Reject(()=>Flow(new(MaxScalars:1)).AddVariationParagraph("A\uFE00",new(1)).Build());
        Reject(()=>Flow(new(MaxOutputGlyphs:1)).AddVariationParagraph("A\uFE00A\uFE00",new(1)).Build());
        Yes(Flow(new(MaxOutputGlyphs:1)).AddVariationParagraph("一\U000E0101",new(1)).Build().Lines.Count==1);
        Reject(()=>Flow(new(MaxWork:1024*8+65536*16-1)).AddVariationParagraph("A\uFE00",new(1)).Build());
        Reject(()=>Flow(new(MaxPages:1)).AddVariationParagraph(Source,new(1,8)).Build());
        Reject(()=>Flow().AddVariationParagraph(Source,new(1,8,KeepTogether:true)).Build());
        Reject(()=>Flow(new(MaxTextObjects:1)).AddVariationParagraph("A\uFE00\nA\uFE00",new(1)).Build());
        // Legal large line reaches the separate1024 mapping bound, not the glyph/width limit.
        Reject(()=>Flow(page:new(5000,30,1,3,1,3)).AddVariationParagraph(string.Concat(Enumerable.Repeat("A\uFE00",1025)),new(1,.1)).Build());
        Yes(Flow(page:new(5000,30,1,3,1,3)).AddVariationParagraph(string.Concat(Enumerable.Repeat("A\uFE00",1024)),new(1,.1)).Build().Lines.Count==1);
        Directory.CreateDirectory(Asset);var path=Path.Combine(Asset,"sentinel.ofd");File.WriteAllBytes(path,[1,2,3]);Reject(()=>Flow().AddVariationParagraph("一\U000E0102",new(1)).Write(path));Same(File.ReadAllBytes(path),[1,2,3]);File.Delete(path);
    }
    static OfdPackageBuilder Control(FlowResult r)
    {
        var d=new FixedDocumentBuilder(new("UVS217-control",Title:"中文异体字表单",CreationDate:new(2026,11,5)),new(0,0,50,55));var id=d.AddEmbeddedFont("Owned variation",Font());var cjk=d.AddEmbeddedFont("OFL title",Cjk());
        for(var page=1;page<=r.PageCount;page++)
        {
            var p=d.AddPage();foreach(var h in (r.PageTexts??[]).Where(h=>h.Page==page))p.AddText(h.Text,new(0,h.Y,50,h.Height),cjk,3,x:h.X,y:h.Baseline-h.Y);
            foreach(var line in r.Lines.Where(l=>l.Page==page))
            {
                var x=line.X;
                foreach(var g in Clusters(line.Text,8)){p.AddText(g.Text,new(0,line.Y,50,line.Height),id,8,x:x,y:line.Baseline-line.Y,style:new(Alpha:211,FillColor:new([40,80,160]))).SetLastTextGlyphTransforms([new(0,[g.Glyph],g.Text.Length)]);x+=g.Advance;}
            }
        }
        return d.BuildPackage();
    }
    static void Documents()
    {
        var result=Sample();var control=Control(result);Directory.CreateDirectory(Asset);result.Package.Write(Path.Combine(Asset,"source.ofd"),overwrite:true);control.Write(Path.Combine(Asset,"control.ofd"),overwrite:true);
        using var a=Open(result.Package);using var c=Open(control);using var ae=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).RotatePage(1,90).Build());using var ce=Open(new OfdEditor(c,modificationDate:new(2026,11,5)).RotatePage(1,90).Build());using var am=Open(OfdMerger.Build([new(a),new(ae)]));using var cm=Open(OfdMerger.Build([new(c),new(ce)]));
        foreach(var(left,right)in new[]{(a,c),(ae,ce),(am,cm)})for(var p=1;p<=left.GetPageCount();p++){Same(PageRasterizer.Render(left,p,100,110),PageRasterizer.Render(right,p,100,110));_=PdfExporter.Build(left);_=SvgPageExporter.Build(left,p);}
    }
}
