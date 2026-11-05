using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
internal static class UnpaintedTextTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Unpainted text preserves source Unicode and produces no native PDF or SVG glyph ink",NoInk),
        ("Unpainted text still validates font position mapping syntax and bounded glyph input",Invalid),
        ("Unpainted text SVG byte and work limits fail before writing caller output",Budgets),
        ("Chinese image-backed unpainted text survives nested composite template edit and merge",Documents)
    ];
    static readonly XNamespace O=OfdXml.Namespace,S="http://www.w3.org/2000/svg";
    static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static void Yes(bool b){if(!b)throw new Exception("Unpainted text assertion failed");}
    static void Same(byte[] a,byte[] b){if(!a.AsSpan().SequenceEqual(b))throw new Exception("Unpainted text changed pixels");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException or FormatException){return;}throw new Exception("Expected unpainted text refusal");}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    internal static OfdPackageBuilder Single(int direction=0,int reading=0)
    {
        var d=new FixedDocumentBuilder(new("unpainted212",CreationDate:new(2026,11,5)),new(0,0,60,40));var f=d.AddEmbeddedFont("Owned OFL CJK",Font);d.AddPage().AddOrientedPaintedText("中文A",new(5,5,45,25),f,6,direction,false,false,x:5,y:12,style:new(Alpha:255,FillColor:new([200,20,60]),LineWidth:0),horizontalScale:.8);return Mutate(d.BuildPackage(),e=>e.SetAttributeValue("ReadDirection",reading));
    }
    static OfdPackageBuilder Mutate(OfdPackageBuilder source,Action<XElement> change)
    {
        using var m=new MemoryStream();source.Write(m);m.Position=0;using var z=new ZipArchive(m,ZipArchiveMode.Read);var p=new OfdPackageBuilder();foreach(var e in z.Entries){using var s=e.Open();using var b=new MemoryStream();s.CopyTo(b);var data=b.ToArray();if(e.FullName.EndsWith(".xml",StringComparison.Ordinal)){var x=XDocument.Parse(Encoding.UTF8.GetString(data));foreach(var t in x.Descendants(O+"TextObject"))change(t);p.AddXml(e.FullName,x);}else p.AddPart(e.FullName,data);}return p;
    }
    static void NoInk()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"unpainted-text");Directory.CreateDirectory(dir);
        foreach(var angle in new[]{0,90,180,270})
        {
            var p=Single(angle,angle);p.Write(Path.Combine(dir,$"blank-{angle}.ofd"),overwrite:true);using var r=Open(p);Yes(string.Concat(r.GetPage(1).TextObjects.Single().Codes.Select(c=>c.Text))=="中文A");Yes(PageRasterizer.Render(r,1,120,80).All(b=>b==255));var pdf=PdfExporter.Build(r);Yes(pdf.Length>1000);var svg=XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2))));var source=svg.Descendants().Single(e=>(string?)e.Attribute("data-ofd-source-text")=="中文A");Yes(!source.Elements().Any());Yes(!svg.Descendants(S+"use").Any());Yes(!Encoding.Latin1.GetString(pdf).Contains("/Subtype /Form",StringComparison.Ordinal));
        }
    }
    static void Invalid()
    {
        foreach(var kind in new[]{"font","size","hscale","direction","reading","boolean","attribute","mapping","child"})
        {
            using var r=Open(Mutate(Single(),t=>{switch(kind){case"font":t.SetAttributeValue("Font",999999);break;case"size":t.SetAttributeValue("Size",0);break;case"hscale":t.SetAttributeValue("HScale",0);break;case"direction":t.SetAttributeValue("CharDirection",45);break;case"reading":t.SetAttributeValue("ReadDirection",45);break;case"boolean":t.SetAttributeValue("Fill","FALSE!");break;case"attribute":t.SetAttributeValue("Unknown",1);break;case"mapping":t.AddFirst(OfdXml.Element("CGTransform",new XAttribute("CodePosition",0),new XAttribute("CodeCount",99),new XAttribute("GlyphCount",1),OfdXml.Element("Glyphs",1)));break;case"child":t.Add(OfdXml.Element("Unknown"));break;}}));Reject(()=>PdfExporter.Build(r));Reject(()=>SvgPageExporter.Build(r,1));
        }
        using var many=Open(Mutate(Single(),t=>{var c=t.Element(O+"TextCode")!;c.Value=new string('A',16385);c.SetAttributeValue("DeltaX","g 16384 0");}));Reject(()=>PdfExporter.Build(many));Reject(()=>SvgPageExporter.Build(many,1));
    }
    static void Budgets()
    {
        using var r=Open(Single());foreach(var o in new[]{new SvgPageOptions(MaxOutputBytes:128),new SvgPageOptions(){MaxWork=1}}){using var s=new MemoryStream();s.Write([7,8]);s.Position=1;Reject(()=>SvgPageExporter.Write(r,1,s,o));Yes(s.Position==1&&s.ToArray().SequenceEqual(new byte[]{7,8}));}
    }
    static OfdPackageBuilder Mixed(bool control)
    {
        var d=new FixedDocumentBuilder(new("unpainted-form212",Title:"中文表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var f=d.AddEmbeddedFont("Owned OFL CJK",Font);var rgba=Enumerable.Range(0,24).SelectMany(i=>new byte[]{(byte)(20+i*7),(byte)(220-i*5),(byte)(80+i*3),255}).ToArray();var image=d.AddEncodedImage(PngEncoder.EncodeRgba(6,4,rgba),"PNG");
        var leaf=d.AddComposite(30,15,b=>{b.AddPath(PathData.Parse("M 0 0 L 30 0 L 30 15 L 0 15 C"),new(0,0,30,15),false,true,fillColor:new(240,230,210));if(!control)b.AddPaintedText("中文C",new(1,1,28,12),f,4,false,false,y:8);});var outer=d.AddComposite(30,15,b=>b.AddComposite(leaf,new(0,0,30,15)));
        var t=d.AddTemplate();t.AddText("中文表单",new(5,2,65,10),f,5,y:7);if(!control)t.AddPaintedText("中文B",new(5,12,55,12),f,5,false,false,y:8);
        for(var i=0;i<2;i++)
        {var p=d.AddPage().UseTemplate(t.Id);p.AddImage(image,new(5,15,50,30));p.AddComposite(outer,new(45,40,30,15));if(!control)p.AddOrientedPaintedText("中文A",new(5,15,50,30),f,6,i*90,false,false,x:5,y:12,style:new(Transform:new(1,.1,-.1,1,1,1),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 40 0 L 40 24 L 0 24 C"))),horizontalScale:.8);p.AddText("AB",new(5,47,25,10),f,5,y:7);}
        return d.BuildPackage();
    }
    static void Documents()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"unpainted-text");Directory.CreateDirectory(dir);foreach(var control in new[]{false,true})Mixed(control).Write(Path.Combine(dir,control?"control.ofd":"source.ofd"),overwrite:true);
        using var a=Open(Mixed(false));using var c=Open(Mixed(true));using var ar=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var cr=Open(new OfdEditor(c,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var am=Open(OfdMerger.Build([new(a),new(ar)]));using var cm=Open(OfdMerger.Build([new(c),new(cr)]));foreach(var(left,right)in new[]{(a,c),(ar,cr),(am,cm)}){for(var i=1;i<=left.GetPageCount();i++)Same(PageRasterizer.Render(left,i,160,120),PageRasterizer.Render(right,i,160,120));_=PdfExporter.Build(left);_=SvgPageExporter.Build(left,1);}
    }
}
