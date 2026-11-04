using System.IO.Compression;
using System.Buffers.Binary;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class GlyphClusterPositionTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Collapsed glyph clusters apply both deltas by output ordinal and preserve Unicode",Collapsed),
        ("Collapsed and ordinary glyphs share one output ordinal",Mixed),
        ("Cluster output positioning preserves glyph directions horizontal scale and clip",Directions),
        ("Cluster output ordinal resets for each TextCode and preserves inherited explicit origins",Codes),
        ("Cross TextCode clusters and scalar halves refuse with bounded validation",CrossCode),
        ("Empty outlines consume positions and repeated deltas retain output ordinal",EmptyAndRepeated),
        ("Legacy16384 one-glyph mappings keep linear bounded TextCode ownership lookup",LinearOwnership),
        ("Collapsed glyph template block composite positions survive page editing and merge",Scopes)
    ];
    static void Eq(bool ok){if(!ok)throw new Exception("Glyph output ordinal/control mismatch");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException){return;}throw new Exception("Expected explicit cross-TextCode refusal");}
    static FixedDocumentBuilder New(byte[]? font=null){var d=new FixedDocumentBuilder(new("owned-cluster-position159"),new(0,0,90,80));d.AddEmbeddedFont("Owned synthetic",font??SyntheticFont.Create());return d;}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static OfdPackageBuilder Text(string text,int direction=0,bool maps=true,byte[]? font=null)
    {
        var d=New(font);var p=d.AddPage();p.AddPositionedText(text,new(5,5,75,65),new(1),5,new(20,25),maps?[12,13,14]:[12],maps?[2,7,9]:[2],charDirection:direction,horizontalScale:.75,style:new(Clips:ClipSet.Polygon(PathData.Parse("S 0 0 L 70 0 L 70 60 L 0 60 C"))));
        if(maps)p.SetLastTextGlyphTransforms([new(0,[1],2),new(2,[2],2)]);return d.BuildPackage();
    }
    static void Same(OfdPackageBuilder a,OfdPackageBuilder b)
    {using var x=Open(a);using var y=Open(b);Eq(PageRasterizer.Render(x,1,270,240).SequenceEqual(PageRasterizer.Render(y,1,270,240)));Eq(PdfExporter.Build(x).Length>500);}
    static void Collapsed(){var p=Text("AAAA");Same(p,Text("AB",maps:false));using var r=Open(p);Eq(string.Concat(r.GetPageText(1))=="AAAA");}
    static void Mixed()
    {
        var a=New();a.AddPage().AddPositionedText("AABBAB",new(5,5,80,60),new(1),5,new(5,20),[6,9,13,17,21],[1,2,-1,3,4]).SetLastTextGlyphTransforms([new(0,[2],2),new(2,[1],2)]);
        var b=New();b.AddPage().AddPositionedText("BAAB",new(5,5,80,60),new(1),5,new(5,20),[6,9,13],[1,2,-1]);Same(a.BuildPackage(),b.BuildPackage());
    }
    static void Directions(){foreach(var direction in new[]{0,90,180,270})Same(Text("AAAA",direction),Text("AB",direction,false));}
    static OfdPackageBuilder Rewrite(OfdPackageBuilder p,Action<XElement> change)
    {
        using var memory=new MemoryStream(Bytes(p),false);using var z=new ZipArchive(memory,ZipArchiveMode.Read);var result=new OfdPackageBuilder();
        foreach(var e in z.Entries){using var s=e.Open();using var b=new MemoryStream();s.CopyTo(b);if(e.FullName=="Doc_0/Pages/Page_0/Content.xml"){var xml=OfdXml.Parse(System.Text.Encoding.UTF8.GetString(b.ToArray()));change(xml.Descendants(OfdXml.Namespace+"TextObject").First());result.AddXml(e.FullName,xml);}else result.AddPart(e.FullName,b.ToArray());}return result;
    }
    static XElement Code(string value,string? x,string? y,string dx,string dy)=>OfdXml.Element("TextCode",x==null?null:new XAttribute("X",x),y==null?null:new XAttribute("Y",y),new XAttribute("DeltaX",dx),new XAttribute("DeltaY",dy),value);
    static void Codes()
    {
        var d=New();d.AddPage().AddText("AB",new(5,5,80,65),new(1),5);
        var a=Rewrite(d.BuildPackage(),t=>{t.RemoveNodes();t.Add(new OfdGlyphTransform(0,[2],2).ToXml(),new OfdGlyphTransform(2,[1],2).ToXml(),new OfdGlyphTransform(5,[2],2).ToXml(),Code("AA","5","15","5","0"),Code("BBA","30","25","9 17","2 6"),Code("","12","18","",""),Code("AAB",null,null,"7 19","1 4"));});
        var b=Rewrite(d.BuildPackage(),t=>{t.RemoveNodes();t.Add(Code("B","5","15","5","0"),Code("AA","30","25","9 17","2 6"),Code("","12","18","",""),Code("BB",null,null,"7 19","1 4"));});Same(a,b);
    }
    static void CrossCode()
    {
        var t=OfdXml.Element("TextObject",new OfdGlyphTransform(0,[1],2).ToXml(),Code("A","0","10","1","0"),Code("B","20","20","1","0"));Refuse(()=>TextGlyphMappings.Read(t,8));
        t=OfdXml.Element("TextObject",new OfdGlyphTransform(0,[1],2).ToXml(),Code("\ud83d","0","10","1","0"),Code("\ude00","20","20","1","0"));Refuse(()=>TextGlyphMappings.Read(t,8));
        var valid=OfdXml.Element("TextObject",new OfdGlyphTransform(0,[1],2).ToXml(),Code("AB","0","10","1","0"));long work=0;_=TextGlyphMappings.Read(valid,8,n=>work+=n);long billed=0;Refuse(()=>TextGlyphMappings.Read(valid,8,n=>{billed+=n;if(billed>=work)throw new InvalidDataException("caller-work");}));
    }
    static void EmptyAndRepeated()
    {
        var font=SyntheticFont.Create();var loca=SyntheticFont.TableOffset(font,"loca");SyntheticFont.Put32(font,loca+4,BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(loca+8)));Eq(Ofdrw.Font.SfntFont.Load(font).GetOutline(1).Commands.Count==0);Same(Text("AAAA",font:font),Text("AB",maps:false,font:font));
        OfdPackageBuilder Repeat(OfdPackageBuilder p)=>Rewrite(p,t=>{var code=t.Element(OfdXml.Namespace+"TextCode")!;code.SetAttributeValue("DeltaX","g 3 12");code.SetAttributeValue("DeltaY","g 3 2");});Same(Repeat(Text("AAAA")),Repeat(Text("AB",maps:false)));
    }
    static void LinearOwnership()
    {
        var t=OfdXml.Element("TextObject",Enumerable.Range(0,16384).Select(i=>new OfdGlyphTransform(i,[1]).ToXml()),Enumerable.Range(0,16384).Select(_=>OfdXml.Element("TextCode","A")));long work=0;Eq(TextGlyphMappings.Read(t,8,n=>work+=n).Count==16384);Eq(work<=1024*1024);
    }
    static OfdPackageBuilder Scoped(bool mapped)
    {
        var d=New();void Add(FixedPageBuilder p){p.AddText(mapped?"AAAA":"AB",new(0,0,40,20),new(1),5,y:10,advances:mapped?[6,9,13]:[6]);if(mapped)p.SetLastTextGlyphTransforms([new(0,[1],2),new(2,[2],2)]);}
        var t=d.AddTemplate();Add(t);var u=d.AddComposite(40,20,b=>{b.AddText(mapped?"AAAA":"AB",new(0,0,40,20),new(1),5,y:10,advances:mapped?[6,9,13]:[6]);if(mapped)b.SetLastTextGlyphTransforms([new(0,[1],2),new(2,[2],2)]);});
        d.AddPage().UseTemplate(t.Id).AddComposite(u,new(25,35,40,20)).AddBlock(b=>{b.AddText(mapped?"AAAA":"AB",new(10,55,40,20),new(1),5,y:10,advances:mapped?[6,9,13]:[6]);if(mapped)b.SetLastTextGlyphTransforms([new(0,[1],2),new(2,[2],2)]);});return d.BuildPackage();
    }
    static void Scopes()
    {
        var source=Scoped(true);var control=Scoped(false);Same(source,control);using var a=Open(source);using var b=Open(control);var edited=new OfdEditor(a,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(1,90).Build();var expected=new OfdEditor(b,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(1,90).Build();Same(edited,expected);
        using var e=Open(edited);using var c=Open(expected);Same(OfdMerger.Build([new(e),new(a)]),OfdMerger.Build([new(c),new(b)]));
    }
}
