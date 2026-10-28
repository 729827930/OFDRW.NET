using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>A supported Path annotation: one filled, unstroked, local rectangle. Remark is metadata, not drawn text.</summary>
public sealed record RectangleAnnotation(Box Boundary, Rgba Color, string Creator, DateOnly LastModificationDate,
    string? Remark = null, bool Visible = true, bool ReadOnly = true)
{
    public void Validate()
    {
        Boundary.Validate();
        if(Boundary.Width<=0||Boundary.Height<=0||Math.Abs(Boundary.X)>5000||Math.Abs(Boundary.Y)>5000||Boundary.Width>5000||Boundary.Height>5000)
            throw new ArgumentOutOfRangeException(nameof(Boundary),"Annotation rectangle coordinates/dimensions exceed the supported range.");
        if(string.IsNullOrWhiteSpace(Creator)||Creator.Length>256||Remark?.Length>4096)throw new ArgumentException("Annotation creator/remark length is invalid.");
        XmlConvert.VerifyXmlChars(Creator);if(Remark!=null)XmlConvert.VerifyXmlChars(Remark);
    }
}

/// <summary>Immutable original Annot snapshot. Only the supported rectangle appearance is exposed as drawable content.</summary>
public sealed class PathAnnotation
{
    private readonly XElement xml;
    public OfdId Id { get; }
    public OfdId GraphicId { get; }
    public RectangleAnnotation Rectangle { get; }
    public XElement ToXml()=>new(xml);
    public PathAnnotation WithLastModificationDate(DateOnly date)
    {var copy=ToXml();copy.SetAttributeValue("LastModDate",date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));return new(copy,Rectangle with{LastModificationDate=date});}
    public GraphicObject DrawingObject
    {
        get {var p=new XElement(xml.RequireElement("Appearance").RequireElement("PathObject"));p.SetAttributeValue("Boundary",Rectangle.Boundary);return new(p);}
    }
    private PathAnnotation(XElement xml,RectangleAnnotation rectangle)
    {this.xml=new(xml);Id=OfdId.Parse(xml.RequireAttribute("ID"));GraphicId=OfdId.Parse(xml.RequireElement("Appearance").RequireElement("PathObject").RequireAttribute("ID"));Rectangle=rectangle;}
    public static PathAnnotation Create(OfdId id,OfdId graphicId,OfdId rgbColorSpace,RectangleAnnotation rectangle)
    {
        id.Validate();graphicId.Validate();rgbColorSpace.Validate();rectangle.Validate();if(id==graphicId)throw new InvalidDataException("Annotation and graphic IDs must differ.");
        var b=rectangle.Boundary;var data=new PathData([new("M",0,0),new("L",b.Width,0),new("L",b.Width,b.Height),new("L",0,b.Height),new("C")]);
        if(data.ToString().Length>1024)throw new InvalidDataException("Annotation path length limit exceeded.");
        var p=new PathObject(graphicId,new(0,0,b.Width,b.Height),data,Stroke:false,Fill:true,
            Style:new(Alpha:rectangle.Color.Alpha,FillColor:new OfdColor([rectangle.Color.Red,rectangle.Color.Green,rectangle.Color.Blue],colorSpace:rgbColorSpace))).ToXml();
        return new(OfdXml.Element("Annot",new XAttribute("ID",id),new XAttribute("Type","Path"),
            new XAttribute("Creator",rectangle.Creator),new XAttribute("LastModDate",rectangle.LastModificationDate.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)),
            new XAttribute("Visible",XmlConvert.ToString(rectangle.Visible)),new XAttribute("ReadOnly",XmlConvert.ToString(rectangle.ReadOnly)),
            rectangle.Remark is null?null:OfdXml.Element("Remark",rectangle.Remark),OfdXml.Element("Appearance",new XAttribute("Boundary",b),p)),rectangle);
    }
    public static PathAnnotation Parse(XElement xml,Func<OfdId,ColorSpaceDefinition> colorSpace,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        options??=new();
        if(xml.Name!=OfdXml.Namespace+"Annot")throw new InvalidDataException("Expected Annot.");
        Check(xml,"ID Type Creator LastModDate Visible Print NoZoom NoRotate ReadOnly","Remark Appearance");
        if(!string.Equals(xml.RequireAttribute("Type"),"Path",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Only filled rectangle Path annotations are supported.");
        if(!Bool(xml,"Print",true)||Bool(xml,"NoZoom",false)||Bool(xml,"NoRotate",false))throw new NotSupportedException("Annotation print/zoom/rotation flags require further display and print handling.");
        var appearance=xml.RequireElement("Appearance");Check(appearance,"Boundary","PathObject");
        var p=appearance.RequireElement("PathObject");Check(p,"ID Boundary Stroke Fill Rule Alpha","FillColor AbbreviatedData");
        if(Bool(p,"Stroke",true)||!Bool(p,"Fill",false)||((string?)p.Attribute("Rule")) is not(null or "NonZero"))throw new NotSupportedException("Annotation requires a filled unstroked NonZero rectangle.");
        var boundary=appearance.RequireAttribute("Boundary");var localBoundary=p.RequireAttribute("Boundary");
        if(boundary.Length>4096||localBoundary.Length>4096)throw new InvalidDataException("Annotation boundary lexical limit exceeded.");
        var b=Box.Parse(boundary);var local=Box.Parse(localBoundary);
        if(local!=new Box(0,0,b.Width,b.Height))throw new NotSupportedException("Annotation rectangle must use a local zero-origin boundary.");
        var data=p.RequireElement("AbbreviatedData");Check(data,"","",true);if(data.Value.Length>1024)throw new InvalidDataException("Annotation path length limit exceeded.");
        var commands=PathData.Parse(data.Value).Commands;var expected=new PathCommand[]{new("M",0,0),new("L",b.Width,0),new("L",b.Width,b.Height),new("L",0,b.Height),new("C")};
        if(commands.Count!=expected.Length||commands.Where((c,i)=>(c.Operator=="S"?"M":c.Operator)!=expected[i].Operator||!c.Operands.SequenceEqual(expected[i].Operands)).Any())throw new NotSupportedException("Only canonical rectangle annotation paths are supported.");
        var fill=p.RequireElement("FillColor");Check(fill,"Value ColorSpace Alpha","");var color=OfdColor.Parse(fill);var cs=color.ColorSpace??defaultColorSpace;
        var space=cs is{}c?colorSpace(c):new ColorSpaceDefinition();
        if(space.Type!=DeviceColorSpace.RGB||space.BitsPerComponent!=8||space.Profile!=null||space.Palette.Count!=0)throw new NotSupportedException("Annotation colors support plain RGB8 without palette/profile.");
        var remark=xml.Element(OfdXml.Namespace+"Remark");if(remark!=null)Check(remark,"","",true);
        var rgba=color.Resolve(space);var alpha=p.Attribute("Alpha")is{}a?byte.Parse(a.Value,System.Globalization.CultureInfo.InvariantCulture):(byte)255;
        rgba=rgba with{Alpha=(byte)((rgba.Alpha*alpha+127)/255)};
        var rectangle=new RectangleAnnotation(b,rgba,xml.RequireAttribute("Creator"),options.ParseDate(xml.RequireAttribute("LastModDate")),remark?.Value,Bool(xml,"Visible",true),Bool(xml,"ReadOnly",true));rectangle.Validate();
        var result=new PathAnnotation(xml,rectangle);if(result.Id==result.GraphicId)throw new InvalidDataException("Annotation and graphic IDs collide.");return result;
    }
    public static void Check(XElement e,string attributes,string children,bool text=false)
    {
        var aa=attributes.Split(' ',StringSplitOptions.RemoveEmptyEntries);var cc=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(e.Name.Namespace!=OfdXml.Namespace||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!aa.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!cc.Contains(c.Name.LocalName))||!text&&e.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException($"Unsupported annotation XML on {e.Name}.");
        foreach(var c in cc)if(e.Elements(OfdXml.Namespace+c).Skip(1).Any())throw new InvalidDataException($"Duplicate annotation {c}.");
    }
    private static bool Bool(XElement e,string n,bool fallback)=>e.Attribute(n)is{}a?XmlConvert.ToBoolean(a.Value):fallback;
}

public sealed record AnnotationPage(OfdId PageId,string PartPath,IReadOnlyList<PathAnnotation> Annotations);
