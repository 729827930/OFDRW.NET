using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class MonoColourMetadataTests
{
    internal static readonly (string,Action)[] Cases=[
        ("COLR0 CFF ordinary and layer glyph outlines retain control metrics and exact commands",Ordinary),
        ("COLR0 shared layer slices CPAL shared palettes and foreground indices are valid",Shared),
        ("COLR metadata limits malformed records and cached failures precede ordinary outlines",Malformed),
        ("ordinary glyf composites work but color base components and appearance tables refuse",Components),
        ("ordinary COLR font text survives template vector clipping scale page edit and merge",Editing),
        ("color GIDs reached by character or CGTransform refuse without partial SVG PDF output",Refusals),
        ("Chinese ordinary glyph COLR metadata source control and color rejection fixtures",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static string FontPath(bool control=false)=>Path.Combine(AppContext.BaseDirectory,"Fixtures/MonoColourMetadata/OfdrwMonoMetadata-"+(control?"Control":"Regular")+".otf");
    static void Yes(bool b){if(!b)throw new Exception("Monochrome color metadata mismatch");}
    static Exception Refuse(Action a){try{a();}catch(Exception e)when(e is NotSupportedException or InvalidDataException){return e;}throw new Exception("Expected unsupported or malformed color declaration");}
    static bool Same(GlyphOutline a,GlyphOutline b)=>a.DecodingWork==b.DecodingWork&&a.Commands.Count==b.Commands.Count&&a.Commands.Zip(b.Commands).All(p=>p.First.Operator==p.Second.Operator&&p.First.Values.SequenceEqual(p.Second.Values));
    static byte[] Colr(ushort color=3,bool shared=false)
    {
        var n=shared?2:1;var b=new byte[14+6*n+8];SyntheticFont.Put16(b,2,n);SyntheticFont.Put32(b,4,14);SyntheticFont.Put32(b,8,(uint)(14+6*n));SyntheticFont.Put16(b,12,2);
        for(var i=0;i<n;i++){SyntheticFont.Put16(b,14+i*6,color+i);SyntheticFont.Put16(b,18+i*6,2);}
        SyntheticFont.Put16(b,14+6*n,1);SyntheticFont.Put16(b,16+6*n,65535);SyntheticFont.Put16(b,18+6*n,2);SyntheticFont.Put16(b,20+6*n,1);return b;
    }
    static byte[] Cpal(bool shared=false)
    {var n=shared?2:1;var b=new byte[12+n*2+8];SyntheticFont.Put16(b,2,2);SyntheticFont.Put16(b,4,n);SyntheticFont.Put16(b,6,2);SyntheticFont.Put32(b,8,(uint)(12+n*2));b[^1]=255;return b;}
    static byte[] Pair(byte[]? input=null,byte[]? colr=null,byte[]? cpal=null)=>FourthTests.WithTable(FourthTests.WithTable(input??SyntheticFont.Create(),"COLR",colr??Colr()),"CPAL",cpal??Cpal());
    static void Ordinary()
    {
        var f=SfntFont.Load(File.ReadAllBytes(FontPath()));var c=SfntFont.Load(File.ReadAllBytes(FontPath(true)));var color=f.GetGlyphId('中');Yes(f.IsCff&&f.GlyphCount==757&&color==c.GetGlyphId('中'));
        for(ushort id=0;id<f.GlyphCount;id++){Yes(f.GetGlyphMetrics(id)==c.GetGlyphMetrics(id));if(id==color){Refuse(()=>f.GetOutline(id));continue;}Yes(Same(f.GetOutline(id),c.GetOutline(id)));}
        Yes(f.GetOutline(f.GetGlyphId('文')).Commands.Count>0&&f.GetOutline(f.GetGlyphId('A')).Commands.Count>0);
        Parallel.For(0,32,_=>Yes(Same(f.GetOutline(1),c.GetOutline(1))));
    }
    static void Shared()
    {var f=SfntFont.Load(Pair(colr:Colr(shared:true),cpal:Cpal(true)));var plain=SfntFont.Load(SyntheticFont.Create());Yes(Same(f.GetOutline(1),plain.GetOutline(1)));Yes(Same(f.GetOutline(2),plain.GetOutline(2)));Refuse(()=>f.GetOutline(3));Refuse(()=>f.GetOutline(4));}
    static void Malformed()
    {
        var bad=new List<byte[]> {FourthTests.WithTable(SyntheticFont.Create(),"COLR",Colr()),FourthTests.WithTable(SyntheticFont.Create(),"CPAL",Cpal()),Pair(colr:[0]),Pair(cpal:[0])};
        void C(int at,int value,bool wide=false,bool shared=false){var b=Colr(shared:shared);if(wide)SyntheticFont.Put32(b,at,(uint)value);else SyntheticFont.Put16(b,at,value);bad.Add(Pair(colr:b));}
        void P(int at,int value,bool wide=false){var b=Cpal();if(wide)SyntheticFont.Put32(b,at,(uint)value);else SyntheticFont.Put16(b,at,value);bad.Add(Pair(cpal:b));}
        C(0,1);P(0,1);C(2,0);C(2,16385);P(4,257);P(2,4097);P(2,0);C(4,13,true);C(4,int.MaxValue,true);C(8,14,true);P(8,12,true);P(8,int.MaxValue,true);P(12,1);C(14,5);C(16,2);C(18,0);C(18,3);C(20,5);C(22,2);C(20,2,shared:true); // unsorted duplicate base
        foreach(var bytes in bad)
        {var f=SfntFont.Load(bytes);Yes(f.GetGlyphMetrics(1).AdvanceWidth>0);var e=Refuse(()=>f.GetOutline(1));Yes(ReferenceEquals(e,Refuse(()=>f.GetOutline(2))));}
        var outside=Pair();Refuse(()=>SfntFont.Load(outside,new(MaxBytes:outside.Length-1)));
    }
    static byte[] Composite(ushort child)
    {var b=SyntheticFont.Create();var at=SyntheticFont.TableOffset(b,"glyf")+36;Array.Clear(b,at,36);SyntheticFont.Put16(b,at,-1);SyntheticFont.Put16(b,at+6,500);SyntheticFont.Put16(b,at+8,700);SyntheticFont.Put16(b,at+10,3);SyntheticFont.Put16(b,at+12,child);return b;}
    static void Components()
    {
        var ordinary=Composite(2);Yes(Same(SfntFont.Load(Pair(ordinary)).GetOutline(1),SfntFont.Load(ordinary).GetOutline(1)));Refuse(()=>SfntFont.Load(Pair(Composite(3))).GetOutline(1));
        foreach(var tag in new[]{"fvar","CFF2","SVG ","CBDT","CBLC","sbix","EBDT","EBLC","EBSC"})Refuse(()=>SfntFont.Load(FourthTests.WithTable(Pair(),tag,[0])).GetOutline(1));
        var mutated=Pair();var f=SfntFont.Load(mutated);mutated[SyntheticFont.TableOffset(mutated,"COLR")+14]=255;Yes(f.GetOutline(1).Commands.Count>0);
    }
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static FixedDocumentBuilder Document(bool control=false,bool color=false)
    {
        var d=new FixedDocumentBuilder(new("413c4131db094fd78a40e31e34ebd175",Title:"普通字形 Font metadata",CreationDate:new(2026,11,4)),new(0,0,100,80));var font=d.AddEmbeddedFont("OfdrwMonoMetadata",File.ReadAllBytes(FontPath(control)));
        var t=d.AddTemplate("普通字形",new(0,0,100,80));t.AddText("表单测试 Font",new(5,5,90,12),font,4,x:1,y:7);
        var vector=d.AddComposite(48,18,c=>c.AddText("文字 AB",new(0,0,48,18),font,5,x:1,y:9,horizontalScale:.8));
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(t.Id);p.AddText(color?"中":"测试文字 Mono",new(5,24,90,15),font,5,x:1,y:9,style:new(FillColor:new([30,110,180]),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 85 0 L 85 14 L 0 14 C"))));p.AddComposite(vector,new(5,46,48,18));if(i==1)p.AddText("文A",new(75,42,15,24),font,4,x:1,y:8,style:new(Transform:new(0,1,-1,0,12,0)));}
        return d;
    }
    static void Editing()
    {
        using var r=Open(Document().BuildPackage());using var c=Open(Document(true).BuildPackage());for(var page=1;page<=2;page++){Yes(PageRasterizer.Render(r,page,200,160).SequenceEqual(PageRasterizer.Render(c,page,200,160)));Yes(SvgPageExporter.Build(r,page).SequenceEqual(SvgPageExporter.Build(c,page)));}_=PdfExporter.Build(r);
        using var edited=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merged=Open(OfdMerger.Build([new(r),new(edited)]));Yes(merged.GetPageCount()==5);for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(r,page,200,160).SequenceEqual(PageRasterizer.Render(merged,page,200,160)));_=PdfExporter.Build(merged);_=SvgPageExporter.Build(merged,5);
    }
    static OfdPackageBuilder Mapping()
    {using var r=Open(Document().BuildPackage());var p=new OfdPackageBuilder();var gid=SfntFont.Load(File.ReadAllBytes(FontPath())).GetGlyphId('中');foreach(var name in r.Parts){if(name==r.GetPagePath(1)){var x=r.ReadXmlPart(name);x.Descendants(O+"TextObject").First().AddFirst(OfdXml.Element("CGTransform",new XAttribute("CodePosition",0),new XAttribute("CodeCount",1),new XAttribute("GlyphCount",1),OfdXml.Element("Glyphs",gid)));p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));}return p;}
    static void Refusals()
    {foreach(var p in new[]{Document(color:true).BuildPackage(),Mapping()}){using var r=Open(p);Refuse(()=>PageRasterizer.Render(r,1,200,160));Refuse(()=>PdfExporter.Build(r));Refuse(()=>SvgPageExporter.Build(r,1));using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));output.Position=1;Refuse(()=>PdfExporter.Write(r,output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));}}
    static void Fixture()
    {var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);Document().BuildPackage().Write(Path.Combine(folder,"mono-colour-font.ofd"),overwrite:true);Document(true).BuildPackage().Write(Path.Combine(folder,"mono-colour-font-control.ofd"),overwrite:true);Document(color:true).BuildPackage().Write(Path.Combine(folder,"mono-colour-font-refused.ofd"),overwrite:true);Mapping().Write(Path.Combine(folder,"mono-colour-font-mapping-refused.ofd"),overwrite:true);using var r=Open(Document().BuildPackage());File.WriteAllBytes(Path.Combine(folder,"mono-colour-font.pdf"),PdfExporter.Build(r));File.WriteAllBytes(Path.Combine(folder,"mono-colour-font.svg"),SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,"mono-colour-font.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,1,200,160)));}
}
