using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One Watermark TextObject containing2..32 explicitly positioned plain Latin/Han
/// TextCodes of one style. Each code retains the existing single-code limits; at most4096
/// UTF16 units per appearance. No automatic line breaking, mixed styles or complex shaping.</summary>
public sealed class MultiCodeTextAnnotation : AnnotationAppearance
{
    private readonly XElement xml;
    public IReadOnlyList<TextAnnotation> Codes {get;}
    private TextAnnotation First=>Codes[0];
    public override OfdId Id=>First.Id;
    public override OfdId GraphicId=>First.GraphicId;
    public override Box Boundary=>First.Boundary;
    public override Box? Viewport=>First.Viewport;
    public override bool AppearanceVisible=>First.AppearanceVisible;
    public override string AnnotationType=>First.AnnotationType;
    public override int TextCharacterCount=>Codes.Sum(c=>c.Text.Text.Length);
    private MultiCodeTextAnnotation(XElement source,TextAnnotation[] codes):base(codes[0].Metadata)
    {xml=new(source);Codes=Array.AsReadOnly(codes);}
    public override XElement ToXml()=>new(xml);
    public override GraphicObject DrawingObject
    {get{var g=new XElement(xml.RequireElement("Appearance").RequireElement("TextObject"));g.SetAttributeValue("Boundary",Boundary);return new(g);}}

    /// <summary>Combine explicit single-code appearances with identical IDs, metadata,
    /// resources and style. Codes keep their order; their X/Y and DeltaX are independent.
    /// The shared IDs define one annotation and one graphic, not multiple leaf objects.</summary>
    public static MultiCodeTextAnnotation Create(IEnumerable<TextAnnotation> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);var array=codes.Take(33).ToArray();
        if(array.Length is <2 or >32||array.Any(c=>c is null))throw new ArgumentException("Expected2..32 nonnull text codes.");
        if(array.Sum(c=>(long)c.Text.Text.Length)>4096)throw new InvalidDataException("Multi-code annotation text exceeds4096 UTF16 units.");
        static XElement Style(TextAnnotation c){var x=c.ToXml();x.RequireElement("Appearance").RequireElement("TextObject").Elements(OfdXml.Namespace+"TextCode").Remove();return x;}
        var style=Style(array[0]);foreach(var c in array.Skip(1))if(!XNode.DeepEquals(style,Style(c)))throw new NotSupportedException("Multi-code annotations require identical shared style, identity and metadata.");
        var raw=array[0].ToXml();raw.RequireElement("Appearance").RequireElement("TextObject").RequireElement("TextCode").ReplaceWith(array.Select(c=>new XElement(c.ToXml().RequireElement("Appearance").RequireElement("TextObject").RequireElement("TextCode"))));
        _=CompositeGraphicUnit.Measure(raw);return new(raw,array);
    }
    public static MultiCodeTextAnnotation Parse(XElement source,Func<OfdId,ColorSpaceDefinition> colorSpace,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        ArgumentNullException.ThrowIfNull(source);_=CompositeGraphicUnit.Measure(source);
        var rawCodes=source.RequireElement("Appearance").RequireElement("TextObject").Elements(OfdXml.Namespace+"TextCode").Take(33).ToArray();
        if(rawCodes.Length is <2 or >32||rawCodes.Sum(c=>(long)c.Value.Length)>4096)throw new InvalidDataException("Multi-code annotation code/text budget exceeded.");
        // Validate all original attributes/siblings through the existing strict parser.
        // A single reusable detached shell avoids cloning all codes for every line.
        var shell=new XElement(source);var graphic=shell.RequireElement("Appearance").RequireElement("TextObject");graphic.Elements(OfdXml.Namespace+"TextCode").Remove();
        var parsed=new List<TextAnnotation>(rawCodes.Length);
        foreach(var code in rawCodes){var copy=new XElement(code);graphic.Add(copy);parsed.Add(TextAnnotation.Parse(shell,colorSpace,defaultColorSpace,options));copy.Remove();}
        return new(source,parsed.ToArray());
    }
    /// <summary>Keep the legacy single-code result/type unchanged when there is one code.</summary>
    public static AnnotationAppearance ParseAppearance(XElement source,Func<OfdId,ColorSpaceDefinition> colorSpace,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
        =>source.RequireElement("Appearance").RequireElement("TextObject").Elements(OfdXml.Namespace+"TextCode").Take(2).Count()>1
            ?Parse(source,colorSpace,defaultColorSpace,options):TextAnnotation.Parse(source,colorSpace,defaultColorSpace,options);
    public override AnnotationAppearance WithLastModificationDate(DateOnly date)=>Create(Codes.Select(c=>c.WithLastModificationDate(date)));
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix pageTransform)
        =>Create(Codes.Select(c=>(TextAnnotation)c.ReframePage(id,graphicId,boundary,viewport,appearanceVisible,pageTransform)));
}
