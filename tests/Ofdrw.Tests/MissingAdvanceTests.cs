using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml.Linq;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class MissingAdvanceTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Missing and empty DeltaX use embedded horizontal widths with explicit Y deltas",Natural),
        ("Explicit zero and repeated X deltas retain their declared geometry",Explicit),
        ("Automatic advances use previous output glyph after collapsed clusters",Clusters),
        ("Automatic advance resets per TextCode and preserves explicit origin inheritance",Codes),
        ("Automatic X advance precedes HScale and all glyph directions",Directions),
        ("Zero-width and empty glyphs preserve pinned one-em fallback and next position",EmptyGlyph),
        ("Natural Chinese text templates composites clips and edit merge remain usable",Scenes),
        ("Missing X advances apply to text clips and reject numerically stalled positions",ClipsAndNumeric),
        ("SVG admits missing deltas with identical explicit-control vector geometry",Svg),
        ("Declared defaults remain unchanged and unknown advance modes fail atomically",Defaults)
    ];
    static void Eq(bool ok){if(!ok)throw new Exception("Missing DeltaX font-width/control mismatch");}
    static byte[] Font=>SyntheticFont.Create();
    static FixedDocumentBuilder New(byte[]? font=null){var d=new FixedDocumentBuilder(new("owned-natural-advance162",Title:"中文表单"),new(0,0,100,80));d.AddEmbeddedFont("Owned text",font??Font);return d;}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static byte[] Render(OfdReader r,int page,int width,int height)=>PageRasterizer.RenderWithOptions(r,page,width,height,new(){TextAdvances=TextAdvanceMode.FontMetrics});
    static byte[] Pdf(OfdReader r)=>PdfExporter.BuildWithOptions(r,new(){TextAdvances=TextAdvanceMode.FontMetrics});
    static byte[] Vector(OfdReader r,int page)=>SvgPageExporter.Build(r,page,new(){TextAdvances=TextAdvanceMode.FontMetrics});
    static OfdPackageBuilder Rewrite(OfdPackageBuilder source,Action<XElement> edit)
    {
        using var z=new ZipArchive(new MemoryStream(Bytes(source),false),ZipArchiveMode.Read);var p=new OfdPackageBuilder();
        foreach(var e in z.Entries){using var f=e.Open();using var b=new MemoryStream();f.CopyTo(b);if(e.FullName=="Doc_0/Pages/Page_0/Content.xml"){var x=OfdXml.Parse(System.Text.Encoding.UTF8.GetString(b.ToArray()));edit(x.Descendants(OfdXml.Namespace+"TextObject").First());p.AddXml(e.FullName,x);}else p.AddPart(e.FullName,b.ToArray());}return p;
    }
    static OfdPackageBuilder Text(string value="AB中😀",double[]? dx=null,double[]? dy=null,int direction=0,double horizontal=1,byte[]? font=null)
    {var d=New(font);d.AddPage().AddOrientedText(value,new(0,0,100,80),new(1),10,direction,x:10,y:25,advances:new double[Math.Max(0,value.EnumerateRunes().Count()-1)],horizontalScale:horizontal);return Rewrite(d.BuildPackage(),t=>{var c=t.Element(OfdXml.Namespace+"TextCode")!;c.SetAttributeValue("DeltaX",dx==null?null:string.Join(' ',dx.Select(OfdXml.Number)));c.SetAttributeValue("DeltaY",dy==null?null:string.Join(' ',dy.Select(OfdXml.Number)));});}
    static void Same(OfdPackageBuilder a,OfdPackageBuilder b,bool identicalPDF=true)
    {using var x=Open(a);using var y=Open(b);Eq(Render(x,1,400,320).SequenceEqual(Render(y,1,400,320)));var p=Pdf(x);var q=Pdf(y);Eq(!identicalPDF||p.SequenceEqual(q));}
    static void Natural()
    {
        var control=Text(dx:[6,7,10],dy:[1,-2,3]);var source=Text(dy:[1,-2,3]);Same(source,control);
        Same(Rewrite(source,t=>t.Element(OfdXml.Namespace+"TextCode")!.SetAttributeValue("DeltaX"," \t ")),control);
    }
    static void Explicit()
    {using var r=Open(Text(dx:[0]));using var n=Open(Text());Eq(!Render(r,1,400,320).SequenceEqual(Render(n,1,400,320)));Same(Text(dx:[6]),Text(dx:[6,6,6]));}
    static void Clusters()
    {
        var d=New();d.AddPage().AddText("ABCDAB",new(0,0,100,80),new(1),10,x:10,y:25).SetLastTextGlyphTransforms([new(0,[3],2),new(2,[2],2)]);
        Same(Rewrite(d.BuildPackage(),t=>t.Element(OfdXml.Namespace+"TextCode")!.SetAttributeValue("DeltaX",null)),Text("中BAB",[10,7,6]),false);
        var e=New();e.AddPage().AddText("AB",new(0,0,100,80),new(1),10,x:10,y:25).SetLastTextGlyphTransforms([new(0,[2,1],2)]);using var r=Open(Rewrite(e.BuildPackage(),t=>t.Element(OfdXml.Namespace+"TextCode")!.SetAttributeValue("DeltaX",null)));try{_=Render(r,1,400,320);}catch(NotSupportedException){return;}throw new Exception("Batch maps still require explicit DX");
    }
    static XElement Code(string value,double? x,double? y,string? dx=null)=>OfdXml.Element("TextCode",x==null?null:new XAttribute("X",OfdXml.Number(x.Value)),y==null?null:new XAttribute("Y",OfdXml.Number(y.Value)),dx==null?null:new XAttribute("DeltaX",dx),value);
    static void Codes()
    {
        var a=Rewrite(Text(),t=>{t.RemoveNodes();t.Add(Code("AB",10,20),Code("",30,40),Code("中😀",null,null),Code("AB",55,null,"0"));});
        var b=Rewrite(Text(),t=>{t.RemoveNodes();t.Add(Code("AB",10,20,"6"),Code("",30,40),Code("中😀",null,null,"10"),Code("AB",55,null,"0"));});Same(a,b);
    }
    static void Directions(){foreach(var direction in new[]{0,90,180,270})Same(Text(direction:direction,horizontal:.6),Text(dx:[6,7,10],direction:direction,horizontal:.6));}
    static void EmptyGlyph()
    {
        var f=Font;var h=SyntheticFont.TableOffset(f,"hmtx");SyntheticFont.Put16(f,h+4,0);var loca=SyntheticFont.TableOffset(f,"loca");SyntheticFont.Put32(f,loca+4,BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(loca+8)));
        Eq(SfntFont.Load(f).GetOutline(1).Commands.Count==0);Same(Text("AB",font:f),Text("AB",[10],font:f));
    }
    static OfdPackageBuilder Scene(bool control)
    {
        var font=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));var f=SfntFont.Load(font);var d=New(font);
        double[] DX(string text)=>f.Measure(text,4).Glyphs.SkipLast(1).Select(g=>g.Advance).ToArray();
        var t=d.AddTemplate();t.AddText("中文表单",new(5,2,90,15),new(1),4,x:2,y:8,advances:DX("中文表单"));var c=d.AddComposite(40,20,b=>b.AddText("中文测试 AB",new(0,0,40,20),new(1),4,x:2,y:8,advances:DX("中文测试 AB")));
        d.AddPage().UseTemplate(t.Id).AddComposite(c,new(10,25,60,30)).AddBlock(b=>b.AddText("项目编号 123",new(10,60,80,15),new(1),4,x:2,y:8,advances:DX("项目编号 123")));
        d.AddPage().AddText("内容说明 ABC",new(10,10,85,20),new(1),4,x:2,y:8,advances:DX("内容说明 ABC"));var p=d.BuildPackage();if(control)return p;
        using var z=new ZipArchive(new MemoryStream(Bytes(p),false),ZipArchiveMode.Read);p=new OfdPackageBuilder();foreach(var e in z.Entries){using var s=e.Open();using var b=new MemoryStream();s.CopyTo(b);if(e.FullName.EndsWith(".xml",StringComparison.Ordinal)){var x=OfdXml.Parse(Encoding.UTF8.GetString(b.ToArray()));foreach(var code in x.Descendants(OfdXml.Namespace+"TextCode"))code.SetAttributeValue("DeltaX",null);p.AddXml(e.FullName,x);}else p.AddPart(e.FullName,b.ToArray());}return p;
    }
    static void Scenes()
    {
        var a=Scene(false);var b=Scene(true);using var x=Open(a);using var y=Open(b);for(var p=1;p<=2;p++)Eq(Render(x,p,400,320).SequenceEqual(Render(y,p,400,320)));Eq(Pdf(x).SequenceEqual(Pdf(y)));
        using var e=Open(new OfdEditor(x,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(3,90).Build());Eq(e.GetPageCount()==3);_=Render(e,3,320,400);using var m=Open(OfdMerger.Build([new(x),new(e)]));Eq(m.GetPageCount()==5);_=Pdf(m);
        if(Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR")is{}dir){Directory.CreateDirectory(dir);File.WriteAllBytes(Path.Combine(dir,"natural-advance.ofd"),Bytes(a));File.WriteAllBytes(Path.Combine(dir,"natural-advance-control.ofd"),Bytes(b));}
    }
    static void ClipsAndNumeric()
    {
        OfdPackageBuilder Clip(bool control)
        {
            var d=New();var code=Code("AB",20,20,control?"6":null);var text=OfdXml.Element("Text",new XAttribute("Font",1),new XAttribute("Size",10),new XAttribute("HScale",.6),new XAttribute("CharDirection",90),new XAttribute("Stroke",false),new XAttribute("Fill",true),code);
            d.AddPage().AddPath(PathData.Parse("M 0 0 L 100 0 L 100 80 L 0 80 C"),new(0,0,100,80),false,true,fillColor:new(0,0,0),style:new(Clips:new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",text))))));return d.BuildPackage();
        }
        Same(Clip(false),Clip(true));
        var p=Rewrite(Text("AB"),t=>{t.SetAttributeValue("Size","0.0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000001");t.Element(OfdXml.Namespace+"TextCode")!.SetAttributeValue("X",100);});
        using var r=Open(p);foreach(var action in new Action[]{()=>Render(r,1,400,320),()=>Pdf(r)})
        {var refused=false;try{action();}catch(InvalidDataException e)when(e.Message.Contains("advance",StringComparison.OrdinalIgnoreCase)){refused=true;}Eq(refused);}
    }
    static void Svg()
    {
        using var a=Open(Text());using var b=Open(Text(dx:[6,7,10]));Eq(Vector(a,1).SequenceEqual(Vector(b,1)));
        using var empty=Open(Rewrite(Text(),t=>t.Element(OfdXml.Namespace+"TextCode")!.SetAttributeValue("DeltaX"," \t ")));Eq(Vector(empty,1).SequenceEqual(Vector(b,1)));
    }
    static void Defaults()
    {
        using var a=Open(Text());using var zero=Open(Text(dx:[0]));Eq(PageRasterizer.Render(a,1,400,320).SequenceEqual(PageRasterizer.Render(zero,1,400,320)));Eq(PdfExporter.Build(a).SequenceEqual(PdfExporter.Build(zero)));
        Eq(!PageRasterizer.Render(a,1,400,320).SequenceEqual(Render(a,1,400,320)));Eq(Pdf(a).SequenceEqual(PdfExporter.BuildWithOptions(a,new(){TextAdvances=TextAdvanceMode.FontMetrics})));
        Eq(Render(a,1,400,320).SequenceEqual(PageRasterizer.RenderAtPixelsPerMillimeterWithOptions(a,1,4,new(){TextAdvances=TextAdvanceMode.FontMetrics})));
        using var m=new MemoryStream();m.Write([7,8]);m.Position=1;
        foreach(var action in new Action[]{()=>PageRasterizer.RenderWithOptions(a,1,400,320,new(){TextAdvances=(TextAdvanceMode)77}),()=>PdfExporter.WriteWithOptions(a,m,new(){TextAdvances=(TextAdvanceMode)77}),()=>SvgPageExporter.Write(a,1,m,new(){TextAdvances=(TextAdvanceMode)77})})
        {var refused=false;try{action();}catch(ArgumentOutOfRangeException){refused=true;}Eq(refused);Eq(m.Position==1&&m.ToArray().SequenceEqual(new byte[]{7,8}));}
    }
}
