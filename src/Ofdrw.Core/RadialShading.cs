using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Direct concentric circular paint with two opaque direct RGB8 stops.
/// Nonconcentric/elliptical/repeated maps require additional semantics and refuse.</summary>
public sealed class RadialShading
{
    public Point Center {get;}
    public double StartRadius {get;}
    public double EndRadius {get;}
    public OfdColor First {get;}
    public OfdColor Last {get;}
    public int Extend {get;}
    public RadialShading(Point center,double startRadius,double endRadius,OfdColor first,OfdColor last,int extend=0)
    {
        ValidateGeometry(center,startRadius,endRadius,extend);ValidateStop(first);ValidateStop(last);
        Center=center;StartRadius=startRadius;EndRadius=endRadius;First=first;Last=last;Extend=extend;
    }
    internal static void ValidateGeometry(Point center,double first,double last,int extend)
    {
        if(!double.IsFinite(center.X)||!double.IsFinite(center.Y)||Math.Abs(center.X)>1e6||Math.Abs(center.Y)>1e6||!double.IsFinite(first)||!double.IsFinite(last)||first<0||last>1e6||last-first<1e-6)throw new NotSupportedException("Radial paint requires bounded concentric circles with0<=startRadius<endRadius and a stable radius interval.");
        if(extend is <0 or >3)throw new InvalidDataException("Radial Extend must be0..3.");
    }
    private static void ValidateStop(OfdColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        if(!color.IsBasic||color.Values is not{Count:3}||color.Index!=null||color.Alpha!=255||color.Values.Any(v=>v is <0 or >255))throw new NotSupportedException("Radial stops require opaque direct RGB8 triples.");
    }
    public static RadialShading ParseColor(XElement color)
    {
        var cost=CompositeGraphicUnit.Measure(color);if(cost.Nodes>32||cost.Characters>8192)throw new InvalidDataException("Radial paint XML limit exceeded.");
        OfdNavigation.Check(color,color.Name.LocalName,"Alpha ColorSpace","RadialShd");if(color.Elements().Count()!=1)throw new NotSupportedException("Exactly one radial paint is required.");
        var radial=color.Elements().Single();OfdNavigation.Check(radial,"RadialShd","StartPoint EndPoint StartRadius EndRadius Eccentricity Angle MapType Extend","Segment");
        if(((string?)radial.Attribute("MapType")??"Direct")!="Direct")throw new NotSupportedException("Only Direct radial paint is supported.");
        double Number(string name,double missing)=>radial.Attribute(name)is{}a?OfdXml.ParseNumber(a.Value):missing;
        var center=Point.Parse(radial.RequireAttribute("StartPoint"));if(center!=Point.Parse(radial.RequireAttribute("EndPoint"))||Number("Eccentricity",0)!=0||Number("Angle",0)!=0)throw new NotSupportedException("Only concentric circular radial paint with zero eccentricity/angle is supported.");
        var stops=radial.Elements().ToArray();if(stops.Length!=2)throw new NotSupportedException("Exactly two radial stops are supported.");var colors=new OfdColor[2];
        for(var i=0;i<2;i++)
        {
            var stop=stops[i];OfdNavigation.Check(stop,"Segment","Position","Color");if(stop.Elements().Count()!=1)throw new InvalidDataException("A radial Segment requires one Color.");
            if(stop.Attribute("Position")is{}p&&OfdXml.ParseNumber(p.Value)!=i)throw new NotSupportedException("Radial endpoint positions must be0 and1.");
            var value=stop.Elements().Single();OfdNavigation.Check(value,"Color","Value ColorSpace Alpha","");colors[i]=OfdColor.Parse(value);ValidateStop(colors[i]);
        }
        return new(center,Number("StartRadius",0),OfdXml.ParseNumber(radial.RequireAttribute("EndRadius")),colors[0],colors[1],radial.Attribute("Extend")is{}e?int.Parse(e.Value,System.Globalization.CultureInfo.InvariantCulture):0);
    }
    public XElement ToXml()=>OfdXml.Element("RadialShd",new XAttribute("StartPoint",Center),new XAttribute("EndPoint",Center),new XAttribute("StartRadius",OfdXml.Number(StartRadius)),new XAttribute("EndRadius",OfdXml.Number(EndRadius)),new XAttribute("Eccentricity",0),new XAttribute("Angle",0),new XAttribute("MapType","Direct"),new XAttribute("Extend",Extend),
        OfdXml.Element("Segment",new XAttribute("Position",0),First.ToXml("Color")),OfdXml.Element("Segment",new XAttribute("Position",1),Last.ToXml("Color")));
}

/// <summary>Sample in the original object-local circular frame. Defer channel quantization.</summary>
public sealed record ResolvedRadialShading(Point Center,double StartRadius,double EndRadius,Rgba First,Rgba Last,int Extend)
{
    public bool Sample(Point local,out double red,out double green,out double blue)
    {
        RadialShading.ValidateGeometry(Center,StartRadius,EndRadius,Extend);
        var x=local.X-Center.X;var y=local.Y-Center.Y;var distance=Math.Sqrt(x*x+y*y);var t=(distance-StartRadius)/(EndRadius-StartRadius);
        if(!double.IsFinite(t))throw new InvalidDataException("Unstable radial sample.");
        red=green=blue=0;if(t<0&&(Extend&1)==0||t>1&&(Extend&2)==0)return false;t=Math.Clamp(t,0,1);
        red=First.Red+(Last.Red-First.Red)*t;green=First.Green+(Last.Green-First.Green)*t;blue=First.Blue+(Last.Blue-First.Blue)*t;return true;
    }
}
