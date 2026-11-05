using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Static Highlight with one bounded RGB8 Path appearance. Preserves the
/// original type spelling, resource references and independent alpha fields.
/// No selected-text semantics, special blend mode or arbitrary appearance is inferred.</summary>
public sealed class HighlightAnnotation : AnnotationAppearance
{
    private readonly PathAppearanceAnnotation path;
    private readonly string type;
    private HighlightAnnotation(PathAppearanceAnnotation path,string type):base(path.Metadata)
    {this.path=path;this.type=type;}
    public override OfdId Id=>path.Id;
    public override OfdId GraphicId=>path.GraphicId;
    public override Box Boundary=>path.Boundary;
    public override Box? Viewport=>path.Viewport;
    public override bool AppearanceVisible=>path.AppearanceVisible;
    public override string AnnotationType=>"Highlight";
    public int CommandCount=>path.CommandCount;
    public override GraphicObject DrawingObject=>path.DrawingObject;
    public override IReadOnlyList<OfdId> DefinitionIds=>path.DefinitionIds;
    public override XElement ToXml()
    {var raw=path.ToXml();raw.SetAttributeValue("Type",type);return raw;}
    public static HighlightAnnotation Parse(XElement raw,Func<OfdId,ColorSpaceDefinition> colors,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        ArgumentNullException.ThrowIfNull(raw);ArgumentNullException.ThrowIfNull(colors);
        if(raw.Name!=OfdXml.Namespace+"Annot")throw new InvalidDataException("Expected Annot.");
        var type=raw.RequireAttribute("Type");if(type.Length>16||!type.Equals("Highlight",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Expected bounded Highlight annotation type.");
        // Bound the extra snapshot before cloning. Use the general Path parser,
        // not legacy rectangles, so color Alpha and object Alpha stay separate.
        _=CompositeGraphicUnit.Measure(raw);var copy=new XElement(raw);copy.SetAttributeValue("Type","Path");
        return new(PathAppearanceAnnotation.Parse(copy,colors,defaultColorSpace,options),type);
    }
    public override AnnotationAppearance WithLastModificationDate(DateOnly date)
        =>new HighlightAnnotation((PathAppearanceAnnotation)path.WithLastModificationDate(date),type);
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix transform)
        =>new HighlightAnnotation((PathAppearanceAnnotation)path.ReframePage(id,graphicId,boundary,viewport,appearanceVisible,transform),type);
}
