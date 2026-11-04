using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;

internal static class NinetyThirdTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("SVG is real local vector XML with outlined CJK and decoded embedded PNG",Structure),
        ("SVG Java rounded density and nonzero page origin retain source geometry",Coordinates),
        ("SVG empty glyphs and shared font outlines retain source Unicode metadata",Spaces),
        ("SVG solid strokes normalize odd dash cycles and retain two factor alpha",Stroke),
        ("SVG filled clip unions and intersections keep declared coordinate frames",Clipping),
        ("SVG unsupported controls malformed deltas and hidden unknown properties refuse",Unsupported),
        ("SVG output quotas leave caller streams and existing paths untouched",Atomic),
        ("SVG dimensions documents permissions signatures and payload controls refuse",DocumentControls),
        ("SVG image aliases validate declared formats before cache reuse",ImageAlias),
        ("SVG edited rotated and merged CJK pages remain actual vector documents",Editing),
        ("Self generated Chinese SVG OFD PDF and image fixtures are written",Workflow)
    ];
    private static readonly XNamespace N="http://www.w3.org/2000/svg",O=OfdXml.Namespace,X="http://www.w3.org/1999/xlink";
    private static readonly byte[] Pixels=[255,0,0,255,0,255,0,128,0,0,255,255,255,255,0,0];
    private static readonly byte[] Font=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static PathData Rect=>PathData.Parse("M 0 0 L 25 0 L 25 12 L 0 12 C");
    private static OfdPackageBuilder Source(Box? physical=null,bool image=true,bool spaces=false,GraphicStyle? pen=null,ClipSet? clip=null)
    {
        var b=physical??new Box(0,0,100,60);var d=new FixedDocumentBuilder(new("svg93",Title:"Owned <script> literal & text",CreationDate:new(2026,10,31)),b);var f=d.AddEmbeddedFont("Owned OFL CJK",Font);var p=d.AddPage();
        p.AddPath(Rect,new(b.X+5,b.Y+5,25,12),stroke:pen!=null,fill:true,fillColor:new(235,245,255),style:pen??new(Clips:clip));
        p.AddText(spaces?"A 中文 A":"中文测试",new(b.X+7,b.Y+20,50,10),f,4,y:5,style:new(FillColor:new([0,40,100])));
        if(image){var id=d.AddRgbaImage(2,2,Pixels);p.AddImage(id,new(b.X+60,b.Y+5,20,20));}
        return d.BuildPackage();
    }
    private static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    private static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b)));
    private static OfdReader Rewrite(Func<string,XElement,XElement> change)
    {
        using var raw=new MemoryStream(Bytes(Source()));using var input=new ZipArchive(raw,ZipArchiveMode.Read);var output=new MemoryStream();
        using(var z=new ZipArchive(output,ZipArchiveMode.Create,true))foreach(var e in input.Entries){using var r=e.Open();using var m=new MemoryStream();r.CopyTo(m);var data=m.ToArray();if(e.FullName.EndsWith(".xml",StringComparison.Ordinal))data=Encoding.UTF8.GetBytes(change(e.FullName,XElement.Parse(Encoding.UTF8.GetString(data))).ToString(SaveOptions.DisableFormatting));using var t=z.CreateEntry(e.FullName).Open();t.Write(data);}output.Position=0;return OfdReader.Open(output);
    }
    private static XElement Svg(OfdReader r,SvgPageOptions? o=null,int page=1)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,page,o)));
    private static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    private static void Yes(bool value){if(!value)throw new Exception("SVG assertion failed");}
    private static void Refuse(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or IOException or InvalidOperationException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected explicit refusal");}
    private static void Structure()
    {
        using var r=Open(Source());var svg=Svg(r,new(PixelsPerMillimeter:2));Eq(N+"svg",svg.Name);Eq("200",(string?)svg.Attribute("width"));Eq("120",(string?)svg.Attribute("height"));Eq(0,svg.Descendants(N+"text").Count());Eq("中文测试",svg.Descendants(N+"g").Single(e=>e.Attribute("data-ofd-source-text")!=null).Attribute("data-ofd-source-text")!.Value);Yes(svg.Descendants(N+"path").Count()>1);var image=svg.Descendants(N+"image").Single();var uri=(string)image.Attribute(X+"href")!;Yes(uri.StartsWith("data:image/png;base64,",StringComparison.Ordinal));var decoded=Ofdrw.Imaging.PngImage.Decode(Convert.FromBase64String(uri.Split(',')[1]));Yes(decoded.Rgba.SequenceEqual(Pixels));Yes(svg.Value.Contains("SIL Open Font License",StringComparison.Ordinal));Yes(!svg.Descendants().Any(e=>e.Name.LocalName is "script"or"foreignObject"or"a"));Yes(svg.Element(N+"title")!.Value.Contains("<script>",StringComparison.Ordinal));
        var ids=svg.Descendants().Attributes("id").Select(a=>a.Value).ToHashSet();foreach(var href in svg.Descendants().Attributes(X+"href").Where(a=>a.Value.StartsWith('#')))Yes(ids.Contains(href.Value[1..]));
    }
    private static void Coordinates()
    {
        using var r=Open(Source(new(10,20,100,60)));var svg=Svg(r,new(PixelsPerMillimeter:2));Eq("0 0 200 120",(string?)svg.Attribute("viewBox"));Eq("matrix(2 0 0 2 -20 -40)",(string?)svg.Elements(N+"g").Single().Attribute("transform"));Yes(svg.Descendants(N+"rect").Any(e=>(string?)e.Attribute("x")=="10"&&(string?)e.Attribute("y")=="20"&&(string?)e.Attribute("width")=="100"));
        var d=new FixedDocumentBuilder(new("round93"),new(0,0,3,2));d.AddPage();using var tiny=Open(d.BuildPackage());var rounded=Svg(tiny,new(PixelsPerMillimeter:.5));Eq("2",(string?)rounded.Attribute("width"));Eq("1",(string?)rounded.Attribute("height"));
    }
    private static void Spaces(){using var r=Open(Source(image:false,spaces:true));var a=Svg(r,new(PixelsPerMillimeter:2));var b=Svg(r,new(PixelsPerMillimeter:2));Eq(a.ToString(SaveOptions.DisableFormatting),b.ToString(SaveOptions.DisableFormatting));Eq("A 中文 A",a.Descendants(N+"g").Single(e=>e.Attribute("data-ofd-source-text")!=null).Attribute("data-ofd-source-text")!.Value);Eq(4,a.Descendants(N+"use").Count());}
    private static void Stroke()
    {
        using var r=Open(Source(image:false,pen:new(LineWidth:.6,Alpha:128,FillColor:new([10,20,30],alpha:128),StrokeColor:new([50,60,70])){DashPattern=[3,1,2],DashOffset=-1}));var a=Svg(r,new(PixelsPerMillimeter:2));var p=a.Descendants(N+"path").Single(e=>e.Attribute("stroke-dasharray")!=null);Eq("3 1 2 3 1 2",(string?)p.Attribute("stroke-dasharray"));Eq("11",(string?)p.Attribute("stroke-dashoffset"));Eq(128d*128/65025,double.Parse(p.Attribute("fill-opacity")!.Value,System.Globalization.CultureInfo.InvariantCulture));
        using var hair=Open(Source(image:false,pen:new(LineWidth:0)));Refuse(()=>Svg(hair));
    }
    private static ClipSet Clip(bool transform=true,bool stroke=false)
    {
        var clips=Enumerable.Range(0,2).Select(i=>OfdXml.Element("Clip",
            Enumerable.Range(0,2).Select(j=>OfdXml.Element("Area",new XAttribute("CTM",$"1 0 0 1 {i+j} 0"),
                OfdXml.Element("Path",new XAttribute("Stroke",stroke),new XAttribute("Fill",true),
                    OfdXml.Element("AbbreviatedData","M 0 0 L 10 0 L 10 10 L 0 10 C"))))));
        return new(OfdXml.Element("Clips",new XAttribute("TransFlag",transform),clips));
    }
    private static void Clipping(){using var r=Open(Source(image:false,clip:Clip()));var svg=Svg(r,new(PixelsPerMillimeter:2));Eq(2,svg.Descendants(N+"mask").Count());Yes(svg.Descendants(N+"mask").All(e=>(string?)e.Attribute("maskContentUnits")=="userSpaceOnUse"));using var bad=Open(Source(image:false,clip:Clip(stroke:true)));Refuse(()=>Svg(bad));}
    private static void Unsupported()
    {
        using var unknown=Rewrite((name,x)=>{if(name.EndsWith("Content.xml",StringComparison.Ordinal))x.Descendants(O+"PathObject").First().Add(OfdXml.Element("Shadow"));return x;});Refuse(()=>Svg(unknown));
        using var missing=Rewrite((name,x)=>{if(name.EndsWith("Content.xml",StringComparison.Ordinal))foreach(var t in x.Descendants(O+"TextCode")){t.Attribute("DeltaX")?.Remove();t.Attribute("DeltaY")?.Remove();}return x;});Refuse(()=>Svg(missing));
        using var deltas=Rewrite((name,x)=>{if(name.EndsWith("Content.xml",StringComparison.Ordinal))foreach(var t in x.Descendants(O+"TextCode"))t.SetAttributeValue("DeltaX","g 0 1");return x;});Refuse(()=>Svg(deltas));
        using var stroked=Rewrite((name,x)=>{if(name.EndsWith("Content.xml",StringComparison.Ordinal))foreach(var t in x.Descendants(O+"TextObject")){t.SetAttributeValue("Stroke",true);t.SetAttributeValue("LineWidth",0);}return x;});Refuse(()=>Svg(stroked));
    }
    private static void Atomic()
    {
        using var r=Open(Source());using var stream=new MemoryStream();stream.Write([1,2,3]);stream.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,stream,new(MaxOutputBytes:128)));Yes(stream.ToArray().SequenceEqual(new byte[]{1,2,3}));Eq(1L,stream.Position);
        var p=Path.Combine(ThirdTests.AssetDirectory,"existing93.svg");Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(p,[7,8]);Refuse(()=>SvgPageExporter.Write(r,1,p));Yes(File.ReadAllBytes(p).SequenceEqual(new byte[]{7,8}));
        Refuse(()=>Svg(r,new(MaxOutputBytes:0)));Refuse(()=>Svg(r,new(PixelsPerMillimeter:1000)));Refuse(()=>Svg(r,new(PixelsPerMillimeter:.001)));Refuse(()=>Svg(r,page:0));Refuse(()=>Svg(r,page:2));Refuse(()=>Svg(r,new(DocumentIndex:-1)));
    }
    private static void DocumentControls()
    {
        using var signed=Rewrite((name,x)=>{if(name=="OFD.xml")x.Element(O+"DocBody")!.Add(OfdXml.Element("Signatures","Signatures.xml"));return x;});Refuse(()=>Svg(signed));
        using var permission=Rewrite((name,x)=>{if(name.EndsWith("Document.xml",StringComparison.Ordinal))x.Add(OfdXml.Element("Permissions",OfdXml.Element("Export",false)));return x;});Refuse(()=>Svg(permission));
        using var payload=Rewrite((name,x)=>{if(name.EndsWith("Document.xml",StringComparison.Ordinal))x.Add(OfdXml.Element("Attachments","Attachments.xml"));return x;});Refuse(()=>Svg(payload));
    }
    private static void ImageAlias(){using var wrong=Rewrite((name,x)=>{if(name.EndsWith("Res.xml",StringComparison.Ordinal))foreach(var m in x.Descendants(O+"MultiMedia"))m.SetAttributeValue("Format","JPEG");return x;});Refuse(()=>Svg(wrong));}
    private static void Editing()
    {
        using var source=Open(Source());var edit=new OfdEditor(source,modificationDate:new(2026,10,31));edit.DuplicatePage(1,2).RotatePage(2,90);using var changed=Open(edit.Build());var a=Svg(changed,new(PixelsPerMillimeter:2),2);Eq("120",(string?)a.Attribute("width"));Eq("200",(string?)a.Attribute("height"));var merged=OfdMerger.Build([new(source),new(changed)]);using var m=Open(merged);Eq(3,m.GetPageCount());var b=Svg(m,new(PixelsPerMillimeter:2),3);Eq("120",(string?)b.Attribute("width"));Eq("中文测试",b.Descendants(N+"g").Single(e=>e.Attribute("data-ofd-source-text")!=null).Attribute("data-ofd-source-text")!.Value);
    }
    private static void Workflow()
    {
        var d=Source();using var r=Open(d);var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);d.Write(Path.Combine(a,"svg-page.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(a,"svg-page.svg"),SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(a,"svg-page.pdf"),PdfExporter.Build(r));
    }
}
