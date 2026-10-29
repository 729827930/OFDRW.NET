using System.Xml.Linq;
using System.Xml;

namespace Ofdrw.Core;

public readonly record struct CompositeXmlCost(int Nodes,long Characters);

/// <summary>Immutable bounded single-level CompositeGraphicUnit. Width/Height clip content; they do not auto-fit it.</summary>
public sealed class CompositeGraphicUnit
{
    private readonly XElement xml;
    public OfdId Id { get; }
    public double Width { get; }
    public double Height { get; }
    public IReadOnlyList<GraphicObject> Objects { get; }
    public CompositeXmlCost Cost { get; }
    public XElement ToXml()=>new(xml);
    public static CompositeXmlCost Measure(XElement root)
    {
        var nodes=0;long chars=0;
        foreach(var e in root.DescendantsAndSelf())
        {
            if(++nodes>4096)throw new InvalidDataException("Composite definition/instance XML exceeds4096nodes.");
            chars+=e.Name.ToString().Length+16;
            foreach(var a in e.Attributes())chars+=a.Name.ToString().Length+a.Value.Length+4;
            foreach(var t in e.Nodes().OfType<XText>())chars+=t.Value.Length;
            if(chars>256*1024)throw new InvalidDataException("Composite definition/instance XML exceeds256KiCharacters.");
        }
        return new(nodes,chars);
    }
    private CompositeGraphicUnit(XElement source)
    {
        Cost=Measure(source);OfdNavigation.Check(source,"CompositeGraphicUnit","ID Width Height","Content");
        Id=OfdId.Parse(source.RequireAttribute("ID"));Width=OfdXml.ParseNumber(source.RequireAttribute("Width"));Height=OfdXml.ParseNumber(source.RequireAttribute("Height"));
        if(Width<.01||Height<.01||Width>5000||Height>5000)throw new NotSupportedException("Composite nominal dimensions require0.01..5000mm.");
        if(source.Elements().Count()!=1)throw new InvalidDataException("Composite resource requires exactly one Content.");
        var content=source.RequireElement("Content");OfdNavigation.Check(content,"Content","ID","PathObject TextObject ImageObject");
        var children=content.Elements().Take(65).ToArray();if(children.Length>64)throw new InvalidDataException("Composite resource exceeds64direct graphics; nesting is unsupported.");
        var ids=new HashSet<OfdId>{Id};if(content.Attribute("ID")is{}block&&!ids.Add(OfdId.Parse(block.Value)))throw new InvalidDataException("Composite Content ID collision.");
        foreach(var child in children)
        {
            ValidateLeaf(child);if(!ids.Add(OfdId.Parse(child.RequireAttribute("ID"))))throw new InvalidDataException("Composite child IDs must be unique.");
        }
        xml=new(source);Objects=Array.AsReadOnly(xml.RequireElement("Content").Elements().Select(e=>new GraphicObject(e)).ToArray());
    }
    public static CompositeGraphicUnit Parse(XElement source)=>new(source);
    public static CompositeGraphicUnit Create(OfdId id,double width,double height,IEnumerable<XElement> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);var items=objects.Take(65).ToArray();if(items.Length>64)throw new InvalidDataException("Composite resource exceeds64direct graphics.");
        return Parse(OfdXml.Element("CompositeGraphicUnit",new XAttribute("ID",id),new XAttribute("Width",OfdXml.Number(width)),new XAttribute("Height",OfdXml.Number(height)),OfdXml.Element("Content",items.Select(e=>new XElement(e)))));
    }
    private static void Check(XElement e,string attrs,string children,bool text=false)=>OfdNavigation.Check(e,e.Name.LocalName,attrs,children,text);
    private static void ValidateLeaf(XElement root)
    {
        foreach(var e in root.DescendantsAndSelf())
        {
            switch(e.Name.LocalName)
            {
                case"TextObject":Check(e,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale Stroke Fill","TextCode CGTransform FillColor StrokeColor Clips");break;
                case"PathObject":Check(e,"ID Boundary CTM DrawParam LineWidth Alpha Visible Stroke Fill Rule Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData FillColor StrokeColor Clips");break;
                case"ImageObject":Check(e,"ID Boundary CTM DrawParam Alpha Visible ResourceID","Clips");break;
                case"TextCode":Check(e,"X Y DeltaX DeltaY","",true);break;
                case"CGTransform":Check(e,"CodePosition CodeCount GlyphCount","Glyphs");break;
                case"AbbreviatedData":case"Glyphs":Check(e,"","",true);break;
                case"FillColor":case"StrokeColor":Check(e,"Value Index ColorSpace Alpha","");break;
                case"Clips":Check(e,"TransFlag","Clip");break;
                case"Clip":Check(e,"","Area");break;
                case"Area":Check(e,"CTM DrawParam","Path Text");if(e.Elements().Count()!=1)throw new InvalidDataException("Composite clip Area requires one shape.");break;
                case"Path":Check(e,"Stroke Fill Rule CTM LineWidth Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData");break;
                case"Text":Check(e,"Font Size HScale CTM Fill Stroke LineWidth Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform");break;
                default:throw new NotSupportedException("Nested composites/blocks/actions/unknown vector content are unsupported.");
            }
            foreach(var name in new[]{"Clips","AbbreviatedData","FillColor","StrokeColor","Glyphs"})OfdNavigation.Unique(e,name);
        }
        if(root.Element(OfdXml.Namespace+"Clips")is{}clips)ValidateClip(clips);
        OfdObjectLink.ValidateBoundary(Box.Parse(root.RequireAttribute("Boundary")));_=OfdId.Parse(root.RequireAttribute("ID"));var transform=GraphicStyle.Parse(root).Transform??AffineMatrix.Identity;
        var determinant=transform.A*transform.D-transform.B*transform.C;
        if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12||new[]{transform.A,transform.B,transform.C,transform.D}.Any(v=>Math.Abs(v)>1000)||Math.Abs(transform.E)>1e6||Math.Abs(transform.F)>1e6)throw new NotSupportedException("Composite child CTM must be bounded and nonsingular.");
        if(root.Name.LocalName=="ImageObject")_=OfdId.Parse(root.RequireAttribute("ResourceID"));
        if(root.Name.LocalName=="PathObject"){if(root.Element(OfdXml.Namespace+"AbbreviatedData")==null)throw new InvalidDataException("Composite path data missing.");var path=PathData.Parse(root.RequiredText("AbbreviatedData"));if(path.Commands.Count>16384||path.Commands.Any(c=>c.Operands.Any(v=>Math.Abs(v)>1e9)))throw new InvalidDataException("Composite path command/coordinate bounds exceeded.");}
        if(root.Name.LocalName=="TextObject"){_=OfdId.Parse(root.RequireAttribute("Font"));if(OfdXml.ParseNumber(root.RequireAttribute("Size"))<=0)throw new InvalidDataException("Composite font size must be positive.");}
    }
    /// <summary>Validate the first supported wrapper subset, before cloning any resource children.</summary>
    public static CompositeXmlCost ValidateInstance(GraphicObject owner,OfdId? layerDrawParameter=null)
    {
        if(owner.Name!=OfdXml.Namespace+"CompositeObject")throw new InvalidDataException("Expected CompositeObject.");
        var cost=owner.CompositeCost;var e=owner.ToXml();Check(e,"ID Boundary ResourceID CTM Alpha Visible","Clips");OfdNavigation.Unique(e,"Clips");
        _=OfdId.Parse(e.RequireAttribute("ID"));_=OfdId.Parse(e.RequireAttribute("ResourceID"));OfdObjectLink.ValidateBoundary(Box.Parse(e.RequireAttribute("Boundary")));
        if(layerDrawParameter!=null)throw new NotSupportedException("Composite host layer DrawParam inheritance is not implemented; explicit child styles are required.");
        if(e.Attribute("Alpha")is{}alpha&&byte.Parse(alpha.Value,System.Globalization.CultureInfo.InvariantCulture)!=255)throw new NotSupportedException("Composite group opacity is unsupported; wrapper Alpha must be255.");
        if(e.Attribute("Visible")is{}visible)_=XmlConvert.ToBoolean(visible.Value);
        var matrix=owner.Style.Transform??AffineMatrix.Identity;var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
        if(!OfdObjectLink.Rectilinear(matrix)||!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12||new[]{matrix.A,matrix.B,matrix.C,matrix.D}.Any(v=>Math.Abs(v)>1000)||Math.Abs(matrix.E)>1e6||Math.Abs(matrix.F)>1e6)throw new NotSupportedException("Composite wrapper CTM must be bounded nonsingular and axis-preserving.");
        // Validate clip structure even when the wrapper is hidden. No unknown flag/shape is dropped.
        if(e.Element(OfdXml.Namespace+"Clips")is{}clips)ValidateClip(clips);
        return cost;
    }
    private static void ValidateClip(XElement clips)
    {
        if(clips.Elements().Count()>128)throw new InvalidDataException("Composite clip groups exceed128.");
        foreach(var e in clips.DescendantsAndSelf())
        {
            switch(e.Name.LocalName)
            {
                case"Clips":Check(e,"TransFlag","Clip");break;
                case"Clip":Check(e,"","Area");if(e.Elements().Count()is <1 or >128)throw new InvalidDataException("Composite clip Area count outside1..128.");break;
                case"Area":Check(e,"CTM DrawParam","Path Text");if(e.Elements().Count()!=1)throw new InvalidDataException("Composite wrapper clip Area needs one shape.");break;
                case"Path":Check(e,"Stroke Fill Rule CTM LineWidth Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData");break;
                case"Text":Check(e,"Font Size HScale CTM Fill Stroke LineWidth Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform");break;
                case"TextCode":Check(e,"X Y DeltaX DeltaY","",true);break;
                case"CGTransform":Check(e,"CodePosition CodeCount GlyphCount","Glyphs");break;
                case"AbbreviatedData":case"Glyphs":Check(e,"","",true);break;
                default:throw new NotSupportedException("Unsupported Composite wrapper clip content.");
            }
            OfdNavigation.Unique(e,"AbbreviatedData");OfdNavigation.Unique(e,"Glyphs");
        }
    }
    /// <summary>Conservative projected clone cost used before allocating an expanded instance.</summary>
    public CompositeXmlCost ExpansionCost(CompositeXmlCost owner)=>new(checked(4*(Cost.Nodes+Objects.Count*(owner.Nodes+32))),checked(4*(Cost.Characters+Objects.Count*(owner.Characters+2048))));
    public IReadOnlyList<GraphicObject> Expand(GraphicObject owner,OfdId? layerDrawParameter=null)
    {
        var estimate=ExpansionCost(ValidateInstance(owner,layerDrawParameter));if(estimate.Nodes>100000||estimate.Characters>4*1024*1024)throw new InvalidDataException("One expanded composite exceeds bounded clone work.");
        var outer=owner.Boundary!.Value;var parent=owner.Style.Transform??AffineMatrix.Identity;var root=owner.ToXml();var visible=root.Attribute("Visible")is not{}v||XmlConvert.ToBoolean(v.Value);var result=new List<GraphicObject>();
        foreach(var child in Objects)
        {
            var e=child.ToXml();var before=child.Boundary!.Value;var original=child.Style.Transform??AffineMatrix.Identity;var move=new AffineMatrix(1,0,0,1,before.X,before.Y).Then(parent);
            e.SetAttributeValue("Boundary",outer);e.SetAttributeValue("CTM",original.Then(move));if(!visible)e.SetAttributeValue("Visible","false");
            var output=OfdXml.Element("Clips",new XAttribute("TransFlag","false"));
            void Add(ClipSet? set,AffineMatrix placement,AffineMatrix transform)
            {
                if(set==null)return;var x=set.ToXml();foreach(var group in x.Elements())
                {
                    var copy=new XElement(group);foreach(var area in copy.Elements())
                    {var matrix=area.Attribute("CTM")is{}a?AffineMatrix.Parse(a.Value):AffineMatrix.Identity;if(set.TransformWithObject)matrix=matrix.Then(transform);area.SetAttributeValue("CTM",matrix.Then(placement));}output.Add(copy);
                }
            }
            Add(child.Style.Clips,move,original);Add(owner.Style.Clips,AffineMatrix.Identity,parent);
            void Rectangle(Box b)
            {
                var path=new PathData([new("S",b.X,b.Y),new("L",b.X+b.Width,b.Y),new("L",b.X+b.Width,b.Y+b.Height),new("L",b.X,b.Y+b.Height),new("C")]);
                output.Add(ClipSet.Polygon(path,parent).ToXml().Elements().Select(x=>new XElement(x)));
            }
            Rectangle(before);Rectangle(new(0,0,Width,Height));
            if(output.Elements().Count()>128)throw new InvalidDataException("Expanded composite clip groups exceed128.");
            e.Elements(OfdXml.Namespace+"Clips").Remove();e.Add(output);result.Add(new(e));
        }
        return result.AsReadOnly();
    }
}

public sealed record CompositeObject(OfdId Id,Box Boundary,OfdId ResourceId,GraphicStyle? Style=null)
{
    public static CompositeObject Parse(XElement source)
    {
        _=CompositeGraphicUnit.Measure(source);var graphic=new GraphicObject(source);_=CompositeGraphicUnit.ValidateInstance(graphic);
        return new(graphic.Id!.Value,graphic.Boundary!.Value,graphic.ResourceId!.Value,graphic.Style);
    }
    public XElement ToXml()
    {
        var e=OfdXml.Element("CompositeObject",new XAttribute("ID",Id),new XAttribute("Boundary",Boundary),new XAttribute("ResourceID",ResourceId));Style?.Apply(e);
        _=CompositeGraphicUnit.ValidateInstance(new GraphicObject(e));return e;
    }
}
