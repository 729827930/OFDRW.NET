using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Finite Direct axial paint: 2..16 opaque direct RGB8 knots.
/// Segment color spaces resolve independently against their document default.</summary>
public sealed class AxialShading
{
    public Point Start {get;}
    public Point End {get;}
    public OfdColor First {get;}
    public OfdColor Last {get;}
    public int Extend {get;}
    public IReadOnlyList<GradientStop> Stops {get;}
    public AxialShading(Point start,Point end,OfdColor first,OfdColor last,int extend=0)
        :this(start,end,new[]{new GradientStop(0,first),new GradientStop(1,last)},extend,true) { }
    public static AxialShading CreateWithStops(Point start,Point end,IEnumerable<GradientStop> stops,int extend=0)=>new(start,end,stops,extend,true);
    private AxialShading(Point start,Point end,IEnumerable<GradientStop> stops,int extend,bool _)
    {
        var dx=end.X-start.X;var dy=end.Y-start.Y;var length=dx*dx+dy*dy;
        if(new[]{start.X,start.Y,end.X,end.Y}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e6)||!double.IsFinite(length)||length<1e-12)throw new NotSupportedException("Axial axis must be bounded and nondegenerate.");
        if(extend is <0 or >3)throw new InvalidDataException("Axial Extend must be0..3.");
        Stops=GradientStops.Snapshot(stops);Start=start;End=end;First=Stops[0].Color;Last=Stops[^1].Color;Extend=extend;
    }
    public static AxialShading ParseColor(XElement color)
    {
        _=CompositeGraphicUnit.Measure(color);
        OfdNavigation.Check(color,color.Name.LocalName,"Alpha ColorSpace","AxialShd");if(color.Elements().Count()!=1)throw new NotSupportedException("Exactly one axial paint is required.");
        var axis=color.Elements().Single();OfdNavigation.Check(axis,"AxialShd","StartPoint EndPoint MapType Extend","Segment");
        if(((string?)axis.Attribute("MapType")??"Direct")!="Direct")throw new NotSupportedException("Only Direct axial paint is supported.");
        var stops=GradientStops.Parse(axis,color);
        return CreateWithStops(Point.Parse(axis.RequireAttribute("StartPoint")),Point.Parse(axis.RequireAttribute("EndPoint")),stops,axis.Attribute("Extend")is{}e?int.Parse(e.Value,System.Globalization.CultureInfo.InvariantCulture):0);
    }
    public XElement ToXml()=>OfdXml.Element("AxialShd",new XAttribute("StartPoint",Start),new XAttribute("EndPoint",End),new XAttribute("MapType","Direct"),new XAttribute("Extend",Extend),
        GradientStops.Xml(Stops));
}

/// <summary>Resolved endpoints remain bytes; interpolate channels in doubles until final output.</summary>
public sealed record ResolvedAxialShading(Point Start,Point End,Rgba First,Rgba Last,int Extend)
{
    public ResolvedColorRamp? Ramp {get;}
    public ResolvedAxialShading(Point start,Point end,ResolvedColorRamp ramp,int extend):this(start,end,ramp.Stops[0].Color,ramp.Stops[^1].Color,extend)=>Ramp=ramp;
    public bool Sample(Point local,out double red,out double green,out double blue)
    {
        var dx=End.X-Start.X;var dy=End.Y-Start.Y;var length=dx*dx+dy*dy;
        if(!double.IsFinite(length)||length<1e-12||Extend is <0 or >3)throw new InvalidDataException("Invalid resolved axial plan.");
        var t=((local.X-Start.X)*dx+(local.Y-Start.Y)*dy)/length;if(!double.IsFinite(t))throw new InvalidDataException("Unstable axial sample.");
        red=green=blue=0;if(t<0&&(Extend&1)==0||t>1&&(Extend&2)==0)return false;t=Math.Clamp(t,0,1);
        if(Ramp!=null){if(First!=Ramp.Stops[0].Color||Last!=Ramp.Stops[^1].Color)throw new InvalidDataException("Resolved gradient endpoints do not match its ramp.");Ramp.Sample(t,out red,out green,out blue);return true;}
        red=First.Red+(Last.Red-First.Red)*t;green=First.Green+(Last.Green-First.Green)*t;blue=First.Blue+(Last.Blue-First.Blue)*t;return true;
    }
}

/// <summary>Style.Fill RGB is unused when a typed gradient fill is present. Legacy solid-style queries refuse it.</summary>
public sealed record ResolvedPaintStyle(ResolvedGraphicStyle Style,ResolvedAxialShading? AxialFill=null)
{
    // Keep the original two-argument constructor and Deconstruct ABI.
    public ResolvedRadialShading? RadialFill {get;init;}
    public ResolvedTilingPattern? PatternFill {get;init;}
}
