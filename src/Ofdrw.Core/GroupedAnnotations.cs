using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Transparent ID-bearing PageBlocks around one previously supported primitive
/// or an ordered collection of bounded solid paths. A Stamp annotation may use the same
/// wrapper tree or one direct supported leaf in its Appearance; this is not a mixed or
/// general appearance renderer and implies no signature validity.</summary>
public sealed class GroupedAnnotation : AnnotationAppearance
{
    private readonly XElement xml;
    public AnnotationAppearance Primitive { get; }
    public PageStructureStatistics Structure { get; }
    public override OfdId Id=>Primitive.Id;
    public override OfdId GraphicId=>Primitive.GraphicId;
    public override Box Boundary=>Primitive.Boundary;
    public override Box? Viewport=>Primitive.Viewport;
    public override bool AppearanceVisible=>Primitive.AppearanceVisible;
    public override string AnnotationType=>(string?)xml.Attribute("Type")??Primitive.AnnotationType;
    public override int TextCharacterCount=>Primitive.TextCharacterCount;
    public override GraphicObject DrawingObject=>Primitive.DrawingObject;
    public override int DrawingObjectCount=>Primitive.DrawingObjectCount;
    public override IReadOnlyList<GraphicObject> DrawingObjects=>Primitive.DrawingObjects;
    public override IReadOnlyList<OfdId> DefinitionIds { get; }
    public override XElement ToXml()=>new(xml);
    private GroupedAnnotation(XElement owned,AnnotationAppearance primitive,PageStructureStatistics structure):base(primitive.Metadata)
    {
        xml=owned;Primitive=primitive;Structure=structure;
        var ids=new List<OfdId>(primitive.DefinitionIds);ids.AddRange(xml.RequireElement("Appearance").Descendants(OfdXml.Namespace+"PageBlock").Select(e=>OfdId.Parse(e.RequireAttribute("ID"))));
        if(ids.Count!=ids.Distinct().Count())throw new InvalidDataException("Grouped annotation definition IDs collide.");DefinitionIds=ids.AsReadOnly();
    }
    public static AnnotationAppearance Unwrap(AnnotationAppearance item)=>item is GroupedAnnotation group?group.Primitive:item;
    public static GroupedAnnotation Parse(XElement source,Func<OfdId,ColorSpaceDefinition> colorSpace,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        _=CompositeGraphicUnit.Measure(source);PathAnnotation.Check(source,"ID Type Creator LastModDate Visible Print NoZoom NoRotate ReadOnly","Remark Appearance");
        var type=source.RequireAttribute("Type");var stamp=type.Equals("Stamp",StringComparison.OrdinalIgnoreCase);
        var appearance=source.RequireElement("Appearance");var statistics=Validate(appearance,stamp);
        var flat=new XElement(source);var target=flat.RequireElement("Appearance");target.RemoveNodes();target.Add(FindLeaves(appearance).Select(e=>new XElement(e)));
        AnnotationAppearance primitive;
        if(type.Equals("Path",StringComparison.OrdinalIgnoreCase))
            primitive=statistics.Objects>1?PathCollectionAnnotation.Parse(flat,colorSpace,defaultColorSpace,options):PathAnnotation.ParseAppearance(flat,colorSpace,defaultColorSpace,options);
        else if(type.Equals("Highlight",StringComparison.OrdinalIgnoreCase))
            primitive=HighlightAnnotation.Parse(flat,colorSpace,defaultColorSpace,options);
        else if(stamp)
        {
            var leaves=FindLeaves(appearance);
            if(leaves.Length>1&&leaves.Any(e=>e.Name!=OfdXml.Namespace+"PathObject"))throw new NotSupportedException("Stamp annotations support one Text/Image leaf or multiple solid Path leaves; mixed content is unsupported.");
            primitive=leaves[0].Name==OfdXml.Namespace+"PathObject"?(leaves.Length>1?PathCollectionAnnotation.Parse(Retyped(flat,"Path"),colorSpace,defaultColorSpace,options):PathAnnotation.ParseAppearance(Retyped(flat,"Path"),colorSpace,defaultColorSpace,options)):
                leaves[0].Name==OfdXml.Namespace+"TextObject"?MultiCodeTextAnnotation.ParseAppearance(Retyped(flat,"Watermark"),colorSpace,defaultColorSpace,options):
                ImageAnnotation.Parse(Retyped(flat,"Watermark"),options);
        }
        else primitive=FindLeaves(appearance)[0].Name==OfdXml.Namespace+"TextObject"?MultiCodeTextAnnotation.ParseAppearance(flat,colorSpace,defaultColorSpace,options):ImageAnnotation.Parse(flat,options);
        return new(new XElement(source),primitive,statistics);
    }
    private static XElement Retyped(XElement flat,string type){var copy=new XElement(flat);copy.SetAttributeValue("Type",type);return copy;}
    private static PageStructureStatistics Validate(XElement appearance,bool stamp)
    {
        if(appearance.Name!=OfdXml.Namespace+"Appearance"||appearance.Attributes().Any(a=>!a.IsNamespaceDeclaration&&a.Name!="Boundary"))throw new NotSupportedException("Grouped Appearance supports explicit Boundary only.");
        _=Box.Parse(appearance.RequireAttribute("Boundary"));var cost=CompositeGraphicUnit.Measure(appearance);
        var statistics=PageBlockTree.Measure(appearance,true,true);
        if(appearance.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new InvalidDataException("Grouped Appearance cannot discard direct text.");
        if(statistics.Blocks is >64||statistics.Objects is <1 or >64)throw new NotSupportedException("Grouped annotation requires1..64transparent blocks and1..64bounded leaves.");
        if(statistics.Blocks==0&&!stamp)throw new NotSupportedException("Grouped annotation requires1..64transparent blocks; only Stamp may use one direct leaf.");
        var leaves=FindLeaves(appearance);
        if(leaves.Length!=statistics.Objects||leaves.Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("PathObject"or"TextObject"or"ImageObject")))throw new NotSupportedException("Composite/general annotation leaves are unsupported.");
        if(leaves.Length>1&&leaves.Any(e=>e.Name!=OfdXml.Namespace+"PathObject"))throw new NotSupportedException("Multiple grouped leaves support solid Path annotations only; mixed content is unsupported.");
        return statistics with{XmlNodes=cost.Nodes,Characters=cost.Characters};
    }
    private static XElement[] FindLeaves(XElement appearance)
        =>appearance.Descendants().Where(e=>e.Name.Namespace==OfdXml.Namespace&&e.Name.LocalName is "PathObject"or"TextObject"or"ImageObject"or"CompositeObject").Take(65).ToArray();
    private static void ReplaceLeaves(XElement original,XElement replacement)
    {
        var before=FindLeaves(original);var after=FindLeaves(replacement);
        if(before.Length!=after.Length)throw new NotSupportedException("Grouped replacement must preserve every leaf and its position.");
        for(var i=0;i<before.Length;i++)before[i].ReplaceWith(new XElement(after[i]));
    }
    public static GroupedAnnotation Wrap(AnnotationAppearance item,IEnumerable<OfdId> groupIds)
    {
        ArgumentNullException.ThrowIfNull(item);ArgumentNullException.ThrowIfNull(groupIds);var ids=groupIds.Take(9).ToArray();if(ids.Length is <1 or >8)throw new InvalidDataException("Annotation wrap depth must be1..8.");foreach(var id in ids)id.Validate();
        var raw=item.ToXml();var appearance=raw.RequireElement("Appearance");XElement? outer=null,previous=null;
        foreach(var id in ids){var next=OfdXml.Element("PageBlock",new XAttribute("ID",id));if(previous==null)outer=next;else previous.Add(next);previous=next;}
        previous!.Add(appearance.Nodes().ToArray());appearance.RemoveNodes();appearance.Add(outer!);
        _=CompositeGraphicUnit.Measure(raw);var statistics=Validate(appearance,IsStamp(raw));return new(raw,Unwrap(item),statistics);
    }
    private static bool IsStamp(XElement source)=>((string?)source.Attribute("Type"))?.Equals("Stamp",StringComparison.OrdinalIgnoreCase)==true;
    public GroupedAnnotation ReplacePrimitive(AnnotationAppearance replacement)
    {
        if(replacement is GroupedAnnotation||replacement.Id!=Id||replacement.GraphicId!=GraphicId||replacement.GetType()!=Primitive.GetType()||!replacement.DefinitionIds.SequenceEqual(Primitive.DefinitionIds))throw new NotSupportedException("Grouped appearance replacement must preserve primitive kind and identity.");
        var raw=replacement.ToXml();var sourceType=(string?)xml.Attribute("Type");if(sourceType!=null)raw.SetAttributeValue("Type",sourceType);
        var original=ToXml().RequireElement("Appearance");ReplaceLeaves(original,raw.RequireElement("Appearance"));original.SetAttributeValue("Boundary",replacement.Boundary);raw.RequireElement("Appearance").ReplaceWith(original);
        _=CompositeGraphicUnit.Measure(raw);return new GroupedAnnotation(raw,replacement,Validate(raw.RequireElement("Appearance"),IsStamp(raw)));
    }
    public override AnnotationAppearance WithLastModificationDate(DateOnly date)=>ReplacePrimitive(Primitive.WithLastModificationDate(date));
    private GroupedAnnotation ReframeDirect(AnnotationAppearance replacement,OfdId id)
    {
        var raw=ToXml();raw.SetAttributeValue("ID",id);raw.RequireElement("Appearance").ReplaceWith(replacement.ToXml().RequireElement("Appearance"));
        _=CompositeGraphicUnit.Measure(raw);return new GroupedAnnotation(raw,replacement,Validate(raw.RequireElement("Appearance"),IsStamp(raw)));
    }
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix pageTransform)
    {
        if(Structure.Blocks==0)return ReframeDirect(Primitive.ReframePage(id,graphicId,boundary,viewport,appearanceVisible,pageTransform),id);
        if(id!=Id||graphicId!=GraphicId)throw new NotSupportedException("Reidentified grouped annotations require an explicit group-ID allocator.");
        return ReplacePrimitive(Primitive.ReframePage(id,graphicId,boundary,viewport,appearanceVisible,pageTransform));
    }
    public override AnnotationAppearance ReframePageWithIds(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix pageTransform,Func<OfdId> allocate)
    {
        ArgumentNullException.ThrowIfNull(allocate);
        if(Structure.Blocks==0)return ReframeDirect(Primitive.ReframePageWithIds(id,graphicId,boundary,viewport,appearanceVisible,pageTransform,allocate),id);
        var replacement=Primitive.ReframePageWithIds(id,graphicId,boundary,viewport,appearanceVisible,pageTransform,allocate);var raw=replacement.ToXml();var original=ToXml().RequireElement("Appearance");
        ReplaceLeaves(original,raw.RequireElement("Appearance"));original.SetAttributeValue("Boundary",boundary);
        foreach(var block in original.Descendants(OfdXml.Namespace+"PageBlock")){var fresh=allocate();fresh.Validate();block.SetAttributeValue("ID",fresh);}
        var sourceType=(string?)xml.Attribute("Type");if(sourceType!=null)raw.SetAttributeValue("Type",sourceType);
        raw.RequireElement("Appearance").ReplaceWith(original);_=CompositeGraphicUnit.Measure(raw);return new GroupedAnnotation(raw,replacement,Validate(raw.RequireElement("Appearance"),IsStamp(raw)));
    }
}
