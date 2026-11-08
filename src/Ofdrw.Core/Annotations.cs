using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>A supported Path annotation: one filled, unstroked, local rectangle. Remark is metadata, not drawn text.</summary>
public sealed record RectangleAnnotation(Box Boundary, Rgba Color, string Creator, DateOnly LastModificationDate,
    string? Remark = null, bool Visible = true, bool ReadOnly = true,Box? Viewport=null,bool AppearanceVisible=true)
{
    public void Validate()
    {
        Boundary.Validate();
        if(Boundary.Width<=0||Boundary.Height<=0||Math.Abs(Boundary.X)>5000||Math.Abs(Boundary.Y)>5000||Boundary.Width>5000||Boundary.Height>5000)
            throw new ArgumentOutOfRangeException(nameof(Boundary),"Annotation rectangle coordinates/dimensions exceed the supported range.");
        if(string.IsNullOrWhiteSpace(Creator)||Creator.Length>256||Remark?.Length>4096)throw new ArgumentException("Annotation creator/remark length is invalid.");
        XmlConvert.VerifyXmlChars(Creator);if(Remark!=null)XmlConvert.VerifyXmlChars(Remark);
        if(Viewport is{}clip)
        {clip.Validate();if(clip.Width>5000||clip.Height>5000||new[]{clip.X,clip.Y,clip.X+clip.Width,clip.Y+clip.Height}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e9))throw new ArgumentOutOfRangeException(nameof(Viewport),"Annotation rectangular viewport exceeds supported bounds.");}
    }
}

/// <summary>Immutable original Annot snapshot. Only the supported rectangle appearance is exposed as drawable content.</summary>
public sealed class PathAnnotation : AnnotationAppearance
{
    private readonly XElement xml;
    public override OfdId Id { get; }
    public override OfdId GraphicId { get; }
    public RectangleAnnotation Rectangle { get; }
    public override Box Boundary=>Rectangle.Boundary;
    public override Box? Viewport=>Rectangle.Viewport;
    public override bool AppearanceVisible=>Rectangle.AppearanceVisible;
    public override string AnnotationType=>"Path";
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix pageTransform)
    {_=UniformPageScale(pageTransform);return Reframe(id,graphicId,boundary,viewport,appearanceVisible);}
    public override XElement ToXml()=>new(xml);
    public override PathAnnotation WithLastModificationDate(DateOnly date)
    {var copy=ToXml();copy.SetAttributeValue("LastModDate",date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));return new(copy,Rectangle with{LastModificationDate=date});}
    public override GraphicObject DrawingObject
    {
        get {var p=new XElement(xml.RequireElement("Appearance").RequireElement("PathObject"));p.SetAttributeValue("Boundary",Rectangle.Boundary);return new(p);}
    }
    private PathAnnotation(XElement xml,RectangleAnnotation rectangle) : base(new(rectangle.Creator,rectangle.LastModificationDate,rectangle.Remark,rectangle.Visible,rectangle.ReadOnly))
    {this.xml=new(xml);Id=OfdId.Parse(xml.RequireAttribute("ID"));GraphicId=OfdId.Parse(xml.RequireElement("Appearance").RequireElement("PathObject").RequireAttribute("ID"));Rectangle=rectangle;}
    public static PathAnnotation Create(OfdId id,OfdId graphicId,OfdId rgbColorSpace,RectangleAnnotation rectangle)
    {
        id.Validate();graphicId.Validate();rgbColorSpace.Validate();rectangle.Validate();if(id==graphicId)throw new InvalidDataException("Annotation and graphic IDs must differ.");
        var b=rectangle.Boundary;var data=RectanglePath(new(0,0,b.Width,b.Height));
        var p=new PathObject(graphicId,new(0,0,b.Width,b.Height),data,Stroke:false,Fill:true,
            Style:new(Alpha:rectangle.Color.Alpha,Visible:rectangle.AppearanceVisible?null:false,Clips:ViewportClip(rectangle),FillColor:new OfdColor([rectangle.Color.Red,rectangle.Color.Green,rectangle.Color.Blue],colorSpace:rgbColorSpace))).ToXml();
        return new(OfdXml.Element("Annot",new XAttribute("ID",id),new XAttribute("Type","Path"),
            new XAttribute("Creator",rectangle.Creator),new XAttribute("LastModDate",rectangle.LastModificationDate.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)),
            new XAttribute("Visible",XmlConvert.ToString(rectangle.Visible)),new XAttribute("ReadOnly",XmlConvert.ToString(rectangle.ReadOnly)),
            rectangle.Remark is null?null:OfdXml.Element("Remark",rectangle.Remark),OfdXml.Element("Appearance",new XAttribute("Boundary",b),p)),rectangle);
    }
    /// <summary>Creates a fresh rectangle instance under a whole-page uniform scale/quarter-turn/translation.
    /// Preserves original metadata and wire color/object alpha; viewport is page-world mm, separate from the full Boundary.</summary>
    public PathAnnotation Reframe(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible)
    {
        id.Validate();graphicId.Validate();if(id==graphicId)throw new InvalidDataException("Annotation and graphic IDs must differ.");
        var definition=Rectangle with{Boundary=boundary,Viewport=viewport,AppearanceVisible=appearanceVisible};definition.Validate();var copy=ToXml();copy.SetAttributeValue("ID",id);
        var appearance=copy.RequireElement("Appearance");appearance.SetAttributeValue("Boundary",boundary);var path=appearance.RequireElement("PathObject");path.SetAttributeValue("ID",graphicId);path.SetAttributeValue("Boundary",new Box(0,0,boundary.Width,boundary.Height));path.RequireElement("AbbreviatedData").Value=RectanglePath(new(0,0,boundary.Width,boundary.Height)).ToString();
        path.Element(OfdXml.Namespace+"Clips")?.Remove();if(ViewportClip(definition)is{}clip)path.Add(clip.ToXml());
        if(!appearanceVisible||path.Attribute("Visible")!=null)path.SetAttributeValue("Visible",XmlConvert.ToString(appearanceVisible));
        return new(copy,definition);
    }
    private static PathData RectanglePath(Box b)
    {
        var data=new PathData([new("M",b.X,b.Y),new("L",b.X+b.Width,b.Y),new("L",b.X+b.Width,b.Y+b.Height),new("L",b.X,b.Y+b.Height),new("C")]);
        if(data.ToString().Length>1024)throw new InvalidDataException("Annotation path length limit exceeded.");return data;
    }
    private static ClipSet? ViewportClip(RectangleAnnotation rectangle)=>ViewportClip(rectangle.Boundary,rectangle.Viewport);
    internal static ClipSet? ViewportClip(Box boundary,Box? viewport)
    {
        if(viewport is not{}v)return null;var x=v.X-boundary.X;var y=v.Y-boundary.Y;
        if(v.X+v.Width<=v.X||v.Y+v.Height<=v.Y||x+v.Width<=x||y+v.Height<=y)throw new InvalidDataException("Annotation viewport endpoints collapse at supported numeric precision.");
        return ClipSet.Polygon(RectanglePath(new(x,y,v.Width,v.Height)));
    }
    internal static Box ParseViewport(XElement clips,Box boundary)
    {
        Check(clips,"TransFlag","Clip");if(clips.Attribute("TransFlag")is{}flag)_=XmlConvert.ToBoolean(flag.Value);var group=clips.RequireElement("Clip");Check(group,"","Area");var area=group.RequireElement("Area");Check(area,"","Path");var path=area.RequireElement("Path");Check(path,"Stroke Fill Rule","AbbreviatedData");
        if(Bool(path,"Stroke",true)||!Bool(path,"Fill",false)||(string?)path.Attribute("Rule")is not(null or "NonZero"))throw new NotSupportedException("Annotation viewport requires a filled unstroked rectangle clip.");
        var data=path.RequireElement("AbbreviatedData");Check(data,"","",true);if(data.Value.Length>1024)throw new InvalidDataException("Annotation viewport path limit exceeded.");var c=PathData.Parse(data.Value).Commands;
        if(c.Count!=5||c[0].Operator is not("M"or"S")||c[1].Operator!="L"||c[2].Operator!="L"||c[3].Operator!="L"||c[4].Operator!="C")throw new NotSupportedException("Only axis-aligned annotation rectangle viewports are supported.");
        var x=c[0].Operands[0];var y=c[0].Operands[1];var right=c[1].Operands[0];var bottom=c[2].Operands[1];
        if(c[1].Operands[1]!=y||c[2].Operands[0]!=right||c[3].Operands[0]!=x||c[3].Operands[1]!=bottom||right<=x||bottom<=y)throw new NotSupportedException("Only positive axis-aligned annotation rectangle viewports are supported.");
        return new(boundary.X+x,boundary.Y+y,right-x,bottom-y);
    }
    /// <summary>Read the unchanged canonical rectangle subset first, then the explicitly bounded solid path appearance subset.</summary>
    public static AnnotationAppearance ParseAppearance(XElement xml,Func<OfdId,ColorSpaceDefinition> colorSpace,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        var shape=xml.Element(OfdXml.Namespace+"Appearance")?.Element(OfdXml.Namespace+"PathObject");var data=shape?.Element(OfdXml.Namespace+"AbbreviatedData");
        if(shape==null||data==null||data.HasElements)return Parse(xml,colorSpace,defaultColorSpace,options);
        var legacyAttributes=new[]{"ID","Boundary","Stroke","Fill","Rule","Alpha","Visible"};var legacyChildren=new[]{"FillColor","AbbreviatedData","Clips"};
        var legacy=data.Nodes().OfType<XText>().Sum(t=>(long)t.Value.Length)<=1024&&!shape.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!legacyAttributes.Contains(a.Name.LocalName)))&&!shape.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||!legacyChildren.Contains(e.Name.LocalName))&&!Bool(shape,"Stroke",true)&&Bool(shape,"Fill",false)&&(string?)shape.Attribute("Rule")is null or "NonZero";
        if(legacy)
        {
            var boundary=xml.RequireElement("Appearance").RequireAttribute("Boundary");if(boundary.Length>4096)throw new InvalidDataException("Annotation boundary lexical limit exceeded before classification.");var b=Box.Parse(boundary);var commands=PathData.Parse(data.Value).Commands;var expected=new PathCommand[]{new("M",0,0),new("L",b.Width,0),new("L",b.Width,b.Height),new("L",0,b.Height),new("C")};
            legacy=commands.Count==expected.Length&&!commands.Where((c,i)=>(c.Operator=="S"?"M":c.Operator)!=expected[i].Operator||!c.Operands.SequenceEqual(expected[i].Operands)).Any();
        }
        return legacy?Parse(xml,colorSpace,defaultColorSpace,options):PathAppearanceAnnotation.Parse(xml,colorSpace,defaultColorSpace,options);
    }
    public static PathAnnotation Parse(XElement xml,Func<OfdId,ColorSpaceDefinition> colorSpace,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        options??=new();
        if(xml.Name!=OfdXml.Namespace+"Annot")throw new InvalidDataException("Expected Annot.");
        Check(xml,"ID Type Creator LastModDate Visible Print NoZoom NoRotate ReadOnly","Remark Appearance");
        if(!string.Equals(xml.RequireAttribute("Type"),"Path",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Only filled rectangle Path annotations are supported.");
        if(!Bool(xml,"Print",true)||Bool(xml,"NoZoom",false)||Bool(xml,"NoRotate",false))throw new NotSupportedException("Annotation print/zoom/rotation flags require further display and print handling.");
        var appearance=xml.RequireElement("Appearance");Check(appearance,"Boundary","PathObject");
        var p=appearance.RequireElement("PathObject");Check(p,"ID Boundary Stroke Fill Rule Alpha Visible","FillColor AbbreviatedData Clips");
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
        var rectangle=new RectangleAnnotation(b,rgba,xml.RequireAttribute("Creator"),options.ParseDate(xml.RequireAttribute("LastModDate")),remark?.Value,Bool(xml,"Visible",true),Bool(xml,"ReadOnly",true),p.Element(OfdXml.Namespace+"Clips")is{}clips?ParseViewport(clips,b):null,Bool(p,"Visible",true));rectangle.Validate();
        var result=new PathAnnotation(xml,rectangle);if(result.Id==result.GraphicId)throw new InvalidDataException("Annotation and graphic IDs collide.");return result;
    }
    public static void Check(XElement e,string attributes,string children,bool text=false)
    {
        var aa=attributes.Split(' ',StringSplitOptions.RemoveEmptyEntries);var cc=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(e.Name==OfdXml.Namespace+"Annot")
        {
            AnnotationExtras.Validate(e);
            if(!aa.Contains("Subtype"))aa=[..aa,"Subtype"];
            if(!cc.Contains("Parameters"))cc=[..cc,"Parameters"];
        }
        if(e.Name.Namespace!=OfdXml.Namespace||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!aa.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!cc.Contains(c.Name.LocalName))||!text&&e.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException($"Unsupported annotation XML on {e.Name}.");
        foreach(var c in cc)if(e.Elements(OfdXml.Namespace+c).Skip(1).Any())throw new InvalidDataException($"Duplicate annotation {c}.");
    }
    private static bool Bool(XElement e,string n,bool fallback)=>e.Attribute(n)is{}a?XmlConvert.ToBoolean(a.Value):fallback;
}

public sealed record AnnotationPage(OfdId PageId,string PartPath,IReadOnlyList<PathAnnotation> Annotations);
