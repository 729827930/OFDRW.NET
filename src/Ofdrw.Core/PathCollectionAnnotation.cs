using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>2..64 ordered solid paths in one Path annotation. All children share the full
/// local appearance frame and rectangular viewport. Not a mixed/grouped general appearance.</summary>
public sealed class PathCollectionAnnotation : AnnotationAppearance
{
    private readonly XElement xml;
    public IReadOnlyList<AnnotationAppearance> Paths {get;}
    public override OfdId Id=>Paths[0].Id;
    public override OfdId GraphicId=>Paths[0].GraphicId;
    public override Box Boundary=>Paths[0].Boundary;
    public override Box? Viewport=>Paths[0].Viewport;
    public override bool AppearanceVisible=>Paths.Any(p=>p.AppearanceVisible);
    public override string AnnotationType=>"Path";
    public override int DrawingObjectCount=>Paths.Count;
    public int CommandCount=>Paths.Sum(p=>p is PathAppearanceAnnotation path?path.CommandCount:5);
    public override GraphicObject DrawingObject=>throw new NotSupportedException("Multi-path annotation requires DrawingObjects; no first-path truncation is allowed.");
    public override IReadOnlyList<GraphicObject> DrawingObjects=>Array.AsReadOnly(Paths.Select(p=>p.DrawingObject).ToArray());
    public override IReadOnlyList<OfdId> DefinitionIds {get;}
    public override XElement ToXml()=>new(xml);
    private PathCollectionAnnotation(XElement owned,AnnotationAppearance[] paths):base(paths[0].Metadata)
    {
        xml=owned;Paths=Array.AsReadOnly(paths);
        var ids=new[]{Id}.Concat(paths.Select(p=>p.GraphicId)).ToArray();
        if(ids.Distinct().Count()!=ids.Length)throw new InvalidDataException("Multi-path annotation definition IDs collide.");
        if(paths.Any(p=>p.Boundary!=Boundary||p.Viewport!=Viewport||p.Metadata!=Metadata))throw new NotSupportedException("Multi-path annotation requires one common frame, viewport and metadata.");
        DefinitionIds=Array.AsReadOnly(ids);
    }
    public static PathCollectionAnnotation Parse(XElement source,Func<OfdId,ColorSpaceDefinition> colors,OfdId? defaultColorSpace=null,OfdParsingOptions? options=null)
    {
        ArgumentNullException.ThrowIfNull(source);ArgumentNullException.ThrowIfNull(colors);
        _=CompositeGraphicUnit.Measure(source);PathAnnotation.Check(source,"ID Type Creator LastModDate Visible Print NoZoom NoRotate ReadOnly","Remark Appearance");
        var appearance=source.RequireElement("Appearance");
        if(appearance.Attributes().Any(a=>!a.IsNamespaceDeclaration&&a.Name!="Boundary")||appearance.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Multi-path Appearance permits Boundary only.");
        var leaves=appearance.Elements().Take(65).ToArray();if(leaves.Length is<2 or>64)throw new InvalidDataException("Multi-path appearance requires2..64paths.");
        if(leaves.Any(p=>p.Name!=OfdXml.Namespace+"PathObject"))throw new NotSupportedException("Mixed/grouped appearance is not supported by the multi-path API.");
        var paths=new AnnotationAppearance[leaves.Length];var commands=0;
        for(var i=0;i<leaves.Length;i++)
        {
            var single=new XElement(source.Name,source.Attributes(),source.Element(OfdXml.Namespace+"Remark")is{}remark?new XElement(remark):null,
                OfdXml.Element("Appearance",appearance.Attributes(),new XElement(leaves[i])));
            paths[i]=PathAnnotation.ParseAppearance(single,colors,defaultColorSpace,options);
            commands+=paths[i]is PathAppearanceAnnotation path?path.CommandCount:5;
            if(commands>2048)throw new InvalidDataException("Multi-path aggregate command budget exceeds2048.");
        }
        return new(new XElement(source),paths);
    }
    private static PathCollectionAnnotation Assemble(AnnotationAppearance[] paths)
    {
        var raw=paths[0].ToXml();var appearance=raw.RequireElement("Appearance");appearance.RemoveNodes();
        foreach(var path in paths)appearance.Add(new XElement(path.ToXml().RequireElement("Appearance").RequireElement("PathObject")));
        _=CompositeGraphicUnit.Measure(raw);return new(raw,paths);
    }
    public override AnnotationAppearance WithLastModificationDate(DateOnly date)=>Assemble(Paths.Select(p=>p.WithLastModificationDate(date)).ToArray());
    public override AnnotationAppearance ReframePage(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix transform)
    {
        if(id!=Id||graphicId!=GraphicId)throw new NotSupportedException("Reidentified multi-path appearance requires an explicit ID allocator.");
        return Assemble(Paths.Select(p=>p.ReframePage(id,p.GraphicId,boundary,viewport,appearanceVisible&&p.AppearanceVisible,transform)).ToArray());
    }
    public override AnnotationAppearance ReframePageWithIds(OfdId id,OfdId graphicId,Box boundary,Box? viewport,bool appearanceVisible,AffineMatrix transform,Func<OfdId> allocate)
    {
        ArgumentNullException.ThrowIfNull(allocate);var paths=new AnnotationAppearance[Paths.Count];
        for(var i=0;i<paths.Length;i++)paths[i]=Paths[i].ReframePage(id,i==0?graphicId:allocate(),boundary,viewport,appearanceVisible&&Paths[i].AppearanceVisible,transform);
        return Assemble(paths);
    }
}
