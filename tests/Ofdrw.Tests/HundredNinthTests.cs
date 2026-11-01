using System.Text;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class HundredNinthTests
{
    internal static readonly(string,Action)[] Cases=
    [
        ("HTML isolated SVG pages preserve order repeats and geometry",Order),
        ("HTML exact output and aggregate viewport limits refuse atomically",Bounds),
        ("HTML static title encoding and empty document refusal",Content),
        ("HTML last-page unsupported output and permissions stay explicit",Restrictions)
    ];
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdReader Source(string title="中文 HTML")
    {var b=new FixedDocumentBuilder(new("html109",Title:title),new(0,0,60,40));b.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new(5,5,10,10),stroke:false,fill:true,fillColor:new(30,80,150));b.AddPage(new(20,30,80,50));return Open(b.BuildPackage());}
    static void Eq<T>(T e,T a){if(!Equals(e,a))throw new Exception($"Expected {e}, actual {a}");}
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected explicit HTML refusal");}
    static void Order()
    {
        using var r=Source();var bytes=HtmlExporter.Build(r,new(PageIndexes:[1,0,1],WidthPixels:240));var html=Encoding.UTF8.GetString(bytes);var images=Regex.Matches(html,"src=\"data:image/svg\\+xml;base64,([^\"]+)\"");Eq(3,images.Count);
        foreach(var(i,n)in new[]{1,0,1}.Select((n,i)=>(i,n))){var svg=Convert.FromBase64String(images[i].Groups[1].Value);Eq(true,svg.SequenceEqual(SvgPageExporter.Build(r,n+1,new(PixelsPerMillimeter:240/r.GetPageBox(n+1).Width))));var root=XDocument.Parse(Encoding.UTF8.GetString(svg)).Root!;Eq("240",root.Attribute("width")!.Value);}
        Eq(true,HtmlExporter.Build(r).SequenceEqual(HtmlExporter.Build(r,new(PageIndexes:[]))));Eq(2,r.GetPageCount());Eq(false,html.Contains("<script"));
    }
    static void Bounds()
    {
        using var r=Source();var options=new HtmlExportOptions(WidthPixels:240);var bytes=HtmlExporter.Build(r,options);Eq(true,bytes.SequenceEqual(HtmlExporter.Build(r,options with{MaxOutputBytes=bytes.Length})));
        foreach(var o in new[]{options with{MaxOutputBytes=bytes.Length-1},options with{MaxTotalPixels=1},options with{PageIndexes=[-1]},options with{PageIndexes=[2]},options with{PageIndexes=Enumerable.Repeat(0,33).ToArray()},options with{WidthPixels=0}}){using var output=new MemoryStream();Reject(()=>HtmlExporter.Write(r,output,o));Eq(0L,output.Length);}
    }
    static OfdReader Mutate(OfdReader source,Action<string,XDocument> change)
    {var b=new OfdPackageBuilder();foreach(var p in source.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=source.ReadXmlPart(p);change(p,x);b.AddXml(p,x);}else b.AddPart(p,source.ReadPart(p));}return Open(b);}
    static void Content()
    {
        using var r=Source("</title><script>alert('x')</script> & 中文");var html=Encoding.UTF8.GetString(HtmlExporter.Build(r));Eq(false,html.Contains("<script>"));Eq(true,html.Contains("Content-Security-Policy"));
        using var empty=Mutate(r,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"Document")x.Root.Element(OfdXml.Namespace+"Pages")!.RemoveNodes();});using var output=new MemoryStream();Reject(()=>HtmlExporter.Write(empty,output));Eq(0L,output.Length);
    }
    static void Restrictions()
    {
        using var r=Source();using var unknown=Mutate(r,(p,x)=>{if(p==r.GetPagePath(2))x.Root!.SetAttributeValue("unknown","1");});using var output=new MemoryStream();Reject(()=>HtmlExporter.Write(unknown,output));Eq(0L,output.Length);
        using var signed=Mutate(r,(p,x)=>{if(p=="OFD.xml")x.Root!.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","never-open.xml"));});Reject(()=>HtmlExporter.Write(signed,output));Eq(0L,output.Length);
        using var restricted=Open(new Ofdrw.Tool.OfdPermissionsEditor(r).Build(new(export:false)));Reject(()=>HtmlExporter.Write(restricted,output));Eq(0L,output.Length);
    }
}
