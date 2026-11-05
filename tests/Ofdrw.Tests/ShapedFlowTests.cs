using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using System.Buffers.Binary;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class ShapedFlowTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Shaped flow wraps whole liga clusters and reshapes actual line-edge kerning",Wrapping),
        ("Shaped flow preserves normalized source empty lines alignment and ordinary defaults",Source),
        ("Shaped flow retains pagination keep-together orphan widow and mixed block policies",Pagination),
        ("Shaped flow rejects unsupported text geometry and resource budgets without file output",Limits),
        ("Caller-bounded shaping lookup work retains default glyphs and enforces exact allowance",LookupBudget),
        ("Chinese headed shaped paragraphs preserve PDF text through page editing and merge",Documents)
    ];
    static byte[] Latin()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/SinglePosition/mixed.ttf"));
    static byte[] Cjk()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static void Yes(bool b){if(!b)throw new Exception("Shaped flow assertion failed");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-9)throw new Exception($"Expected {a}, actual {b}");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected shaped flow refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static FlowDocument Flow(FlowPage? page=null,FlowLimits? limits=null)
    {var f=new FlowDocument(page??new(70,60,5,8,5,8),new("shaped-flow230",Title:"中文表单整形排版",CreationDate:new(2026,11,5)),limits);f.AddFont("Owned positioning",Latin());return f;}
    static string Rejoin(FlowResult r)=>string.Concat(r.Lines.Select(l=>l.Text+(l.HardBreak?"\n":"")));
    static void Wrapping()
    {
        var f=Flow(new(23,60,5,5,5,5));const string text="office office AVA";var r=f.AddShapedParagraph(text,new(1,8,After:0)).Build();Yes(r.Lines.Count>2&&Rejoin(r)==text);
        using var reader=Open(r.Package);var objects=Enumerable.Range(1,r.PageCount).SelectMany(p=>reader.ReadXmlPart(reader.GetPagePath(p)).Descendants(OfdXml.Namespace+"TextObject")).ToArray();Yes(objects.Length==r.Lines.Count);
        var font=SfntFont.Load(Latin());var lig=font.ShapeSimpleHorizontal("ffi",8).Glyphs.Single().GlyphId;Yes(objects.SelectMany(o=>o.Elements(OfdXml.Namespace+"CGTransform")).Any(m=>m.RequireElement("Glyphs").Value==lig.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        foreach(var line in r.Lines){Yes(!line.Text.EndsWith("f",StringComparison.Ordinal)&&!line.Text.StartsWith("fi",StringComparison.Ordinal));Yes(line.X>=5&&line.X+line.Width<=18+1e-9);}
        // Removing V at a line boundary removes A/V pair adjustment: A remains640units,
        // rather than the560units of the same A inside AV. The first line is one A.
        var edge=Flow(new(16.5,60,5,5,5,5)).AddShapedParagraph("AV",new(1,10,After:0)).Build();Yes(edge.Lines.Select(l=>l.Text).SequenceEqual(new[]{"A","V"}));Near(6.4,edge.Lines[0].Width);
        // V has550units advance and-10 XPlacement: the origin-inclusive extent is560.
        Near(5.6,edge.Lines[1].Width);
    }
    static void Source()
    {
        foreach(var alignment in Enum.GetValues<FlowAlignment>())
        {
            var r=Flow().AddShapedParagraph("AV\r\n\rA\n",new(1,8,Alignment:alignment,FirstLineIndent:2)).Build();Yes(Rejoin(r)=="AV\n\nA\n"&&r.Lines.Count==4);Yes(r.Lines[1].Text==""&&r.Lines[^1].Text=="");
            foreach(var line in r.Lines)Yes(line.X>=5&&line.X+line.Width<=65+1e-9);
        }
        Yes(Flow().AddShapedParagraph("",new(1)).Build().Lines.Single().Text=="");
        var a=Flow().AddParagraph("office AV",new(1)).Build();var b=Flow().AddParagraph("office AV",new(1)).Build();Yes(Bytes(a.Package).AsSpan().SequenceEqual(Bytes(b.Package)));
        var variation=new FlowDocument(new(35,60,5,5,5,5),new("shape-uvs"));variation.AddFont("Owned UVS",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf")));const string t="一\U000E0101二\U000E0100\U00020000\U000E0101A\uFE00";var v=variation.AddShapedParagraph(t,new(1,8),"hani").Build();Yes(Rejoin(v)==t);foreach(var line in v.Lines)Yes(!line.Text.StartsWith("\uFE00",StringComparison.Ordinal));
    }
    static void Pagination()
    {
        var text=string.Join('\n',Enumerable.Repeat("AV office",8));var r=Flow(new(70,40,5,5,5,5)).AddShapedParagraph(text,new(1,8,After:0,OrphanLines:2,WidowLines:2)).Build();Yes(r.PageCount>=3&&r.Lines.GroupBy(l=>l.Page).All(g=>g.Count()>=2)&&Rejoin(r)==text);
        Reject(()=>Flow(new(70,30,5,5,5,5)).AddShapedParagraph(text,new(1,8,KeepTogether:true)).Build());
        var mixed=Flow(new(70,40,5,5,5,5));mixed.AddParagraph("A",new(1,8));mixed.AddShapedParagraph("AV\noffice",new(1,8,KeepTogether:true));mixed.AddPageBreak();mixed.AddParagraph("V",new(1,8));var m=mixed.Build();Yes(m.Lines.Where(l=>l.Block==1).Select(l=>l.Page).Distinct().Count()==1&&m.Lines[^1].Page>m.Lines.First(l=>l.Block==1).Page);
    }
    static void Limits()
    {
        foreach(var t in new[]{"A\u0301","\u0627","\t","\uD800","A\uFE00"})Reject(()=>Flow().AddShapedParagraph(t,new(1)).Build());
        Reject(()=>Flow().AddShapedParagraph("A",new(1),"arab"));Reject(()=>Flow().AddShapedParagraph(new string('A',16385),new(1)));
        Reject(()=>Flow(new(11,40,5,5,5,5)).AddShapedParagraph("ffi",new(1,8)).Build());
        foreach(var l in new[]{new FlowLimits(MaxWork:1),new FlowLimits(MaxScalars:2),new FlowLimits(MaxOutputGlyphs:1),new FlowLimits(MaxGlyphs:1),new FlowLimits(MaxOutlineCommands:1),new FlowLimits(MaxLines:1),new FlowLimits(MaxPages:1)})
            Reject(()=>Flow(new(25,30,5,5,5,5),l).AddShapedParagraph("AV office AV office AV office",new(1,8)).Build());
        var f=Flow(limits:new(MaxBlocks:1));Reject(()=>f.AddShapedParagraph("A",new(99)));f.AddShapedParagraph("A",new(1));Yes(f.Build().Lines.Count==1);
        using var output=new MemoryStream();output.Write("sentinel"u8);Reject(()=>Flow(new(11,40,5,5,5,5)).AddShapedParagraph("ffi",new(1,8)).Write(output));Yes(output.ToArray().AsSpan().SequenceEqual("sentinel"u8));
        // Measuring and emitting use separate font instances; both initial UVS parses are charged.
        var uvs=new FlowDocument(limits:new(MaxWork:1500000));uvs.AddFont("Owned UVS",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf")));
        Reject(()=>uvs.AddShapedParagraph("一\U000E0101",new(1)).Build());
        var many=Flow(new(500,60,5,5,5,5)).AddShapedParagraph(new string('A',1100),new(1,.1,After:0)).Build();Yes(many.Lines.Count==2&&many.Lines[0].Text.Length==1024&&Rejoin(many).Length==1100);
        using(var mr=Open(many.Package))_=PdfExporter.Build(mr);
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/SinglePosition/single1.ttf"));var table=Enumerable.Range(0,BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(4))).Select(i=>12+16*i).Single(i=>Encoding.ASCII.GetString(bytes,i,4)=="GPOS");var gpos=bytes.AsSpan((int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(table+8)),(int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(table+12))).ToArray();var lookup=BinaryPrimitives.ReadUInt16BigEndian(gpos.AsSpan(8));lookup+=BinaryPrimitives.ReadUInt16BigEndian(gpos.AsSpan(lookup+2));var sub=lookup+BinaryPrimitives.ReadUInt16BigEndian(gpos.AsSpan(lookup+6));
        BinaryPrimitives.WriteInt16BigEndian(gpos.AsSpan(sub+10),-700);var negative=new FlowDocument();negative.AddFont("Owned negative advance",FourthTests.WithTable(bytes,"GPOS",gpos));Reject(()=>negative.AddShapedParagraph("A",new(1)).Build());
    }
    static void LookupBudget()
    {
        var f=SfntFont.Load(Latin());var old=f.ShapeSimpleHorizontal("AV office",8);var bounded=f.ShapeSimpleHorizontal("AV office",8,"latn",1000000,out var used);Yes(used>0&&old.Glyphs.SequenceEqual(bounded.Glyphs)&&old.Advance==bounded.Advance);
        Yes(f.ShapeSimpleHorizontal("AV office",8,"latn",used,out var exact).Glyphs.SequenceEqual(old.Glyphs)&&exact==used);Reject(()=>f.ShapeSimpleHorizontal("AV office",8,"latn",used-1,out _));Reject(()=>f.ShapeSimpleHorizontal("A",8,"latn",-1,out _));Reject(()=>f.ShapeSimpleHorizontal("A",8,"latn",1000001,out _));
    }
    static void Documents()
    {
        var f=Flow();var chinese=f.AddFont("OFL CJK",Cjk());f.SetHeaderFooter(new("中文表单",chinese,3));var text=string.Join('\n',Enumerable.Repeat("AV office Toto AVA",7));
        f.AddShapedParagraph(text,new(1,8,FirstLineIndent:4,After:2,Alignment:FlowAlignment.Center,OrphanLines:2,WidowLines:2,Color:new(40,80,160,211)));
        const string cjk="中文表单测试。中文排版测试。中文表单测试。";f.AddShapedParagraph(cjk,new(chinese,5,Alignment:FlowAlignment.Right),"hani");var r=f.Build();Yes(r.PageCount>=3);
        var dir=Path.Combine(ThirdTests.AssetDirectory,"shaped-flow");Directory.CreateDirectory(dir);r.Package.Write(Path.Combine(dir,"source.ofd"),true);File.WriteAllText(Path.Combine(dir,"flow.json"),JsonSerializer.Serialize(new{r.PageCount,r.Lines,r.PageTexts,LatinSource=text,CjkSource=cjk}),new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir,"latin.txt"),text,new UTF8Encoding(false));File.WriteAllText(Path.Combine(dir,"chinese.txt"),cjk,new UTF8Encoding(false));
        using var reader=Open(r.Package);File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(reader));
        var edited=new OfdEditor(reader,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(reader,Pages:[1])]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);Yes(mr.GetPageCount()==2);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));
    }
}
