using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Finite Direct axial paint: exactly two opaque basic RGB8 endpoints.
/// Segment color spaces resolve independently against their document default.</summary>
public sealed class AxialShading
{
    public Point Start {get;}
    public Point End {get;}
    public OfdColor First {get;}
    public OfdColor Last {get;}
    public int Extend {get;}
    public AxialShading(Point start,Point end,OfdColor first,OfdColor last,int extend=0)
    {
        var dx=end.X-start.X;var dy=end.Y-start.Y;var length=dx*dx+dy*dy;
        if(new[]{start.X,start.Y,end.X,end.Y}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e6)||!double.IsFinite(length)||length<1e-12)throw new NotSupportedException("Axial axis must be bounded and nondegenerate.");
        if(extend is <0 or >3)throw new InvalidDataException("Axial Extend must be0..3.");
        ValidateStop(first);ValidateStop(last);Start=start;End=end;First=first;Last=last;Extend=extend;
    }
    private static void ValidateStop(OfdColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        if(!color.IsBasic||color.Values is not{Count:3}||color.Index!=null||color.Alpha!=255||color.Values.Any(v=>v is <0 or >255))throw new NotSupportedException("Axial stops require opaque direct RGB8 triples.");
    }
    public static AxialShading ParseColor(XElement color)
    {
        var cost=CompositeGraphicUnit.Measure(color);if(cost.Nodes>32||cost.Characters>8192)throw new InvalidDataException("Axial paint XML limit exceeded.");
        OfdNavigation.Check(color,color.Name.LocalName,"Alpha ColorSpace","AxialShd");if(color.Elements().Count()!=1)throw new NotSupportedException("Exactly one axial paint is required.");
        var axis=color.Elements().Single();OfdNavigation.Check(axis,"AxialShd","StartPoint EndPoint MapType Extend","Segment");
        if(((string?)axis.Attribute("MapType")??"Direct")!="Direct")throw new NotSupportedException("Only Direct axial paint is supported.");
        var stops=axis.Elements().ToArray();if(stops.Length!=2)throw new NotSupportedException("Exactly two axial stops are supported.");var values=new OfdColor[2];
        for(var i=0;i<2;i++)
        {
            var stop=stops[i];OfdNavigation.Check(stop,"Segment","Position","Color");if(stop.Elements().Count()!=1)throw new InvalidDataException("An axial Segment requires one Color.");
            if(stop.Attribute("Position")is{}position&&OfdXml.ParseNumber(position.Value)!=i)throw new NotSupportedException("Axial endpoint positions must be0 and1.");
            var value=stop.Elements().Single();OfdNavigation.Check(value,"Color","Value ColorSpace Alpha","");values[i]=OfdColor.Parse(value);ValidateStop(values[i]);
        }
        return new(Point.Parse(axis.RequireAttribute("StartPoint")),Point.Parse(axis.RequireAttribute("EndPoint")),values[0],values[1],axis.Attribute("Extend")is{}e?int.Parse(e.Value,System.Globalization.CultureInfo.InvariantCulture):0);
    }
    public XElement ToXml()=>OfdXml.Element("AxialShd",new XAttribute("StartPoint",Start),new XAttribute("EndPoint",End),new XAttribute("MapType","Direct"),new XAttribute("Extend",Extend),
        OfdXml.Element("Segment",new XAttribute("Position",0),First.ToXml("Color")),OfdXml.Element("Segment",new XAttribute("Position",1),Last.ToXml("Color")));
}

/// <summary>Resolved endpoints remain bytes; interpolate channels in doubles until final output.</summary>
public sealed record ResolvedAxialShading(Point Start,Point End,Rgba First,Rgba Last,int Extend)
{
    public bool Sample(Point local,out double red,out double green,out double blue)
    {
        var dx=End.X-Start.X;var dy=End.Y-Start.Y;var length=dx*dx+dy*dy;
        if(!double.IsFinite(length)||length<1e-12||Extend is <0 or >3)throw new InvalidDataException("Invalid resolved axial plan.");
        var t=((local.X-Start.X)*dx+(local.Y-Start.Y)*dy)/length;if(!double.IsFinite(t))throw new InvalidDataException("Unstable axial sample.");
        red=green=blue=0;if(t<0&&(Extend&1)==0||t>1&&(Extend&2)==0)return false;t=Math.Clamp(t,0,1);
        red=First.Red+(Last.Red-First.Red)*t;green=First.Green+(Last.Green-First.Green)*t;blue=First.Blue+(Last.Blue-First.Blue)*t;return true;
    }
}

/// <summary>Style.Fill RGB is unused when a typed gradient fill is present. Legacy solid-style queries refuse it.</summary>
public sealed record ResolvedPaintStyle(ResolvedGraphicStyle Style,ResolvedAxialShading? AxialFill=null)
{
    // Keep the original two-argument constructor and Deconstruct ABI.
    public ResolvedRadialShading? RadialFill {get;init;}
}
