using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class PdfRedundantClipTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PDF exact rectangle clip proofs preserve full item area object boundary transforms",Transforms),
        ("PDF rectangle proof falls back for fractional partial nonopaque stroked and curved paint",Conservative),
        ("PDF rectangular clip groups require each group and an individual covering area",Groups),
        ("PDF covered clip validation still rejects malformed collapsed siblings and original count bounds atomically",Validation),
        ("PDF clipping retains the cumulative16MiB guard across individually admitted text Areas",Cumulative)
    ];
    static readonly Box Boundary=new(20,30,20,20);
    static PathData Rect(double x=0,double y=0,double w=10,double h=8)=>PathData.Parse($"M {OfdXml.Number(x)} {OfdXml.Number(y)} L {OfdXml.Number(x+w)} {OfdXml.Number(y)} L {OfdXml.Number(x+w)} {OfdXml.Number(y+h)} L {OfdXml.Number(x)} {OfdXml.Number(y+h)} C");
    static XElement Area(PathData? p=null,AffineMatrix? item=null,AffineMatrix? area=null)=>OfdXml.Element("Area",area is{}a?new XAttribute("CTM",a):null,OfdXml.Element("Path",new XAttribute("Fill","true"),new XAttribute("Stroke","false"),item is{}m?new XAttribute("CTM",m):null,OfdXml.Element("AbbreviatedData",p??Rect())));
    static ClipSet Set(params XElement[] clips)=>new(OfdXml.Element("Clips",new XAttribute("TransFlag","false"),clips));
    static XElement Group(params XElement[] areas)=>OfdXml.Element("Clip",areas);
    static byte[] Build(ClipSet clip,PathData? path=null,GraphicStyle? style=null,bool stroke=false,Box? boundary=null)
    {
        var d=new FixedDocumentBuilder(new("rectangular-clip150"));d.AddPage().AddPath(path??Rect(),boundary??Boundary,stroke,true,style:(style??new())with{Clips=clip,FillColor=style?.FillColor??new([20,80,140])});
        using var s=new MemoryStream();d.Write(s);s.Position=0;using var r=OfdReader.Open(s);
        return PdfExporter.Build(r);
    }
    static string PaintStreams(byte[] bytes)
    {
        var text=Encoding.Latin1.GetString(bytes);var all=new StringBuilder();
        foreach(Match m in Regex.Matches(text,@"\d+ 0 obj\n<< ([^\n]*) /Length (\d+) >>\nstream\n"))
        {
            var b=bytes.AsSpan(m.Index+m.Length,int.Parse(m.Groups[2].Value)).ToArray();
            if(m.Groups[1].Value.Contains("/FlateDecode")){using var input=new MemoryStream(b);using var z=new ZLibStream(input,CompressionMode.Decompress);using var o=new MemoryStream();z.CopyTo(o);b=o.ToArray();}
            all.Append(Encoding.Latin1.GetString(b));
        }
        return all.ToString();
    }
    static void Mask(bool expected,byte[] pdf)
    {
        var actual=Regex.IsMatch(PaintStreams(pdf),@"/Clip\d+ gs");
        if(actual!=expected)throw new Exception($"Mask use expected {expected}; got {actual}");
        if(!Encoding.Latin1.GetString(pdf).Contains("/SMask"))throw new Exception("Validated mask resources must be retained.");
    }
    static void Transforms()
    {
        Mask(false,Build(Set(Group(Area()))));
        var turn=new AffineMatrix(0,1,-1,0,8,0);
        var withObject=ClipSet.Polygon(Rect(),transformWithObject:true);
        Mask(false,Build(withObject,style:new(Transform:turn),boundary:new(20,30,8,10)));
        var cancellation=Set(Group(Area(item:new(1,0,0,1,2,3),area:new(1,0,0,1,-2,-3))));
        Mask(false,Build(cancellation));
        Mask(true,Build(Set(Group(Area())),style:new(Transform:turn),boundary:new(20,30,8,10))); // No implicit TransFlag.
        Mask(false,Build(Set(Group(Area(Rect(0,0,8,10)))),style:new(Transform:turn),boundary:new(20,30,8,10)));
        if(!PaintStreams(Build(withObject,style:new(Transform:turn),boundary:new(20,30,8,10))).Contains("q 20 30 8 10 re W n"))throw new Exception("Original Boundary hard clip changed.");
    }
    static void Conservative()
    {
        Mask(true,Build(Set(Group(Area(Rect(0,0,9,8))))));
        Mask(true,Build(Set(Group(Area())),style:new(Alpha:254)));
        Mask(true,Build(Set(Group(Area())),style:new(FillColor:new([20,80,140],alpha:254))));
        Mask(true,Build(Set(Group(Area())),stroke:true));
        Mask(true,Build(Set(Group(Area())),style:new(Transform:new(1,1,0,1,0,0))));
        Mask(true,Build(Set(Group(Area())),boundary:new(205,30,20,20))); // MaskForm page BBox must also contain full ink.
        Mask(true,Build(Set(Group(Area())),path:Rect(.5,0,8,8)));
        Mask(true,Build(Set(Group(Area())),style:new(Transform:new(1,0,0,1,.5,0))));
        Mask(true,Build(Set(Group(Area())),path:PathData.Parse("M 0 0 B 2 0 8 8 10 8 L 0 8 C")));
        Mask(true,Build(Set(Group(Area(Rect(0,0,9.999999999999998,8)))))); // Never round containment outward.
        Mask(true,Build(Set(Group(Area(Rect(0,0,1000010,8)))),path:Rect(1000001,0,2,8)));
    }
    static void Groups()
    {
        Mask(false,Build(Set(Group(Area()),Group(Area(Rect(-10,-10,40,40))))));
        Mask(true,Build(Set(Group(Area()),Group(Area(Rect(0,0,9,8))))));
        Mask(true,Build(Set(Group(Area(Rect(0,0,4,8)),Area(Rect(6,0,4,8)))))); // Union bbox covers; actual gap does not.
        Mask(false,Build(Set(Group(Area(Rect(-2,-2,14,12)),Area(Rect(20,20,4,4))))));
        Mask(true,Build(Set(Group(Area(),Area(PathData.Parse("M 0 0 B 2 0 8 8 10 8 L 0 8 C")))))); // Complex sibling remains old path.
    }
    static void Refuse(ClipSet clip)
    {
        using var target=new MemoryStream();target.WriteByte(42);
        try
        {
            var d=new FixedDocumentBuilder(new("bad-covered-clip150"));d.AddPage().AddPath(Rect(),Boundary,false,true,style:new(Clips:clip,FillColor:new([20,80,140])));
            using var input=new MemoryStream();d.Write(input);input.Position=0;using var r=OfdReader.Open(input);PdfExporter.Write(r,target);
        }
        catch(Exception e)when(e is InvalidDataException or NotSupportedException or KeyNotFoundException)
        {if(!target.ToArray().SequenceEqual(new byte[]{42}))throw new Exception("Failure emitted output bytes.");return;}
        throw new Exception("Invalid or over-budget sibling was silently accepted.");
    }
    static void Validation()
    {
        var bad=Area();bad.Element(OfdXml.Namespace+"Path")!.SetAttributeValue("Mystery","1");Refuse(Set(Group(Area(),bad)));
        var collapsed=new XElement(bad);collapsed.SetAttributeValue("CTM","0 0 0 0 0 0");Refuse(Set(Group(Area(),collapsed)));
        var missing=Area();missing.SetAttributeValue("DrawParam","999999");Refuse(Set(Group(Area(),missing)));
        Refuse(Set(Group(Enumerable.Range(0,129).Select(_=>Area()).ToArray())));
        Refuse(Set(Enumerable.Range(0,129).Select(_=>Group(Area())).ToArray()));
    }
    static byte[] TextAreas(int count)
    {
        var d=new FixedDocumentBuilder(new("clip-text-aggregate150"));var font=d.AddEmbeddedFont("Own CJK",FourthTests.CjkBytes);
        var text=OfdXml.Element("Text",new XAttribute("Font",font),new XAttribute("Size",OfdXml.Number(Math.PI)),new XAttribute("Stroke","false"),new XAttribute("Fill","true"),OfdXml.Element("TextCode",new XAttribute("X","0"),new XAttribute("Y","4"),new string('测',3000)));
        var clip=Set(Group(Enumerable.Range(0,count).Select(_=>OfdXml.Element("Area",new XElement(text))).ToArray()));
        d.AddPage().AddPath(Rect(),Boundary,false,true,style:new(Clips:clip,FillColor:new([20,80,140])));
        using var input=new MemoryStream();d.Write(input);input.Position=0;using var r=OfdReader.Open(input);return PdfExporter.Build(r);
    }
    static void Cumulative()
    {
        _=TextAreas(1); // Each Area alone remains admitted; this is an aggregate boundary.
        try{_=TextAreas(4);}
        catch(InvalidDataException e)when(e.Message.Contains("PDF clip content length",StringComparison.Ordinal)){return;}
        throw new Exception("Aggregate Clip content crossed its original16MiB boundary.");
    }

}
