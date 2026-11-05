using System.Xml;
using System.Numerics;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One bounded solid Path appearance with explicit RGB8 paints and M/L/Q/B/C geometry.
/// Source CTM, dash, arcs, gradients and mixed objects refuse. The original rectangle API remains separate.</summary>
public sealed class PathAppearanceAnnotation : AnnotationAppearance
{
    private readonly XElement xml;
    private readonly PathData geometry;
    public override OfdId Id {get;}
    public override OfdId GraphicId {get;}
    public override Box Boundary {get;}
    public override Box? Viewport {get;}
    public override bool AppearanceVisible {get;}
    public override string AnnotationType=>"Path";
    public int CommandCount=>geometry.Commands.Count;
    public override XElement ToXml()=>new(xml);
    public override GraphicObject DrawingObject
    {get{var p=new XElement(xml.RequireElement("Appearance").RequireElement("PathObject"));p.SetAttributeValue("Boundary",Boundary);return new(p);}}
    private PathAppearanceAnnotation(XElement raw,AnnotationMetadata metadata,Box boundary,Box? viewport,bool visible,PathData path):base(metadata)
    {xml=new(raw);Boundary=boundary;Viewport=viewport;AppearanceVisible=visible;geometry=path;Id=OfdId.Parse(raw.RequireAttribute("ID"));GraphicId=OfdId.Parse(raw.RequireElement("Appearance").RequireElement("PathObject").RequireAttribute("ID"));if(Id==GraphicId)throw new InvalidDataException("Annotation and graphic IDs collide.");}
    // Exact finite binary64 dyadics keep sub-ulp margins and affine differences.
    // Exponents are bounded by input binary64; no unbounded decimal precision/cache.
    private readonly record struct Exact(BigInteger N,int E):IComparable<Exact>
    {
        public static Exact From(double value)
        {if(!double.IsFinite(value))throw new InvalidDataException("Nonfinite exact annotation coordinate.");var bits=(ulong)BitConverter.DoubleToInt64Bits(value);var exponent=(int)((bits>>52)&2047);var fraction=bits&0x000fffffffffffffUL;BigInteger n=exponent==0?fraction:fraction|0x0010000000000000UL;if((bits>>63)!=0)n=-n;return n.IsZero?default:new(n,exponent==0?-1074:exponent-1075);}
        public static Exact operator +(Exact a,Exact b){if(a.N.IsZero)return b;if(b.N.IsZero)return a;var e=Math.Min(a.E,b.E);return new((a.N<<(a.E-e))+(b.N<<(b.E-e)),e);}
        public static Exact operator -(Exact a,Exact b)=>a+new Exact(-b.N,b.E);
        public static Exact operator *(Exact a,Exact b)=>a.N.IsZero||b.N.IsZero?default:new(a.N*b.N,a.E+b.E);
        public int CompareTo(Exact other){var e=Math.Min(E,other.E);return (N<<(E-e)).CompareTo(other.N<<(other.E-e));}
        public bool EqualsDouble(double value)=>CompareTo(From(value))==0;
    }
    private static bool Bool(XElement x,string name,bool fallback)=>x.Attribute(name)is{}a?XmlConvert.ToBoolean(a.Value):fallback;
    private static double Number(XElement x,string name,double fallback)
    {if(x.Attribute(name)is not{}a)return fallback;if(a.Value.Length>64)throw new InvalidDataException("Annotation numeric attribute lexical budget exceeded.");return OfdXml.ParseNumber(a.Value);}
    private static string Choice(XElement x,string name,string fallback,string[] allowed)
    {var value=(string?)x.Attribute(name)??fallback;if(value.Length>6||!allowed.Contains(value,StringComparer.OrdinalIgnoreCase))throw new NotSupportedException("Unsupported annotation pen "+name);return value;}
    private static void Frame(AnnotationMetadata metadata,Box b,Box? clip)
    {new RectangleAnnotation(b,new(0,0,0),metadata.Creator,metadata.LastModificationDate,metadata.Remark,metadata.Visible,metadata.ReadOnly,clip).Validate();if(b.X+b.Width<=b.X||b.Y+b.Height<=b.Y)throw new InvalidDataException("Annotation frame endpoints collapse.");}
    private static PathData Geometry(XElement p,Box b)
    {
        PathAnnotation.Check(p,"ID Boundary Stroke Fill Rule Alpha Visible LineWidth Cap Join MiterLimit","FillColor StrokeColor AbbreviatedData Clips");
        if(p.RequireAttribute("Boundary").Length>4096||Box.Parse(p.RequireAttribute("Boundary"))!=new Box(0,0,b.Width,b.Height))throw new NotSupportedException("Path annotation requires a local zero-origin Boundary matching Appearance.");
        var stroke=Bool(p,"Stroke",true);var fill=Bool(p,"Fill",false);if(!stroke&&!fill||(string?)p.Attribute("Rule")is not(null or "NonZero"))throw new NotSupportedException("Path annotation requires visible solid stroke/fill with NonZero rule.");
        if(p.Attribute("Alpha")is{}alpha){if(alpha.Value.Length>8)throw new InvalidDataException("Annotation Alpha lexical bound exceeded.");_=byte.Parse(alpha.Value,System.Globalization.CultureInfo.InvariantCulture);}
        var width=Number(p,"LineWidth",.353);var miter=Number(p,"MiterLimit",3.528);var cap=Choice(p,"Cap","Butt",["Butt","Round","Square"]);var join=Choice(p,"Join","Miter",["Miter","Round","Bevel"]);
        if(width<0||width>100||miter<1||miter>100||stroke&&width<=0)throw new NotSupportedException("Path annotation pen requires bounded positive width and miter limit1..100.");
        if(stroke&&width*.5==0)throw new NotSupportedException("Annotation half pen width collapses at binary64 precision.");
        var factor=Math.Max(cap.Equals("Square",StringComparison.OrdinalIgnoreCase)?Math.BitIncrement(Math.Sqrt(2)):1,join.Equals("Miter",StringComparison.OrdinalIgnoreCase)?miter:1);
        var margin=stroke?Exact.From(width)*Exact.From(.5)*Exact.From(factor):default;
        var raw=p.RequireElement("AbbreviatedData");PathAnnotation.Check(raw,"","",true);if(raw.Value.Length>8192)throw new InvalidDataException("Path annotation data exceeds8192characters.");var path=PathData.Parse(raw.Value);if(path.Commands.Count is<2 or>256)throw new InvalidDataException("Path annotation requires2..256commands.");
        var active=false;var segments=0;var subpaths=0;
        foreach(var c in path.Commands)
        {
            switch(c.Operator)
            {
                case"M":case"S":if(active&&(fill||segments==0))throw new NotSupportedException("Filled subpaths must close; empty subpaths refuse.");if(++subpaths>32)throw new InvalidDataException("Path annotation subpath budget exceeded.");active=true;segments=0;break;
                case"L":case"Q":case"B":if(!active)throw new InvalidDataException("Annotation segment requires an open subpath.");segments++;break;
                case"C":if(!active||segments==0)throw new InvalidDataException("Annotation Close requires a nonempty open subpath.");active=false;break;
                default:throw new NotSupportedException("Path annotations support M/S L Q B C only; arcs and extensions refuse.");
            }
            for(var i=0;i<c.Operands.Count;i+=2)
            {var x=c.Operands[i];var y=c.Operands[i+1];if(!double.IsFinite(x)||!double.IsFinite(y)||Exact.From(x).CompareTo(margin)<0||Exact.From(y).CompareTo(margin)<0||(Exact.From(x)+margin).CompareTo(Exact.From(b.Width))>0||(Exact.From(y)+margin).CompareTo(Exact.From(b.Height))>0)throw new NotSupportedException("Annotation control hull and conservative stroke margin must fit Appearance; no clipping fallback.");}
        }
        if(active&&(fill||segments==0))throw new NotSupportedException("Filled annotation subpaths must close; empty paths refuse.");return path;
    }
    public static PathAppearanceAnnotation Parse(XElement raw,Func<OfdId,ColorSpaceDefinition> colors,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        options??=new();if(raw.Name!=OfdXml.Namespace+"Annot")throw new InvalidDataException("Expected Annot.");PathAnnotation.Check(raw,"ID Type Creator LastModDate Visible Print NoZoom NoRotate ReadOnly","Remark Appearance");
        if(!raw.RequireAttribute("Type").Equals("Path",StringComparison.OrdinalIgnoreCase)||!Bool(raw,"Print",true)||Bool(raw,"NoZoom",false)||Bool(raw,"NoRotate",false))throw new NotSupportedException("Only ordinary printable/scalable/rotatable Path appearance is supported.");
        var appearance=raw.RequireElement("Appearance");PathAnnotation.Check(appearance,"Boundary","PathObject");if(appearance.RequireAttribute("Boundary").Length>4096)throw new InvalidDataException("Annotation Boundary lexical limit exceeded.");var b=Box.Parse(appearance.RequireAttribute("Boundary"));var p=appearance.RequireElement("PathObject");var data=Geometry(p,b);
        foreach(var name in new[]{"FillColor","StrokeColor"})
        {
            var paint=p.Element(OfdXml.Namespace+name);var needed=name=="FillColor"?Bool(p,"Fill",false):Bool(p,"Stroke",true);if(paint==null){if(needed)throw new NotSupportedException("Path annotation requires explicit solid paint.");continue;}
            PathAnnotation.Check(paint,"Value ColorSpace Alpha","");if(paint.RequireAttribute("Value").Length>128||paint.Attributes().Any(a=>a.Name.LocalName!="Value"&&a.Value.Length>32))throw new InvalidDataException("Annotation color lexical budget exceeded.");var color=OfdColor.Parse(paint);var cs=color.ColorSpace??defaultColorSpace;var space=cs is{}id?colors(id):new ColorSpaceDefinition();if(space.Type!=DeviceColorSpace.RGB||space.BitsPerComponent!=8||space.Profile!=null||space.Palette.Count!=0)throw new NotSupportedException("Path annotations require plain RGB8 paints.");_=color.Resolve(space);
        }
        var remark=raw.Element(OfdXml.Namespace+"Remark");if(remark!=null)PathAnnotation.Check(remark,"","",true);var metadata=new AnnotationMetadata(raw.RequireAttribute("Creator"),options.ParseDate(raw.RequireAttribute("LastModDate")),remark?.Value,Bool(raw,"Visible",true),Bool(raw,"ReadOnly",true));var clip=p.Element(OfdXml.Namespace+"Clips")is{}clips?PathAnnotation.ParseViewport(clips,b):(Box?)null;Frame(metadata,b,clip);return new(raw,metadata,b,clip,Bool(p,"Visible",true),data);
    }
    public override AnnotationAppearance WithLastModificationDate(DateOnly date)
    {var raw=ToXml();raw.SetAttributeValue("LastModDate",date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));return new PathAppearanceAnnotation(raw,Metadata with{LastModificationDate=date},Boundary,Viewport,AppearanceVisible,geometry);}
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix m)
    {
        id.Validate();graphicId.Validate();if(id==graphicId)throw new InvalidDataException("Annotation IDs collide.");
        var scale=UniformPageScale(m);if(Math.Abs(m.E)>1e6||Math.Abs(m.F)>1e6)throw new NotSupportedException("Path annotation translation exceeds bounds.");
        Frame(Metadata,boundary,viewport);
        Exact Origin(double a,double c,double translation)=>Exact.From(a)*Exact.From(Boundary.X)+Exact.From(c)*Exact.From(Boundary.Y)+Exact.From(translation)+Exact.From(Math.Min(a,0))*Exact.From(Boundary.Width)+Exact.From(Math.Min(c,0))*Exact.From(Boundary.Height);
        if(!Origin(m.A,m.C,m.E).EqualsDouble(boundary.X)||!Origin(m.B,m.D,m.F).EqualsDouble(boundary.Y)||!(Exact.From(Math.Abs(m.A))*Exact.From(Boundary.Width)+Exact.From(Math.Abs(m.C))*Exact.From(Boundary.Height)).EqualsDouble(boundary.Width)||!(Exact.From(Math.Abs(m.B))*Exact.From(Boundary.Width)+Exact.From(Math.Abs(m.D))*Exact.From(Boundary.Height)).EqualsDouble(boundary.Height))throw new NotSupportedException("Path annotation transformed full Boundary must be exactly representable.");
        double Scaled(double value)
        {
            var result=value*scale;
            if(!double.IsFinite(result)||!(Exact.From(value)*Exact.From(scale)).EqualsDouble(result))throw new NotSupportedException("Scaled annotation geometry must be exactly representable; no rounded path fallback.");return result;
        }
        double Axis(double a,double c,double x,double y)
        {
            var value=a!=0?x:y;if(a>0||c>0)return Scaled(value);
            var extent=a<0?Boundary.Width:Boundary.Height;var result=Scaled(extent)-Scaled(value);
            if(!((Exact.From(extent)-Exact.From(value))*Exact.From(scale)).EqualsDouble(result))throw new NotSupportedException("Flipped annotation local coordinate is not exactly representable; original geometry is retained by refusal.");return result;
        }
        var commands=geometry.Commands.Select(c=>new PathCommand(c.Operator,c.Operands.Chunk(2).SelectMany(v=>new[]{Axis(m.A,m.C,v[0],v[1]),Axis(m.B,m.D,v[0],v[1])}).ToArray()));var data=new PathData(commands);var raw=ToXml();raw.SetAttributeValue("ID",id);var a=raw.RequireElement("Appearance");a.SetAttributeValue("Boundary",boundary);var shape=a.RequireElement("PathObject");shape.SetAttributeValue("ID",graphicId);shape.SetAttributeValue("Boundary",new Box(0,0,boundary.Width,boundary.Height));shape.RequireElement("AbbreviatedData").Value=data.ToString();if(scale!=1&&Bool(shape,"Stroke",true))shape.SetAttributeValue("LineWidth",OfdXml.Number(Scaled(Number(shape,"LineWidth",.353))));shape.Element(OfdXml.Namespace+"Clips")?.Remove();if(PathAnnotation.ViewportClip(boundary,viewport)is{}clip)shape.Add(clip.ToXml());if(!appearanceVisible||shape.Attribute("Visible")!=null)shape.SetAttributeValue("Visible",XmlConvert.ToString(appearanceVisible));data=Geometry(shape,boundary);return new PathAppearanceAnnotation(raw,Metadata,boundary,viewport,appearanceVisible,data);
    }
}
