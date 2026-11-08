using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

public sealed record AnnotationMetadata(string Creator,DateOnly LastModificationDate,string? Remark=null,bool Visible=true,bool ReadOnly=true)
{
    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(Creator)||Creator.Length>256||Remark?.Length>4096)throw new ArgumentException("Annotation creator/remark length is invalid.");
        XmlConvert.VerifyXmlChars(Creator);if(Remark!=null)XmlConvert.VerifyXmlChars(Remark);
    }
}

/// <summary>One supported static annotation appearance, retaining its independent XML/identity and document resource scope.</summary>
public abstract class AnnotationAppearance
{
    public AnnotationMetadata Metadata { get; }
    protected AnnotationAppearance(AnnotationMetadata metadata){metadata.Validate();Metadata=metadata;}
    // Equal nonzero axis lengths only: shear/arbitrary rotation/nonuniform scale
    // would require a different appearance representation and hit/clip semantics.
    protected static double UniformPageScale(AffineMatrix m)
    {
        var scale=Math.Max(Math.Abs(m.A),Math.Abs(m.B));
        if(!double.IsFinite(scale)||scale<.001||scale>1000||!double.IsFinite(m.E)||!double.IsFinite(m.F)||
           !(m.B==0&&m.C==0&&Math.Abs(m.A)==scale&&Math.Abs(m.D)==scale||m.A==0&&m.D==0&&Math.Abs(m.B)==scale&&Math.Abs(m.C)==scale))
            throw new NotSupportedException("Annotation page transform requires a bounded uniform axis-preserving scale.");
        return scale;
    }
    protected static (double Scale,int Angle) PageScaleAndRotation(AffineMatrix m)
    {
        var s=UniformPageScale(m);
        var angle=(m.A/s,m.B/s,m.C/s,m.D/s)switch{(1,0,0,1)=>0,(0,1,-1,0)=>90,(-1,0,0,-1)=>180,(0,-1,1,0)=>270,_=>throw new NotSupportedException("This annotation does not support page reflection.")};
        return(s,angle);
    }
    public abstract OfdId Id { get; }
    public abstract OfdId GraphicId { get; }
    public abstract Box Boundary { get; }
    public abstract Box? Viewport { get; }
    public abstract bool AppearanceVisible { get; }
    public abstract string AnnotationType { get; }
    /// <summary>Optional preserved Annot.Subtype lexical value; metadata only, never interpreted.</summary>
    public string? Subtype{get{var attribute=ToXml().Attribute("Subtype");return attribute is null?null:attribute.Value;}}
    /// <summary>Optional preserved Annot.Parameters entries in document order; metadata only, never interpreted.</summary>
    public IReadOnlyList<AnnotationParameter> Parameters
    {get{var parameters=ToXml().Element(OfdXml.Namespace+"Parameters");if(parameters is null)return Array.Empty<AnnotationParameter>();return Array.AsReadOnly(parameters.Elements(OfdXml.Namespace+"Parameter").Select(p=>new AnnotationParameter(p.RequireAttribute("Name"),p.Value)).ToArray());}}
    /// <summary>Source UTF16 units across all text codes, for aggregate admission budgets; not visible glyph count.</summary>
    public virtual int TextCharacterCount=>0;
    public abstract GraphicObject DrawingObject { get; }
    public virtual int DrawingObjectCount=>1;
    /// <summary>Ordered drawable leaves; single-object callers must not truncate collections.</summary>
    public virtual IReadOnlyList<GraphicObject> DrawingObjects=>Array.AsReadOnly(new[]{DrawingObject});
    public abstract XElement ToXml();
    public abstract AnnotationAppearance WithLastModificationDate(DateOnly date);
    public abstract AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix pageTransform);
    public virtual IReadOnlyList<OfdId> DefinitionIds=>Array.AsReadOnly(new[]{Id,GraphicId});
    public virtual AnnotationAppearance ReframePageWithIds(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix pageTransform,Func<OfdId> allocate)
        =>ReframePage(id,graphicId,boundary,viewport,appearanceVisible,pageTransform);
}

/// <summary>One selected PNG/JPEG/BMP/static GIF/TIFF image filling a Watermark appearance. Rotation is clockwise0/90/180/270; no signature validity is implied.</summary>
public sealed record ImageAnnotationDefinition(Box Boundary,byte Alpha,string Creator,DateOnly LastModificationDate,
    string? Remark=null,bool Visible=true,bool ReadOnly=true,Box? Viewport=null,bool AppearanceVisible=true,int Rotation=0)
{
    public void Validate()
    {
        // Shared existing rectangle geometry/metadata/viewport bounds, without a new looser policy.
        new RectangleAnnotation(Boundary,new(0,0,0),Creator,LastModificationDate,Remark,Visible,ReadOnly,Viewport,AppearanceVisible).Validate();
        if(Boundary.X+Boundary.Width<=Boundary.X||Boundary.Y+Boundary.Height<=Boundary.Y||Boundary.Width*Boundary.Height==0)throw new InvalidDataException("Image annotation endpoints/determinant collapse at supported numeric precision.");
        if(Rotation is not(0 or 90 or 180 or 270))throw new NotSupportedException("Image annotations support clockwise quarter-turn orientations only.");
    }
    internal static AffineMatrix Matrix(Box b,int rotation)=>rotation switch
    {0=>new(b.Width,0,0,b.Height,0,0),90=>new(0,b.Height,-b.Width,0,b.Width,0),180=>new(-b.Width,0,0,-b.Height,b.Width,b.Height),270=>new(0,-b.Height,b.Width,0,0,b.Height),_=>throw new NotSupportedException("Unsupported image orientation.")};
}

public sealed class ImageAnnotation : AnnotationAppearance
{
    private readonly XElement xml;
    public ImageAnnotationDefinition Image { get; }
    public OfdId ResourceId { get; }
    public override OfdId Id { get; }
    public override OfdId GraphicId { get; }
    public override Box Boundary=>Image.Boundary;
    public override Box? Viewport=>Image.Viewport;
    public override bool AppearanceVisible=>Image.AppearanceVisible;
    public override string AnnotationType=>"Watermark";
    private ImageAnnotation(XElement xml,ImageAnnotationDefinition image):base(new(image.Creator,image.LastModificationDate,image.Remark,image.Visible,image.ReadOnly))
    {this.xml=new(xml);Image=image;Id=OfdId.Parse(xml.RequireAttribute("ID"));var graphic=xml.RequireElement("Appearance").RequireElement("ImageObject");GraphicId=OfdId.Parse(graphic.RequireAttribute("ID"));ResourceId=OfdId.Parse(graphic.RequireAttribute("ResourceID"));}
    public override XElement ToXml()=>new(xml);
    public override GraphicObject DrawingObject
    {get{var graphic=new XElement(xml.RequireElement("Appearance").RequireElement("ImageObject"));graphic.SetAttributeValue("Boundary",Boundary);return new(graphic);}}
    public static ImageAnnotation Create(OfdId id,OfdId graphicId,OfdId resourceId,ImageAnnotationDefinition image)
    {
        id.Validate();graphicId.Validate();resourceId.Validate();image.Validate();if(id==graphicId||id==resourceId||graphicId==resourceId)throw new InvalidDataException("Image annotation, graphic and resource IDs must differ.");
        var b=image.Boundary;var graphic=new ImageObject(graphicId,new(0,0,b.Width,b.Height),resourceId,new(Transform:ImageAnnotationDefinition.Matrix(b,image.Rotation),Alpha:image.Alpha,Visible:image.AppearanceVisible?null:false,Clips:PathAnnotation.ViewportClip(b,image.Viewport))).ToXml();
        return new(OfdXml.Element("Annot",new XAttribute("ID",id),new XAttribute("Type","Watermark"),new XAttribute("Creator",image.Creator),new XAttribute("LastModDate",image.LastModificationDate.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)),new XAttribute("Visible",XmlConvert.ToString(image.Visible)),new XAttribute("ReadOnly",XmlConvert.ToString(image.ReadOnly)),image.Remark==null?null:OfdXml.Element("Remark",image.Remark),OfdXml.Element("Appearance",new XAttribute("Boundary",b),graphic)),image);
    }
    public override ImageAnnotation WithLastModificationDate(DateOnly date)
    {var copy=ToXml();copy.SetAttributeValue("LastModDate",date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));return new(copy,Image with{LastModificationDate=date});}
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix matrix)
    {
        var (_,rotation)=PageScaleAndRotation(matrix);
        var definition=Image with{Boundary=boundary,Viewport=viewport,AppearanceVisible=appearanceVisible,Rotation=(Image.Rotation+rotation)%360};
        var created=Create(id,graphicId,ResourceId,definition).ToXml();var original=ToXml();original.SetAttributeValue("ID",id);original.RequireElement("Appearance").ReplaceWith(created.RequireElement("Appearance"));return new ImageAnnotation(original,definition);
    }
    public static ImageAnnotation Parse(XElement xml,OfdParsingOptions? options=null)
    {
        options??=new();if(xml.Name!=OfdXml.Namespace+"Annot")throw new InvalidDataException("Expected Annot.");PathAnnotation.Check(xml,"ID Type Creator LastModDate Visible Print NoZoom NoRotate ReadOnly","Remark Appearance");
        if(!xml.RequireAttribute("Type").Equals("Watermark",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Only Watermark image annotations are supported.");
        static bool Bool(XElement e,string name,bool fallback)=>e.Attribute(name)is{}v?XmlConvert.ToBoolean(v.Value):fallback;
        if(!Bool(xml,"Print",true)||Bool(xml,"NoZoom",false)||Bool(xml,"NoRotate",false))throw new NotSupportedException("Image annotation flags require further print/zoom/rotation handling.");
        var appearance=xml.RequireElement("Appearance");PathAnnotation.Check(appearance,"Boundary","ImageObject");var graphic=appearance.RequireElement("ImageObject");PathAnnotation.Check(graphic,"ID Boundary CTM ResourceID Alpha Visible","Clips");
        var btext=appearance.RequireAttribute("Boundary");var local=graphic.RequireAttribute("Boundary");var ctm=graphic.RequireAttribute("CTM");if(btext.Length>4096||local.Length>4096||ctm.Length>4096)throw new InvalidDataException("Image annotation geometry lexical limit exceeded.");
        var boundary=Box.Parse(btext);if(Box.Parse(local)!=new Box(0,0,boundary.Width,boundary.Height))throw new NotSupportedException("Image annotation requires a full local zero-origin Boundary.");
        var transform=AffineMatrix.Parse(ctm);var rotations=new[]{0,90,180,270}.Where(r=>ImageAnnotationDefinition.Matrix(boundary,r)==transform).ToArray();if(rotations.Length!=1)throw new NotSupportedException("Image annotation CTM must map the unit square to its full quarter-turned Boundary.");
        Box? viewport=null;if(graphic.Element(OfdXml.Namespace+"Clips")is{}clips){if(Bool(clips,"TransFlag",false))throw new NotSupportedException("Image annotation viewports are local millimetres and require TransFlag=false.");viewport=PathAnnotation.ParseViewport(clips,boundary);}
        var remark=xml.Element(OfdXml.Namespace+"Remark");if(remark!=null)PathAnnotation.Check(remark,"","",true);
        var definition=new ImageAnnotationDefinition(boundary,graphic.Attribute("Alpha")is{}a?byte.Parse(a.Value,System.Globalization.CultureInfo.InvariantCulture):(byte)255,xml.RequireAttribute("Creator"),options.ParseDate(xml.RequireAttribute("LastModDate")),remark?.Value,Bool(xml,"Visible",true),Bool(xml,"ReadOnly",true),viewport,Bool(graphic,"Visible",true),rotations[0]);definition.Validate();
        var result=new ImageAnnotation(xml,definition);if(result.Id==result.GraphicId||result.Id==result.ResourceId||result.GraphicId==result.ResourceId)throw new InvalidDataException("Image annotation IDs collide.");return result;
    }
}

public sealed record AnnotationAppearancePage(OfdId PageId,string PartPath,IReadOnlyList<AnnotationAppearance> Annotations);
