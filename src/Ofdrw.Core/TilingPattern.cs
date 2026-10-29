using System.Xml.Linq;
namespace Ofdrw.Core;

/// <summary>Bounded Object/Normal affine pattern with one explicit opaque RGB8 polygon Path cell.
/// CellContent has no own ID; the inner named PathObject has a document definition ID.</summary>
public sealed class TilingPattern
{
    public OfdId CellId {get;}
    public double Width {get;} public double Height {get;}
    public double XStep {get;} public double YStep {get;}
    /// <summary>Applied to the arranged lattice before the owning object's transform and Boundary translation.</summary>
    public AffineMatrix Transform {get;}
    public PathData Polygon {get;} public OfdColor Ink {get;} public bool EvenOdd {get;}
    public int Edges {get;}
    private readonly Point[] vertices;
    public TilingPattern(OfdId cellId,double width,double height,PathData polygon,OfdColor ink,double? xStep=null,double? yStep=null,bool evenOdd=false)
        :this(cellId,width,height,polygon,ink,AffineMatrix.Identity,xStep,yStep,evenOdd){}
    public TilingPattern(OfdId cellId,double width,double height,PathData polygon,OfdColor ink,AffineMatrix transform,double? xStep=null,double? yStep=null,bool evenOdd=false)
    {
        cellId.Validate();ArgumentNullException.ThrowIfNull(polygon);ArgumentNullException.ThrowIfNull(ink);
        Transform=transform;
        var determinant=Transform.A*Transform.D-Transform.B*Transform.C;
        if(new[]{Transform.A,Transform.B,Transform.C,Transform.D,Transform.E,Transform.F}.Any(v=>Math.Abs(v)>1e6)||Math.Abs(determinant)<1e-12||new[]{Transform.D,Transform.B,Transform.C,Transform.A}.Any(v=>Math.Abs(v/determinant)>1e6))throw new NotSupportedException("Pattern CTM requires bounded coefficients and inverse linear coefficients within1000000 and determinant magnitude at least1e-12.");
        if(!double.IsFinite(width)||!double.IsFinite(height)||width<.01||height<.01||width>1000||height>1000)throw new NotSupportedException("Pattern cell dimensions require0.01..1000mm.");
        if(xStep is{}x&&(!double.IsFinite(x)||Math.Abs(x)>10000)||yStep is{}y&&(!double.IsFinite(y)||Math.Abs(y)>10000))throw new NotSupportedException("Pattern steps must be finite and bounded by10000mm.");
        if(!ink.IsBasic||ink.Values is not{Count:3}||ink.Index!=null||ink.Alpha!=255||ink.Values.Any(v=>v is<0 or>255))throw new NotSupportedException("Pattern cell ink requires opaque direct RGB8.");
        var commands=polygon.Commands;if(commands.Count is<4 or>66||commands[0].Operator is not("M"or"S")||commands[^1].Operator!="C"||commands.Skip(1).SkipLast(1).Any(c=>c.Operator!="L"))throw new NotSupportedException("Pattern cell requires one explicitly closed straight polygon, at most64vertices.");
        var vertices=commands.Take(commands.Count-1).Select(c=>new Point(c.Operands[0],c.Operands[1])).ToList();if(vertices.Count>1&&vertices[^1]==vertices[0])vertices.RemoveAt(vertices.Count-1);
        if(vertices.Count is<3 or>64||vertices.Any(p=>p.X<0||p.Y<0||p.X>width||p.Y>height))throw new NotSupportedException("Pattern polygon vertices must lie inside the cell.");
        double Cross(Point a,Point b,Point c)=>(b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
        bool On(Point p,Point a,Point b)=>Cross(a,b,p)==0&&p.X>=Math.Min(a.X,b.X)&&p.X<=Math.Max(a.X,b.X)&&p.Y>=Math.Min(a.Y,b.Y)&&p.Y<=Math.Max(a.Y,b.Y);
        bool Intersects(Point a,Point b,Point c,Point d){var x1=Cross(a,b,c);var x2=Cross(a,b,d);var y1=Cross(c,d,a);var y2=Cross(c,d,b);return x1*x2<0&&y1*y2<0||On(c,a,b)||On(d,a,b)||On(a,c,d)||On(b,c,d);}
        double area=0;for(var i=0;i<vertices.Count;i++){var a=vertices[i];var b=vertices[(i+1)%vertices.Count];if(a==b)throw new InvalidDataException("Zero-length pattern edge.");area+=a.X*b.Y-b.X*a.Y;for(var j=i+1;j<vertices.Count;j++)if(j!=i+1&&!(i==0&&j==vertices.Count-1)&&Intersects(a,b,vertices[j],vertices[(j+1)%vertices.Count]))throw new NotSupportedException("Pattern polygon must be simple, without touching or crossing nonadjacent edges.");}
        if(Math.Abs(area)<1e-12)throw new NotSupportedException("Pattern polygon is degenerate.");
        CellId=cellId;Width=width;Height=height;XStep=Math.Max(xStep??width,width);YStep=Math.Max(yStep??height,height);Polygon=polygon;Ink=ink;EvenOdd=evenOdd;this.vertices=vertices.ToArray();Edges=vertices.Count;
    }
    public static TilingPattern ParseColor(XElement color)
    {
        var cost=CompositeGraphicUnit.Measure(color);if(cost.Nodes>64||cost.Characters>16384)throw new InvalidDataException("Pattern XML budget exceeded.");
        OfdNavigation.Check(color,color.Name.LocalName,"Alpha ColorSpace","Pattern");if(color.Elements().Count()!=1)throw new InvalidDataException("Exactly one Pattern required.");var p=color.Elements().Single();OfdNavigation.Check(p,"Pattern","Width Height XStep YStep RelativeTo ReflectMethod CTM","CellContent");
        if(((string?)p.Attribute("RelativeTo")??"Object")!="Object"||((string?)p.Attribute("ReflectMethod")??"Normal")!="Normal")throw new NotSupportedException("Pattern supports Object/Normal only.");
        if(p.Elements().Count()!=1)throw new InvalidDataException("Pattern requires one CellContent.");var cell=p.Elements().Single();OfdNavigation.Check(cell,"CellContent","","PathObject");if(cell.Elements().Count()!=1)throw new NotSupportedException("Pattern cell supports exactly one PathObject.");var path=cell.Elements().Single();OfdNavigation.Check(path,"PathObject","ID Boundary Stroke Fill Rule Alpha Visible","FillColor AbbreviatedData");
        if((string?)path.Attribute("Stroke")!="false"||(string?)path.Attribute("Fill")!="true"||path.Attribute("Alpha")is{}a&&byte.Parse(a.Value,System.Globalization.CultureInfo.InvariantCulture)!=255||path.Attribute("Visible")is{}v&&!System.Xml.XmlConvert.ToBoolean(v.Value))throw new NotSupportedException("Pattern cell must be explicitly filled, unstroked, opaque and visible.");
        OfdNavigation.Unique(path,"FillColor");OfdNavigation.Unique(path,"AbbreviatedData");if(path.Elements().Count()!=2)throw new InvalidDataException("Pattern cell requires exactly FillColor and AbbreviatedData.");var fill=path.RequireElement("FillColor");OfdNavigation.Check(fill,"FillColor","Value ColorSpace Alpha","");var data=path.RequireElement("AbbreviatedData");OfdNavigation.Check(data,"AbbreviatedData","","",true);
        double N(string n)=>OfdXml.ParseNumber(p.RequireAttribute(n));var width=N("Width");var height=N("Height");if(Box.Parse(path.RequireAttribute("Boundary"))!=new Box(0,0,width,height))throw new NotSupportedException("Pattern cell Path Boundary must equal the cell rectangle.");
        var rule=(string?)path.Attribute("Rule")??"NonZero";if(rule is not("NonZero"or"Even-Odd"))throw new InvalidDataException("Unknown pattern fill rule.");
        return new(OfdId.Parse(path.RequireAttribute("ID")),width,height,PathData.Parse(data.Value),OfdColor.Parse(fill),p.Attribute("CTM")is{}m?AffineMatrix.Parse(m.Value):AffineMatrix.Identity,p.Attribute("XStep")is{}xs?OfdXml.ParseNumber(xs.Value):null,p.Attribute("YStep")is{}ys?OfdXml.ParseNumber(ys.Value):null,rule=="Even-Odd");
    }
    public XElement ToXml()=>OfdXml.Element("Pattern",new XAttribute("Width",OfdXml.Number(Width)),new XAttribute("Height",OfdXml.Number(Height)),new XAttribute("XStep",OfdXml.Number(XStep)),new XAttribute("YStep",OfdXml.Number(YStep)),new XAttribute("RelativeTo","Object"),new XAttribute("ReflectMethod","Normal"),Transform==AffineMatrix.Identity?null:new XAttribute("CTM",Transform),OfdXml.Element("CellContent",new PathObject(CellId,new(0,0,Width,Height),Polygon,Stroke:false,Fill:true,EvenOdd:EvenOdd,Style:new(FillColor:Ink)).ToXml()));
    internal bool Contains(Point local)
    {
        if(Transform!=AffineMatrix.Identity){var m=Transform;var determinant=m.A*m.D-m.B*m.C;var dx=local.X-m.E;var dy=local.Y-m.F;local=new((m.D*dx-m.C*dy)/determinant,(-m.B*dx+m.A*dy)/determinant);}
        if(Math.Abs(local.X)>1e6||Math.Abs(local.Y)>1e6)throw new NotSupportedException("Pattern local coordinate precision limit exceeded.");
        var x=local.X-Math.Floor(local.X/XStep)*XStep;var y=local.Y-Math.Floor(local.Y/YStep)*YStep;
        if(x<0||y<0||x>=Width||y>=Height)return false;
        var winding=0;for(var i=0;i<vertices.Length;i++)
        {
            var a=vertices[i];var b=vertices[(i+1)%vertices.Length];var cross=(b.X-a.X)*(y-a.Y)-(x-a.X)*(b.Y-a.Y);
            // Half-open scan convention: include the left/top crossing, exclude right/bottom.
            if(a.Y<=y&&b.Y>y&&cross>0)winding++;else if(a.Y>y&&b.Y<=y&&cross<0)winding--;
        }
        return EvenOdd?(winding&1)!=0:winding!=0;
    }
}
public sealed record ResolvedTilingPattern(TilingPattern Definition,Rgba Ink)
{
    public bool Sample(Point local,out double red,out double green,out double blue){red=Ink.Red;green=Ink.Green;blue=Ink.Blue;return Definition.Contains(local);}
}
