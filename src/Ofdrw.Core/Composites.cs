using System.Xml.Linq;
using System.Xml;

namespace Ofdrw.Core;

public readonly record struct CompositeXmlCost(int Nodes,long Characters);

/// <summary>Immutable bounded CompositeGraphicUnit with transparent PageBlock structure.
/// Nested references require scoped, budgeted reader expansion. Width/Height clip content, without auto-fit.</summary>
public sealed class CompositeGraphicUnit
{
    private readonly XElement xml;
    public OfdId Id { get; }
    public double Width { get; }
    public double Height { get; }
    public IReadOnlyList<GraphicObject> Objects { get; }
    public IReadOnlyList<PageBlockEntry> Entries { get; }
    public CompositeXmlCost Cost { get; }
    public XElement ToXml()=>new(xml);
    public static CompositeXmlCost Measure(XElement root)
    {
        return XmlSnapshot.Measure(root,4096,256*1024);
    }
    private CompositeGraphicUnit(XElement source)
    {
        Cost=Measure(source);OfdNavigation.Check(source,"CompositeGraphicUnit","ID Width Height","Content");
        Id=OfdId.Parse(source.RequireAttribute("ID"));Width=OfdXml.ParseNumber(source.RequireAttribute("Width"));Height=OfdXml.ParseNumber(source.RequireAttribute("Height"));
        if(Width<.01||Height<.01||Width>5000||Height>5000)throw new NotSupportedException("Composite nominal dimensions require0.01..5000mm.");
        if(source.Elements().Count()!=1)throw new InvalidDataException("Composite resource requires exactly one Content.");
        var content=source.RequireElement("Content");OfdNavigation.Check(content,"Content","ID","PageBlock PathObject TextObject ImageObject CompositeObject");
        var structure=PageBlockTree.Measure(content,true,true);
        if(structure.Blocks>64||structure.Objects>64)throw new InvalidDataException("Composite resource exceeds64blocks/64graphic leaves.");
        var children=content.Descendants().Where(e=>e.Name.Namespace==OfdXml.Namespace&&e.Name.LocalName is "PathObject"or"TextObject"or"ImageObject"or"CompositeObject").ToArray();
        var ids=new HashSet<OfdId>{Id};if(content.Attribute("ID")is{}block&&!ids.Add(OfdId.Parse(block.Value)))throw new InvalidDataException("Composite Content ID collision.");
        foreach(var group in content.Descendants(OfdXml.Namespace+"PageBlock"))if(!ids.Add(OfdId.Parse(group.RequireAttribute("ID"))))throw new InvalidDataException("Composite group IDs must be unique.");
        foreach(var child in children)
        {
            ValidateLeaf(child);if(!ids.Add(OfdId.Parse(child.RequireAttribute("ID"))))throw new InvalidDataException("Composite child IDs must be unique.");
        }
        xml=new(source);Entries=PageBlockTree.Entries(xml.RequireElement("Content"));Objects=Array.AsReadOnly(PageBlockTree.Leaves(Entries).ToArray());
    }
    public static CompositeGraphicUnit Parse(XElement source)=>new(source);
    public static CompositeGraphicUnit Create(OfdId id,double width,double height,IEnumerable<XElement> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);var items=objects.Take(129).ToArray();if(items.Length>128)throw new InvalidDataException("Composite resource input member budget exceeded.");
        long nodes=4,chars=256;foreach(var item in items){var cost=Measure(item);nodes+=cost.Nodes;chars+=cost.Characters;if(nodes>4096||chars>256*1024)throw new InvalidDataException("Composite input budget exceeded before cloning.");}
        return Parse(OfdXml.Element("CompositeGraphicUnit",new XAttribute("ID",id),new XAttribute("Width",OfdXml.Number(width)),new XAttribute("Height",OfdXml.Number(height)),OfdXml.Element("Content",items.Select(e=>new XElement(e)))));
    }
    private static void Check(XElement e,string attrs,string children,bool text=false)=>OfdNavigation.Check(e,e.Name.LocalName,attrs,children,text);
    private static void ValidateLeaf(XElement root)
    {
        if(root.Name==OfdXml.Namespace+"CompositeObject"){_=ValidateInstance(new GraphicObject(root));return;}
        foreach(var e in root.DescendantsAndSelf())
        {
            switch(e.Name.LocalName)
            {
                case"TextObject":Check(e,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Stroke Fill","TextCode CGTransform FillColor StrokeColor Clips");_=TextOrientation.Parse((string?)e.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)e.Attribute("ReadDirection"));break;
                case"PathObject":Check(e,"ID Boundary CTM DrawParam LineWidth Alpha Visible Stroke Fill Rule Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData FillColor StrokeColor Clips");break;
                case"ImageObject":Check(e,"ID Boundary CTM DrawParam Alpha Visible ResourceID ImageMask Substitution","Clips");break;
                case"TextCode":Check(e,"X Y DeltaX DeltaY","",true);break;
                case"CGTransform":Check(e,"CodePosition CodeCount GlyphCount","Glyphs");break;
                case"AbbreviatedData":case"Glyphs":Check(e,"","",true);break;
                case"FillColor":case"StrokeColor":
                    if(e.HasElements){if(e.Name.LocalName!="FillColor"||e.Parent?.Name!=OfdXml.Namespace+"PathObject")throw new NotSupportedException("Vector axial paint requires inline Path fill.");if(e.Element(OfdXml.Namespace+"Pattern")!=null)_=TilingPattern.ParseColor(e);else if(e.Element(OfdXml.Namespace+"RadialShd")!=null)_=RadialShading.ParseColor(e);else _=AxialShading.ParseColor(e);}else Check(e,"Value Index ColorSpace Alpha","");break;
                case"Pattern":Check(e,"Width Height XStep YStep RelativeTo ReflectMethod CTM","CellContent");break;
                case"CellContent":Check(e,"","PathObject");break;
                case"AxialShd":if(e.Parent?.Name!=OfdXml.Namespace+"FillColor")throw new NotSupportedException("Axial outside fill.");Check(e,"StartPoint EndPoint MapType Extend","Segment");break;
                case"RadialShd":if(e.Parent?.Name!=OfdXml.Namespace+"FillColor")throw new NotSupportedException("Radial outside fill.");Check(e,"StartPoint EndPoint StartRadius EndRadius Eccentricity Angle MapType Extend","Segment");break;
                case"Segment":if(e.Parent?.Name!=OfdXml.Namespace+"AxialShd"&&e.Parent?.Name!=OfdXml.Namespace+"RadialShd")throw new NotSupportedException("Segment outside axial.");Check(e,"Position","Color");break;
                case"Color":if(e.Parent?.Name!=OfdXml.Namespace+"Segment")throw new NotSupportedException("Color outside Segment.");Check(e,"Value ColorSpace Alpha","");break;
                case"Clips":Check(e,"TransFlag","Clip");break;
                case"Clip":Check(e,"","Area");break;
                case"Area":Check(e,"CTM DrawParam","Path Text");if(e.Elements().Count()!=1)throw new InvalidDataException("Composite clip Area requires one shape.");break;
                case"Path":Check(e,"Stroke Fill Rule CTM LineWidth Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData");break;
                case"Text":Check(e,"Font Size HScale CharDirection ReadDirection CTM Fill Stroke LineWidth Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform");_=TextOrientation.Parse((string?)e.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)e.Attribute("ReadDirection"));break;
                default:throw new NotSupportedException("Nested composites/blocks/actions/unknown vector content are unsupported.");
            }
            foreach(var name in new[]{"Clips","AbbreviatedData","FillColor","StrokeColor","Glyphs"})OfdNavigation.Unique(e,name);
        }
        if(root.Element(OfdXml.Namespace+"Clips")is{}clips)ValidateClip(clips);
        OfdObjectLink.ValidateBoundary(Box.Parse(root.RequireAttribute("Boundary")));_=OfdId.Parse(root.RequireAttribute("ID"));var transform=GraphicStyle.Parse(root).Transform??AffineMatrix.Identity;
        var determinant=transform.A*transform.D-transform.B*transform.C;
        if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12||new[]{transform.A,transform.B,transform.C,transform.D}.Any(v=>Math.Abs(v)>1000)||Math.Abs(transform.E)>1e6||Math.Abs(transform.F)>1e6)throw new NotSupportedException("Composite child CTM must be bounded and nonsingular.");
        if(root.Name.LocalName=="ImageObject"){_=OfdId.Parse(root.RequireAttribute("ResourceID"));if(root.Attribute("ImageMask")is{}mask)_=OfdId.Parse(mask.Value);if(root.Attribute("Substitution")is{}alternate)_=OfdId.Parse(alternate.Value);}
        if(root.Name.LocalName=="PathObject"){if(root.Element(OfdXml.Namespace+"AbbreviatedData")==null)throw new InvalidDataException("Composite path data missing.");var path=PathData.Parse(root.RequiredText("AbbreviatedData"));if(path.Commands.Count>16384||path.Commands.Any(c=>c.Operands.Any(v=>Math.Abs(v)>1e9)))throw new InvalidDataException("Composite path command/coordinate bounds exceeded.");}
        if(root.Name.LocalName=="TextObject"){_=OfdId.Parse(root.RequireAttribute("Font"));if(OfdXml.ParseNumber(root.RequireAttribute("Size"))<=0)throw new InvalidDataException("Composite font size must be positive.");}
    }
    /// <summary>Validate the first supported wrapper subset, before cloning any resource children.</summary>
    public static CompositeXmlCost ValidateInstance(GraphicObject owner,OfdId? layerDrawParameter=null)
    {
        if(owner.Name!=OfdXml.Namespace+"CompositeObject")throw new InvalidDataException("Expected CompositeObject.");
        var cost=owner.CompositeCost;var e=owner.ToXml();Check(e,"ID Boundary ResourceID CTM Alpha Visible DrawParam LineWidth Cap Join DashPattern DashOffset MiterLimit","Clips");OfdNavigation.Unique(e,"Clips");
        _=OfdId.Parse(e.RequireAttribute("ID"));_=OfdId.Parse(e.RequireAttribute("ResourceID"));OfdObjectLink.ValidateBoundary(Box.Parse(e.RequireAttribute("Boundary")));
        layerDrawParameter?.Validate(); // Reader validates the actual document-scoped dependency closure.
        var style=owner.Style;style.DrawParameter?.Validate();new DrawingParameterDefinition(LineWidth:style.LineWidth,Cap:style.Cap,Join:style.Join,DashPattern:style.DashPattern,DashOffset:style.DashOffset,MiterLimit:style.MiterLimit).Validate();
        if(e.Attribute("Alpha")is{}alpha&&byte.Parse(alpha.Value,System.Globalization.CultureInfo.InvariantCulture)!=255)throw new NotSupportedException("Composite group opacity is unsupported; wrapper Alpha must be255.");
        if(e.Attribute("Visible")is{}visible)_=XmlConvert.ToBoolean(visible.Value);
        var matrix=owner.Style.Transform??AffineMatrix.Identity;var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
        if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12||new[]{matrix.A,matrix.B,matrix.C,matrix.D}.Any(v=>Math.Abs(v)>1000)||Math.Abs(matrix.E)>1e6||Math.Abs(matrix.F)>1e6)throw new NotSupportedException("Composite wrapper CTM must be bounded and nonsingular.");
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
                case"Text":Check(e,"Font Size HScale CharDirection ReadDirection CTM Fill Stroke LineWidth Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform");_=TextOrientation.Parse((string?)e.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)e.Attribute("ReadDirection"));break;
                case"TextCode":Check(e,"X Y DeltaX DeltaY","",true);break;
                case"CGTransform":Check(e,"CodePosition CodeCount GlyphCount","Glyphs");break;
                case"AbbreviatedData":case"Glyphs":Check(e,"","",true);break;
                default:throw new NotSupportedException("Unsupported Composite wrapper clip content.");
            }
            OfdNavigation.Unique(e,"AbbreviatedData");OfdNavigation.Unique(e,"Glyphs");
        }
    }
    /// <summary>Conservative projected clone cost used before allocating an expanded instance.</summary>
    public CompositeXmlCost ExpansionCost(CompositeXmlCost owner)=>new(checked(4*(Cost.Nodes+owner.Nodes+Objects.Count*(owner.Nodes+32))),checked(4*(Cost.Characters+owner.Characters+Objects.Count*(owner.Characters+2048))));
    public IReadOnlyList<GraphicObject> Expand(GraphicObject owner,OfdId? layerDrawParameter=null)
    {
        var style=owner.Style;
        if(style.DrawParameter!=null||style.LineWidth!=null||style.Cap!=null||style.Join!=null||style.DashPattern!=null||style.DashOffset!=null||style.MiterLimit!=null)
            throw new NotSupportedException("Styled Composite expansion requires its scoped parent context; use the reader's renderable sequence.");
        if(Objects.Any(o=>o.Kind=="CompositeObject"))throw new NotSupportedException("Nested vector expansion requires scoped resources; use the reader renderable sequence.");
        return ExpandGeometry(owner,layerDrawParameter);
    }
    /// <summary>Placed geometry only. The caller must retain the separately resolved
    /// wrapper style context; this method alone is not a rendered style projection.
    /// Nested CompositeObjects remain references here, not silently rendered leaves.</summary>
    public IReadOnlyList<GraphicObject> ExpandGeometry(GraphicObject owner,OfdId? layerDrawParameter=null)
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
