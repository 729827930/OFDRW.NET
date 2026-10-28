using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class ThirteenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("quarter-turn page rotation preserves all four boxes text templates and exact native pixels",Rotations),
        ("rotation composition inverse and nonzero crop order preserve exact world windows",CropOrder),
        ("whole-page overlay preserves above behind source-scene order and independent alpha colors",Overlay),
        ("overlay templates flatten to stable Body layers with fresh global resource and object IDs",Templates),
        ("rotated clipping normalizes both TransFlag modes under nonuniform shear without inverse",Clips),
        ("composition protects signed sources unsupported semantics inputs and output streams",Unsupported),
        ("composition expansion clip metadata and output budgets reject atomically",Bounds),
        ("composition uses resource role rather than filename extension for binary bytes",BinaryExtension),
        ("real composed CJK fixture supports metadata six-page editing and searchable PDF",Fixtures)
    ];
    private static OfdReader Source(string label="a")=>OfdReader.Open(Path.Combine(ThirdTests.AssetDirectory,$"edit-source-{label}.ofd"));
    private static OfdEditor Edit(OfdReader source,EditLimits? limits=null)=>new(source,modificationDate:new(2026,10,28),limits:limits);
    private static OfdReader Open(OfdPackageBuilder builder){using var buffer=new MemoryStream();builder.Write(buffer);buffer.Position=0;return OfdReader.Open(buffer);}
    private static OfdReader Mutate(OfdReader source,string path,Action<XElement> mutate)
    {var b=new OfdPackageBuilder();foreach(var name in source.Parts){if(name!=path)b.AddPart(name,source.ReadPart(name));else{var xml=source.ReadXmlPart(name);mutate(xml.Root!);b.AddXml(name,xml);}}return Open(b);}
    private static byte[] Turn(byte[] data,int width,int height,int degrees)
    {
        var output=new byte[data.Length];var ow=degrees==180?width:height;
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {var(xx,yy)=degrees switch{90=>(height-1-y,x),180=>(width-1-x,height-1-y),270=>(y,width-1-x),_=>(x,y)};for(var c=0;c<3;c++)output[(yy*ow+xx)*3+c]=data[(y*width+x)*3+c];}return output;
    }
    private static byte[] Window(byte[] data,int width,int x,int y,int w,int h)
    {var result=new byte[w*h*3];for(var row=0;row<h;row++)data.AsSpan(((row+y)*width+x)*3,w*3).CopyTo(result.AsSpan(row*w*3));return result;}
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception($"Pixel/byte mismatch: {a.Length}/{b.Length}, {a.Zip(b).Count(p=>p.First!=p.Second)} channels.");}
    private static void Rotations()
    {
        using var source=Source();var pixels=PageRasterizer.Render(source,1,960,640);
        foreach(var angle in new[]{90,180,270})
        {
            using var result=Open(Edit(source).RotatePage(1,angle).Build());Equal(new Box(20,30,angle==180?120:80,angle==180?80:120),result.GetPageBox(1));
            Equal(string.Concat(source.GetPageTextWithTemplates(1)),string.Concat(result.GetPageText(1)));Equal(false,result.GetPage(1).HasTemplates);
            Exact(Turn(pixels,960,640,angle),PageRasterizer.Render(result,1,angle==180?960:640,angle==180?640:960));
        }
    }
    private static void CropOrder()
    {
        using var source=Source();var full=PageRasterizer.Render(source,1,960,640);
        using var inverse=Open(Edit(source).RotatePage(1,90).RotatePage(1,270).Build());Equal(source.GetPageArea(1),inverse.GetPageArea(1));Exact(full,PageRasterizer.Render(inverse,1,960,640));
        using var before=Open(Edit(source).CropPage(1,new(30,40,80,50)).RotatePage(1,90).Build());Equal(new Box(30,40,50,80),before.GetPageBox(1));Exact(Turn(Window(full,960,80,80,640,400),640,400,90),PageRasterizer.Render(before,1,400,640));
        using var after=Open(Edit(source).RotatePage(1,90).CropPage(1,new(30,40,50,80)).Build());Exact(Window(Turn(full,960,640,90),640,80,80,400,640),PageRasterizer.Render(after,1,400,640));
    }
    private static void Overlay()
    {
        using var a=Source();using var b=Source("b");using var over=Open(Edit(a).OverlayPage(1,b,2).Build());Equal("OFDRW.NET A中文AOFDRW.NET B测试B",string.Concat(over.GetPageText(1)));Equal(a.GetPageArea(1),over.GetPageArea(1));
        var pixels=PageRasterizer.Render(over,1,960,640);var at=(300*960+200)*3;Exact([59,147,22],pixels.AsSpan(at,3).ToArray());
        using var behind=Open(Edit(a).OverlayPage(1,b,2,behind:true).Build());Equal("OFDRW.NET B测试BOFDRW.NET A中文A",string.Concat(behind.GetPageText(1)));
        using var offset=Open(Edit(a).OverlayPage(1,b,1,dx:60).Build());Equal(a.GetPageBox(1),offset.GetPageBox(1));Equal(true,PdfExporter.Build(offset).Length>1000);
    }
    private static void Templates()
    {
        using var a=Source();using var b=Mutate(a,a.GetPagePath(1),root=>{root.Element(OfdXml.Namespace+"Template")!.SetAttributeValue("ZOrder","Foreground");root.Element(OfdXml.Namespace+"Content")!.Element(OfdXml.Namespace+"Layer")!.SetAttributeValue("Type","Foreground");});
        using var result=Open(Edit(a).OverlayPage(1,b,1).RotatePage(1,180).DuplicatePage(1,2).Build());Equal("OFDRW.NET A中文A中文AOFDRW.NET A",string.Concat(result.GetPageText(1)));
        Equal(true,result.GetPage(1).Layers.All(l=>l.Type==LayerType.Body));var ids=result.Parts.Where(p=>p.EndsWith(".xml",StringComparison.Ordinal)).SelectMany(p=>result.ReadXmlPart(p).Descendants().Attributes("ID")).Select(a=>OfdId.Parse(a.Value).Value).ToArray();Equal(ids.Length,ids.Distinct().Count());Equal(ids.Max(),result.GetDocument().MaxUnitId);Equal(0,result.GetDocument().Templates.Count);
    }
    private static void Clips()
    {
        using var a=Source();var path=new PathData([new("S",0,0),new("L",55,0),new("L",55,14),new("L",0,14),new("C")]);
        foreach(var flag in new[]{false,true})
        {
            using var source=Mutate(a,a.GetPagePath(1),r=>{var text=r.Descendants(OfdXml.Namespace+"TextObject").Single();text.SetAttributeValue("CTM","1 0.1 0.2 1 1 0");text.Add(ClipSet.Polygon(path,new(1,0,0,1,2,0),flag).ToXml());});
            using var result=Open(Edit(source).RotatePage(1,90).Build());Exact(Turn(PageRasterizer.Render(source,1,960,640),960,640,90),PageRasterizer.Render(result,1,640,960));
            Equal(true,result.GetPage(1).Objects.Where(o=>o.Style.Clips!=null).All(o=>!o.Style.Clips!.TransformWithObject));
        }
    }
    private static void Unsupported()
    {
        using var a=Source();using var signed=Mutate(a,"OFD.xml",r=>r.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","Signs.xml")));var editor=Edit(a);Throws<NotSupportedException>(()=>editor.OverlayPage(1,signed,1));Equal(4,editor.PageCount);
        using var bad=Mutate(a,a.GetPagePath(1),r=>r.Add(OfdXml.Element("Actions")));using var stream=new MemoryStream();Throws<NotSupportedException>(()=>Edit(a).OverlayPage(1,bad,1).Write(stream));Equal(0L,stream.Length);
        Throws<ArgumentOutOfRangeException>(()=>editor.RotatePage(1,45));Throws<ArgumentOutOfRangeException>(()=>editor.OverlayPage(1,a,1,dx:double.NaN));Throws<ArgumentOutOfRangeException>(()=>editor.OverlayPage(1,a,99));Equal(4,editor.PageCount);
    }
    private static void Bounds()
    {
        using var a=Source();Throws<InvalidDataException>(()=>Edit(a,new(MaxComponentInstances:1)).OverlayPage(1,a,1));Throws<InvalidDataException>(()=>Edit(a,new(MaxExpandedObjects:1)).RotatePage(1,90).Build());
        Throws<InvalidDataException>(()=>Edit(a,new(Merge:new(MaxPages:4))).OverlayPage(1,a,1,documentIndex:0).InsertPages(1,a,numbers:[2]));
        var work=Edit(a,new(MaxOperationWork:1));work.RotatePage(1,90);Throws<InvalidDataException>(()=>work.OverlayPage(1,a,1));using var result=Open(work.Build());Equal(new Box(20,30,80,120),result.GetPageBox(1));
        Throws<InvalidDataException>(()=>Edit(a,new(Merge:new(MaxTotalBytes:512))).RotatePage(1,90).Build());
        using var clips=Mutate(a,a.GetPagePath(1),root=>{var text=root.Descendants(OfdXml.Namespace+"TextObject").Single();text.SetAttributeValue("Boundary","0 0 200 200");var set=OfdXml.Element("Clips");for(var n=0;n<128;n++)set.Add(OfdXml.Element("Clip",OfdXml.Element("Area",OfdXml.Element("Path",new XAttribute("Stroke","false"),new XAttribute("Fill","true"),OfdXml.Element("AbbreviatedData","S 0 0 L 200 0 L 200 200 L 0 200 C")))));text.Add(set);});
        using var noOutput=new MemoryStream();Throws<InvalidDataException>(()=>Edit(clips).RotatePage(1,90).Write(noOutput));Equal(0L,noOutput.Length);
    }
    private static void BinaryExtension()
    {
        using var a=Source();var data=a.Parts.ToDictionary(p=>p,p=>a.ReadPart(p));var old=data.Keys.Single(n=>n.EndsWith(".png",StringComparison.Ordinal));var renamed=old[..^4]+".xml";data.Add(renamed,data[old]);data.Remove(old);
        foreach(var path in a.GetResourcePaths())
        {var xml=a.ReadXmlPart(path);foreach(var media in xml.Descendants(OfdXml.Namespace+"MediaFile"))media.Value=media.Value.Replace(".png",".xml",StringComparison.Ordinal);data[path]=OfdXml.Serialize(xml);}
        var builder=new OfdPackageBuilder();foreach(var(path,bytes)in data)builder.AddPart(path,bytes);using var source=Open(builder);using var result=Open(Edit(source).RotatePage(1,90).Build());Exact(Turn(PageRasterizer.Render(source,1,960,640),960,640,90),PageRasterizer.Render(result,1,640,960));
    }
    private static void Fixtures()
    {
        using var a=Source();using var b=Source("b");var editor=Edit(a).RotatePage(1,90).OverlayPage(2,b,2,dx:25,dy:10).OverlayPage(3,b,1,behind:true).RotatePage(3,180).DuplicatePage(2,5).InsertPages(6,b,numbers:[1]);
        editor.SetMetadata(editor.Metadata with{Title="Rotated and overlaid CJK"});var package=editor.Build();package.Write(Path.Combine(ThirdTests.AssetDirectory,"composed-sample.ofd"),overwrite:true);using var result=Open(package);Equal(6,result.GetPageCount());File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"composed-sample.pdf"),PdfExporter.Build(result));
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
