using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

public sealed partial class OfdReader
{
    private readonly Dictionary<OfdDocument,IReadOnlyList<AnnotationAppearancePage>> canonicalAppearances=[];
    private readonly Dictionary<OfdDocument,System.Runtime.ExceptionServices.ExceptionDispatchInfo> appearanceFailures=[];
    private long appearanceInputBytes,appearanceNodes,appearanceCharacters;private int appearanceDefinitions,appearanceGraphicDefinitions;
    public (int Scopes,int FailedScopes,int Definitions,long Nodes,long Characters) AnnotationUsage=>
        (canonicalAppearances.Count,appearanceFailures.Count,appearanceDefinitions,appearanceNodes,appearanceCharacters);
    private readonly Dictionary<int,IReadOnlyList<AnnotationAppearancePage>> appearances=[];
    private readonly Dictionary<int,IReadOnlyList<AnnotationPage>> annotations=[];
    private readonly Dictionary<int,IReadOnlyDictionary<OfdId,AnnotationAppearancePage>> appearancePages=[];
    private readonly Dictionary<int,IReadOnlyDictionary<OfdId,AnnotationPage>> annotationPages=[];
    /// <summary>Ordered annotations belonging to one actual page reference; page numbers start at one.</summary>
    public IReadOnlyList<PathAnnotation> GetPageAnnotations(int pageNumber,int documentIndex=0)
    {
        _=GetPagePath(pageNumber,documentIndex);_=GetAnnotations(documentIndex);
        if(!annotationPages.TryGetValue(documentIndex,out var index)){index=GetAnnotations(documentIndex).ToDictionary(p=>p.PageId);annotationPages.Add(documentIndex,index);}
        return index.TryGetValue(GetDocument(documentIndex).Pages[pageNumber-1].Id,out var page)?page.Annotations:Array.Empty<PathAnnotation>();
    }
    public IReadOnlyList<AnnotationAppearance> GetPageAnnotationAppearances(int pageNumber,int documentIndex=0)
    {
        _=GetPagePath(pageNumber,documentIndex);_=GetAnnotationAppearances(documentIndex);
        if(!appearancePages.TryGetValue(documentIndex,out var index)){index=GetAnnotationAppearances(documentIndex).ToDictionary(p=>p.PageId);appearancePages.Add(documentIndex,index);}
        return index.TryGetValue(GetDocument(documentIndex).Pages[pageNumber-1].Id,out var page)?page.Annotations:Array.Empty<AnnotationAppearance>();
    }
    private sealed record DefinitionGraph(IReadOnlyList<string> Parts,IReadOnlyList<string> Resources);
    private readonly Dictionary<int,DefinitionGraph> definitionGraphs=[];
    private readonly Dictionary<int,HashSet<OfdId>> definitionIds=[];
    private sealed class PartDefinitions(long nodes,IReadOnlyList<string> rawIds)
    {
        internal readonly long Nodes=nodes;
        internal readonly IReadOnlyList<string> RawIds=rawIds;
        internal IReadOnlyList<OfdId>? Ids;
    }
    private readonly Dictionary<string,PartDefinitions> partDefinitions=new(StringComparer.Ordinal);
    /// <summary>Legacy Path-only view. Mixed/image/text appearances reject explicitly; use GetAnnotationAppearances for every supported kind.</summary>
    public IReadOnlyList<AnnotationPage> GetAnnotations(int documentIndex=0)
    {
        EnsureOpen();if(annotations.TryGetValue(documentIndex,out var cached))return cached;var full=GetAnnotationAppearances(documentIndex);
        if(full.SelectMany(p=>p.Annotations).Any(a=>a is not PathAnnotation))throw new NotSupportedException("Path-only annotation API cannot represent general-path/grouped/image/text appearances; use GetAnnotationAppearances/GetPageAnnotationAppearances.");
        var result=Array.AsReadOnly(full.Select(p=>new AnnotationPage(p.PageId,p.PartPath,Array.AsReadOnly(p.Annotations.Cast<PathAnnotation>().ToArray()))).ToArray());annotations.Add(documentIndex,result);return result;
    }
    /// <summary>Every supported Path/static Highlight/selected-raster/plain text Watermark/Stamp appearance in index/page order; validates hidden records too.</summary>
    public IReadOnlyList<AnnotationAppearancePage> GetAnnotationAppearances(int documentIndex=0)
    {
        EnsureOpen();if(appearances.TryGetValue(documentIndex,out var fast))return fast;var document=GetDocument(documentIndex);
        if(canonicalAppearances.TryGetValue(document,out var cached)){appearances.Add(documentIndex,cached);return cached;}
        if(appearanceFailures.TryGetValue(document,out var failure))failure.Throw();
        if(canonicalAppearances.Count+appearanceFailures.Count>=128)throw new InvalidDataException("Annotation canonical scope admission exceeds128.");
        try{cached=BuildAnnotationAppearances(documentIndex);canonicalAppearances.Add(document,cached);return cached;}
        catch(Exception error)when(CompositeError(error)){appearanceFailures.Add(document,System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error));throw;}
    }
    private XDocument ReadAppearancePart(string path)
    {
        var length=GetPartLength(path);if(length>128*1024*1024-appearanceInputBytes)throw new InvalidDataException("Annotation input-work exceeds128MiB.");appearanceInputBytes+=length;
        var input=package.ReadXml(path);var cost=XmlSnapshot.Measure(input,131072,16*1024*1024);
        if(cost.Nodes>131072-appearanceNodes||cost.Characters>16*1024*1024-appearanceCharacters)throw new InvalidDataException("Annotation aggregate XML node/character budget exceeded before cloning.");
        appearanceNodes+=cost.Nodes;appearanceCharacters+=cost.Characters;return parsing.NormalizeNamespaces(input);
    }
    private IReadOnlyList<AnnotationAppearancePage> BuildAnnotationAppearances(int documentIndex=0)
    {
        EnsureOpen();if(appearances.TryGetValue(documentIndex,out var old))return old;
        var document=GetDocument(documentIndex);var docXml=ReadXmlPart(GetDocumentPath(documentIndex)).Root!;
        if(docXml.Elements(OfdXml.Namespace+"Pages").Count()!=1||docXml.Elements(OfdXml.Namespace+"CommonData").Count()!=1)throw new InvalidDataException("Ambiguous document page/common data for annotation association.");
        var pointers=docXml.Elements(OfdXml.Namespace+"Annotations").ToArray();if(pointers.Length>1)throw new InvalidDataException("Duplicate document Annotations pointer.");
        if(pointers.Length==0){var none=Array.AsReadOnly(Array.Empty<AnnotationAppearancePage>());appearances.Add(documentIndex,none);return none;}
        PathAnnotation.Check(pointers[0],"","",true);
        var index=PackagePath.Resolve(PackagePath.Directory(GetDocumentPath(documentIndex)),pointers[0].Value.Trim());
        var graph=GetDefinitionGraph(documentIndex);var occupied=graph.Parts.ToHashSet(StringComparer.Ordinal);var ids=GetDefinitionIds(documentIndex);
        // Visit raw descriptors once per physical resource part. This includes shadowed binary references
        // without constructing/flattening every page/template scope merely to find aliases.
        foreach(var path in graph.Resources)
        {
            var resources=LoadResourceDocument(path);var directory=PackagePath.Directory(path);resourceBudget.Reference(directory,resources.BaseLocation);var basis=PackagePath.ResolveDirectory(directory,resources.BaseLocation);
            foreach(var descriptor in resources.Resources){resourceBudget.Visit(1);if(descriptor.DataFile is{}file){resourceBudget.Reference(basis,file);occupied.Add(PackagePath.Resolve(basis,file));}}
        }
        if(index=="OFD.xml"||occupied.Contains(index))throw new InvalidDataException("Annotation index aliases a document part.");
        var xml=ReadAppearancePart(index).Root!;if(xml.Name!=OfdXml.Namespace+"Annotations")throw new InvalidDataException("Expected Annotations index.");
        Collection(xml,"Page");var pageIds=new HashSet<OfdId>();var paths=new HashSet<string>(StringComparer.Ordinal){index};var total=0;long metadata=0;
        var result=new List<AnnotationAppearancePage>();var catalog=GetResources(documentIndex);
        foreach(var page in xml.Elements())
        {
            if(result.Count>=1000)throw new InvalidDataException("Annotation page count limit exceeded.");
            PathAnnotation.Check(page,"PageID","FileLoc");var id=OfdId.Parse(page.RequireAttribute("PageID"));
            if(!document.Pages.Any(p=>p.Id==id)||!pageIds.Add(id))throw new InvalidDataException("Unknown or duplicate annotation PageID.");
            var loc=page.RequireElement("FileLoc");PathAnnotation.Check(loc,"","",true);
            var path=PackagePath.Resolve(PackagePath.Directory(index),loc.Value.Trim());
            if(path=="OFD.xml"||occupied.Contains(path)||!paths.Add(path))throw new InvalidDataException("Duplicate/aliased annotation part.");
            var root=ReadAppearancePart(path).Root!;if(root.Name!=OfdXml.Namespace+"PageAnnot")throw new InvalidDataException("Expected PageAnnot.");Collection(root,"Annot");var list=new List<AnnotationAppearance>();
            foreach(var e in root.Elements())
            {
                if(list.Count>=256||++total>4096)throw new InvalidDataException("Annotation count limit exceeded.");
                if(appearanceDefinitions>=4096)throw new InvalidDataException("Reader aggregate annotation definitions exceeds4096.");appearanceDefinitions++;_=CompositeGraphicUnit.Measure(e);
                AnnotationAppearance annotation;var type=e.RequireAttribute("Type");
                if(type.Equals("Stamp",StringComparison.OrdinalIgnoreCase))
                {
                    // Upstream Stamp annotations use the same static PageBlock appearance pipeline as every
                    // other annotation type; no signature/seal validity is inferred from this drawing subset.
                    var stamp=GroupedAnnotation.Parse(e,catalog.GetColorSpace,document.DefaultColorSpace,parsing);
                    ValidateAnnotationTextAppearance(stamp.Primitive,catalog);
                    if(stamp.Primitive is ImageAnnotation si)_=ValidateAnnotationImage(si.ResourceId,catalog);
                    annotation=stamp;
                }
                else if(e.Element(OfdXml.Namespace+"Appearance")?.Descendants(OfdXml.Namespace+"PageBlock").Any()==true)
                {
                    var group=GroupedAnnotation.Parse(e,catalog.GetColorSpace,document.DefaultColorSpace,parsing);
                    ValidateAnnotationTextAppearance(group.Primitive,catalog);
                    if(group.Primitive is ImageAnnotation gi)_=ValidateAnnotationImage(gi.ResourceId,catalog);
                    annotation=group;
                }
                else if(type.Equals("Path",StringComparison.OrdinalIgnoreCase))annotation=e.RequireElement("Appearance").Elements().Skip(1).Any()?PathCollectionAnnotation.Parse(e,catalog.GetColorSpace,document.DefaultColorSpace,parsing):PathAnnotation.ParseAppearance(e,catalog.GetColorSpace,document.DefaultColorSpace,parsing);
                else if(type.Equals("Highlight",StringComparison.OrdinalIgnoreCase))annotation=HighlightAnnotation.Parse(e,catalog.GetColorSpace,document.DefaultColorSpace,parsing);
                else if(e.Element(OfdXml.Namespace+"Appearance")?.Element(OfdXml.Namespace+"TextObject")!=null)
                {annotation=MultiCodeTextAnnotation.ParseAppearance(e,catalog.GetColorSpace,document.DefaultColorSpace,parsing);ValidateAnnotationTextAppearance(annotation,catalog);}
                else {var image=ImageAnnotation.Parse(e,parsing);_=ValidateAnnotationImage(image.ResourceId,catalog);annotation=image;}
                if(annotation.DrawingObjectCount>4096-appearanceGraphicDefinitions)throw new InvalidDataException("Reader aggregate annotation graphic definitions exceeds4096.");appearanceGraphicDefinitions+=annotation.DrawingObjectCount;
                metadata+=annotation.Metadata.Creator.Length+(annotation.Metadata.Remark?.Length??0);if(metadata>1024*1024)throw new InvalidDataException("Annotation metadata budget exceeded.");
                foreach(var definition in annotation.DefinitionIds)if(!ids.Add(definition))throw new InvalidDataException("Annotation/group IDs collide with document/annotation definitions.");list.Add(annotation);
            }
            result.Add(new(id,path,list.AsReadOnly()));
        }
        var readOnly=result.AsReadOnly();appearances.Add(documentIndex,readOnly);return readOnly;
    }
    private static void Collection(XElement root,string child)
    {
        if(root.Name.Namespace!=OfdXml.Namespace||root.Attributes().Any(a=>!a.IsNamespaceDeclaration)||root.Elements().Any(e=>e.Name!=OfdXml.Namespace+child)||root.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Unsupported annotation collection structure.");
    }
    /// <summary>XML definition roles, not filename suffixes: a binary resource named .xml is never parsed as XML.</summary>
    public IReadOnlyList<string> GetDefinitionParts(int documentIndex=0)
        =>GetDefinitionGraph(documentIndex).Parts;
    private DefinitionGraph GetDefinitionGraph(int documentIndex)
    {
        EnsureOpen();if(definitionGraphs.TryGetValue(documentIndex,out var old))return old;
        var document=GetDocument(documentIndex);if(document.Pages.Count>1000||document.Templates.Count>1000)throw new InvalidDataException("Annotation document page/template budget exceeded.");
        var result=new HashSet<string>(StringComparer.Ordinal){GetDocumentPath(documentIndex)};var resources=new HashSet<string>(GetResourcePaths(documentIndex),StringComparer.Ordinal);result.UnionWith(resources);
        void Page(string path,OfdPage page)
        {result.Add(path);foreach(var r in LocalResourcePaths(path,page)){result.Add(r);resources.Add(r);}if(result.Count>10000)throw new InvalidDataException("Annotation definition-part limit exceeded.");}
        for(var i=1;i<=document.Pages.Count;i++)Page(GetPagePath(i,documentIndex),GetPage(i,documentIndex));
        foreach(var t in document.Templates)Page(GetTemplatePath(t.Id,documentIndex),GetTemplate(t.Id,documentIndex));
        if(result.Count>10000)throw new InvalidDataException("Annotation definition-part limit exceeded.");
        var graph=new DefinitionGraph(Array.AsReadOnly(result.ToArray()),Array.AsReadOnly(resources.ToArray()));definitionGraphs.Add(documentIndex,graph);return graph;
    }
    /// <summary>Known document/page/template/resource definition IDs; scoped duplicate resource IDs are retained as one occupied value.</summary>
    public HashSet<OfdId> GetDefinitionIds(int documentIndex=0)
    {
        EnsureOpen();if(definitionIds.TryGetValue(documentIndex,out var cached)){resourceBudget.Visit(cached.Count);return new(cached);}
        var ids=new HashSet<OfdId>();long nodes=0;
        var graph=GetDefinitionGraph(documentIndex);var resources=graph.Resources.ToHashSet(StringComparer.Ordinal);
        foreach(var path in graph.Parts)
        {
            if(resources.Contains(path))_=LoadResourceDocument(path);
            var part=partDefinitions.TryGetValue(path,out var old)?old:CacheDefinitionIds(path,ReadXmlPart(path),true);
            nodes+=part.Nodes;if(nodes>1000000)throw new InvalidDataException("Annotation XML definition budget exceeded.");
            if(part.Ids==null){resourceBudget.Visit(part.RawIds.Count);part.Ids=Array.AsReadOnly(part.RawIds.Select(OfdId.Parse).ToArray());}
            resourceBudget.Visit(part.Ids.Count);ids.UnionWith(part.Ids);
        }
        resourceBudget.Visit(ids.Count);definitionIds.Add(documentIndex,ids);return new(ids);
    }
    private PartDefinitions CacheDefinitionIds(string path,XDocument xml,bool chargeNodes)
    {
        if(partDefinitions.TryGetValue(path,out var old))return old;var root=xml.Root!;var nodes=XmlSnapshot.Measure(xml,1000000,16*1024*1024).Nodes;
        if(chargeNodes)resourceBudget.Xml(nodes);var count=root.DescendantsAndSelf().Count(e=>e.Attribute("ID")!=null);resourceBudget.Visit(count);
        // Keep opaque extension IDs lexical in the general resource snapshot. Numeric interpretation
        // belongs to the explicitly requested strict OFD definition graph, not basic catalog reading.
        var ids=Array.AsReadOnly(root.DescendantsAndSelf().Where(e=>e.Attribute("ID")!=null).Select(e=>e.RequireAttribute("ID")).ToArray());
        var result=new PartDefinitions(nodes,ids);partDefinitions.Add(path,result);return result;
    }
}
