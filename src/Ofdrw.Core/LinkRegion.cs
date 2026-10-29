using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One explicitly closed axis-aligned rectangle. Region Area is not a drawing Clip Area.</summary>
public sealed class OfdLinkRegion
{
    private readonly XElement xml;
    public Box Rectangle { get; }
    public XElement ToXml()=>new(xml);
    public OfdLinkRegion(Box rectangle)
    {
        OfdObjectLink.ValidateBoundary(rectangle);Rectangle=rectangle;
        var x=rectangle.X;var y=rectangle.Y;var right=x+rectangle.Width;var bottom=y+rectangle.Height;
        xml=OfdXml.Element("Region",OfdXml.Element("Area",new XAttribute("Start",new Point(x,y)),
            OfdXml.Element("Line",new XAttribute("Point1",new Point(right,y))),
            OfdXml.Element("Line",new XAttribute("Point1",new Point(right,bottom))),
            OfdXml.Element("Line",new XAttribute("Point1",new Point(x,bottom))),OfdXml.Element("Close")));
    }
    private OfdLinkRegion(XElement source,Box rectangle){xml=new(source);Rectangle=rectangle;}
    public static OfdLinkRegion Parse(XElement region)
    {
        if(region.Elements().Take(2).Count()!=1)throw new NotSupportedException("Explicit link Region supports exactly one rectangular Area; unions/holes are unimplemented.");
        OfdNavigation.Check(region,"Region","","Area");
        var area=region.Elements().Single();
        var commands=area.Elements().Take(6).ToArray();if(commands.Length is not(4 or 5)||commands[^1].Name!=OfdXml.Namespace+"Close")throw new NotSupportedException("Link Area requires three rectangle edges and Close, optionally an explicit return edge.");
        OfdNavigation.Check(area,"Area","Start","Line Close");
        static Point Read(XElement e,string name)
        {var value=e.RequireAttribute(name);if(value.Length>256)throw new InvalidDataException("Link Region point exceeds256characters.");return Point.Parse(value);}
        var points=new List<Point>{Read(area,"Start")};
        foreach(var command in commands[..^1]){OfdNavigation.Check(command,"Line","Point1","");points.Add(Read(command,"Point1"));}
        OfdNavigation.Check(commands[^1],"Close","","");
        if(points.Count==5){if(points[^1]!=points[0])throw new NotSupportedException("Explicit rectangle return edge must end exactly at Start.");points.RemoveAt(4);}
        var x=points.Min(p=>p.X);var y=points.Min(p=>p.Y);var right=points.Max(p=>p.X);var bottom=points.Max(p=>p.Y);
        var box=new Box(x,y,right-x,bottom-y);OfdObjectLink.ValidateBoundary(box);
        var corners=new HashSet<Point>{new(x,y),new(right,y),new(right,bottom),new(x,bottom)};
        if(points.Distinct().Count()!=4||!corners.SetEquals(points))throw new NotSupportedException("Only exact rectangle corners are supported; no bounding envelope is inferred.");
        for(var i=0;i<4;i++){var a=points[i];var b=points[(i+1)%4];if(!((a.X==b.X)^(a.Y==b.Y)))throw new NotSupportedException("Link Region edges must be nondegenerate and axis-aligned in contour order.");}
        return new(region,box);
    }
    /// <summary>Resolve object-internal path coordinates from the Boundary upper-left (§8.1.4).
    /// Graphic CTM participation in action Regions is not established; only identity is supported.</summary>
    public Box ToPageBox(Box boundary)
    {
        ValidateOwner(boundary,AffineMatrix.Identity);
        var result=new Box(boundary.X+Rectangle.X,boundary.Y+Rectangle.Y,Rectangle.Width,Rectangle.Height);
        OfdObjectLink.ValidateBoundary(result);return result;
    }
    /// <summary>Region data are object-local, independently of the host/template PageArea origin.</summary>
    public void ValidateOwner(Box boundary,AffineMatrix matrix)
    {
        OfdObjectLink.ValidateBoundary(boundary);
        if(matrix!=AffineMatrix.Identity)throw new NotSupportedException("Explicit link Region requires identity graphic CTM; CTM participation in activation geometry is unimplemented.");
        OfdObjectLink.ValidateViewport(Rectangle,new(new Box(0,0,boundary.Width,boundary.Height)));
    }
}
