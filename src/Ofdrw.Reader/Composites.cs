using System.Runtime.ExceptionServices;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record CompositeLimits(int MaxScenes=2048,int MaxDefinitions=1024,int MaxInstances=4096,int MaxExpandedObjects=65536,
    long MaxDefinitionCharacters=8*1024*1024,long MaxExpandedCharacters=64*1024*1024,long MaxExpandedNodes=1000000,int MaxAuditedIds=100000,long MaxAuditInputBytes=128*1024*1024,long MaxAuditNodes=1000000,long MaxDependencyVisits=1000000,long MaxDependencyCharacters=32*1024*1024,long MaxDependencyNodes=1000000);
public sealed record CompositeUsage(int Scenes,int Definitions,int Instances,int ExpandedObjects,long DefinitionCharacters,long ExpandedCharacters,long ExpandedNodes,int AuditedIds,int CachedFailures,long AuditInputBytes,long AuditNodes,long DependencyVisits,long DependencyCharacters,long DependencyNodes);

public sealed partial class OfdReader
{
    private CompositeLimits compositeLimits=new();
    private readonly Dictionary<ResourceDescriptor,CompositeGraphicUnit> vectors=[];
    private readonly Dictionary<ResourceDescriptor,ExceptionDispatchInfo> vectorFailures=[];
    private readonly Dictionary<OfdDocument,ExceptionDispatchInfo?> compositeAudits=[];
    private readonly Dictionary<string,IReadOnlyList<OfdId>> compositePartIds=new(StringComparer.Ordinal);
    private readonly HashSet<(ResourceCatalog Scope,ResourceDescriptor Unit)> compositeClosures=[];
    private readonly HashSet<(ResourceCatalog Scope,ResourceDescriptor Unit)> compositeAdmissions=[];
    private readonly Dictionary<(ResourceCatalog Scope,ResourceDescriptor Unit),int> compositeHeights=[];
    private const int MaxCompositeDepth=8;
    private readonly Dictionary<(ResourceCatalog Scope,ResourceDescriptor Unit),ExceptionDispatchInfo> compositeClosureFailures=[];
    private readonly Dictionary<(ResourceCatalog Scope,OfdId Id),ExceptionDispatchInfo?> compositeLayerStyles=[];
    private long compositeAuditBytes,compositeAuditNodes,compositeDependencyVisits,compositeDependencyChars,compositeDependencyNodes;
    private readonly Dictionary<(OfdDocument Document,string Path,OfdId Page),IReadOnlyList<SceneLayer>> compositeScenes=[];
    private readonly Dictionary<(OfdDocument Document,string Path,OfdId Page),ExceptionDispatchInfo> compositeFailures=[];
    private int compositeDefinitions,compositeInstances,compositeObjects,compositeIds,compositeRetainedIds;
    private long compositeDefinitionChars,compositeExpandedChars,compositeExpandedNodes;
    private void InitializeComposites(CompositeLimits? value)
    {
        compositeLimits=value??new();var l=compositeLimits;
        if(l.MaxScenes is <1 or >4096||l.MaxDefinitions is <1 or >4096||l.MaxInstances is <1 or >65536||l.MaxExpandedObjects is <1 or >262144||l.MaxDefinitionCharacters is <1 or >32*1024*1024||l.MaxExpandedCharacters is <1 or >256*1024*1024||l.MaxExpandedNodes is <1 or >4000000||l.MaxAuditedIds is <1 or >1000000||l.MaxAuditInputBytes is <1 or >256*1024*1024||l.MaxAuditNodes is <1 or >4000000||l.MaxDependencyVisits is <1 or >4000000||l.MaxDependencyCharacters is <1 or >128*1024*1024||l.MaxDependencyNodes is <1 or >4000000)throw new ArgumentOutOfRangeException(nameof(value));
    }
    public CompositeUsage CompositeUsage { get{EnsureOpen();return new(compositeScenes.Count,compositeDefinitions,compositeInstances,compositeObjects,compositeDefinitionChars,compositeExpandedChars,compositeExpandedNodes,compositeIds,compositeFailures.Count+vectorFailures.Count+compositeAudits.Values.Count(v=>v!=null)+compositeClosureFailures.Count,compositeAuditBytes,compositeAuditNodes,compositeDependencyVisits,compositeDependencyChars,compositeDependencyNodes);} }
    private CompositeGraphicUnit Vector(ResourceDescriptor descriptor)
    {
        if(descriptor.Kind!=ResourceKind.CompositeGraphicUnit)throw new InvalidDataException("Composite ResourceID has the wrong resource kind.");
        if(vectors.TryGetValue(descriptor,out var old))return old;if(vectorFailures.TryGetValue(descriptor,out var failure))failure.Throw();
        if(compositeDefinitions>=compositeLimits.MaxDefinitions)throw new InvalidDataException("Reader composite definition count exceeded.");
        compositeDefinitions++;
        try
        {
            var cost=descriptor.CompositeCost;if(cost.Characters>compositeLimits.MaxDefinitionCharacters-compositeDefinitionChars)throw new InvalidDataException("Reader composite definition character budget exceeded.");compositeDefinitionChars+=cost.Characters;
            var model=CompositeGraphicUnit.Parse(descriptor.ToXml());vectors.Add(descriptor,model);return model;
        }
        catch(Exception error)when(CompositeError(error)){vectorFailures.TryAdd(descriptor,ExceptionDispatchInfo.Capture(error));throw;}
    }
    private static bool CompositeError(Exception e)=>e is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or OverflowException or KeyNotFoundException or System.Xml.XmlException;
    private void AuditCompositeIds(int document)
    {
        var model=GetDocument(document);if(compositeAudits.TryGetValue(model,out var failure)){failure?.Throw();return;}
        // Do not retain arbitrarily many failed audits from aliases/invalid documents.
        if(compositeAudits.Count>=compositeLimits.MaxScenes)throw new InvalidDataException("Reader composite document audit scope budget exceeded.");
        try
        {
            var seen=new HashSet<OfdId>();
            foreach(var path in GetDefinitionParts(document))
            {
                if(!compositePartIds.TryGetValue(path,out var ids))
                {
                    var length=GetPartLength(path);if(length>compositeLimits.MaxAuditInputBytes-compositeAuditBytes)throw new InvalidDataException("Composite audit XML input-work budget exceeded.");compositeAuditBytes+=length;
                    var xml=ReadXmlPart(path).Root!;var values=new List<OfdId>();
                    foreach(var e in xml.DescendantsAndSelf())
                    {
                        if(compositeAuditNodes>=compositeLimits.MaxAuditNodes)throw new InvalidDataException("Composite aggregate audit XML node budget exceeded.");compositeAuditNodes++;
                        if(e.Attribute("ID")is{}a){if(values.Count>=compositeLimits.MaxAuditedIds)throw new InvalidDataException("Composite physical ID cache budget exceeded.");if(compositeRetainedIds>=compositeLimits.MaxAuditedIds)throw new InvalidDataException("Composite retained numeric ID budget exceeded.");compositeRetainedIds++;values.Add(OfdId.Parse(a.Value));}
                    }
                    ids=values.AsReadOnly();compositePartIds.Add(path,ids);
                }
                foreach(var id in ids)
                {
                    if(compositeIds>=compositeLimits.MaxAuditedIds)throw new InvalidDataException("Reader composite numeric ID audit work budget exceeded.");compositeIds++;
                    if(!seen.Add(id))throw new NotSupportedException("Composite documents require document-unique numeric definition IDs; shadowed/colliding IDs are unsupported.");
                }
            }
            compositeAudits.Add(model,null);
        }
        catch(Exception error)when(CompositeError(error)){compositeAudits.TryAdd(model,ExceptionDispatchInfo.Capture(error));throw;}
    }
    private void ChargeCompositeDependency(CompositeXmlCost cost=default)
    {
        if(compositeDependencyVisits>=compositeLimits.MaxDependencyVisits||cost.Characters>compositeLimits.MaxDependencyCharacters-compositeDependencyChars||cost.Nodes>compositeLimits.MaxDependencyNodes-compositeDependencyNodes)throw new InvalidDataException("Reader composite dependency traversal/XML clone work budget exceeded.");
        compositeDependencyVisits++;compositeDependencyChars+=cost.Characters;compositeDependencyNodes+=cost.Nodes;
    }
    private CompositeGraphicUnit BoundVector(ResourceCatalog scope,OfdId id,int document)
        =>BoundVector(scope,id,document,new HashSet<ResourceDescriptor>(),1);
    private CompositeGraphicUnit BoundVector(ResourceCatalog scope,OfdId id,int document,HashSet<ResourceDescriptor> active,int depth)
    {
        if(depth>MaxCompositeDepth)throw new InvalidDataException("Composite reference depth exceeds8.");
        AuditCompositeIds(document);ResourceCatalog declaration;ResolvedResource declared;
        try{declaration=scope.DeclarationScope(id);declared=declaration.Get(id);}catch(KeyNotFoundException){throw new NotSupportedException("Composite resource is not declared in this document/page/template scope.");}
        var resolved=scope.Get(id);if(!ReferenceEquals(declared.Descriptor,resolved.Descriptor)||declared.DescriptorPath!=resolved.DescriptorPath)throw new NotSupportedException("Composite resource shadowing across declaration/instance scopes is unsupported.");
        var vector=Vector(declared.Descriptor);var key=(scope,declared.Descriptor);
        if(active.Contains(declared.Descriptor))throw new InvalidDataException("Cyclic CompositeGraphicUnit reference.");
        if(compositeClosures.Contains(key)){if(depth+compositeHeights[key]-1>MaxCompositeDepth)throw new InvalidDataException("Composite cached reference depth exceeds8.");return vector;}if(compositeClosureFailures.TryGetValue(key,out var failed))failed.Throw();
        if(compositeAdmissions.Count>=compositeLimits.MaxInstances)throw new InvalidDataException("Composite dependency-scope admission budget exceeded.");
        compositeAdmissions.Add(key); // Reserve before traversing children, including pending ancestors.
        try
        {
            active.Add(declared.Descriptor);var height=1;
            ChargeCompositeDependency(vector.Cost); // Every actual unit-child XML scan, including new alias catalogs.
            var checkedIds=new HashSet<OfdId>();var activeParameters=new HashSet<OfdId>();
            void Reference(OfdId target,ResourceKind kind,int depth=0)
            {
                ChargeCompositeDependency();if(depth>=128)throw new InvalidDataException("Composite dependency depth exceeds128.");
                ResolvedResource raw;try{raw=declaration.Get(target);}catch(KeyNotFoundException){throw new NotSupportedException("Composite child dependency is not visible in the vector declaration scope.");}
                var effective=scope.Get(target);if(raw.Descriptor.Kind!=kind||effective.Descriptor.Kind!=kind)throw new InvalidDataException("Composite dependency has the wrong resource kind.");
                if(!ReferenceEquals(raw.Descriptor,effective.Descriptor)||raw.DescriptorPath!=effective.DescriptorPath||raw.DataPath!=effective.DataPath)throw new NotSupportedException("Composite dependency shadowing is unsupported.");
                if(kind==ResourceKind.MultiMedia&&!string.Equals(raw.Descriptor.Media?.Type,"Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Composite image references nonimage multimedia.");
                if(raw.DataPath is{}data)_=GetPartLength(data);
                if(kind==ResourceKind.DrawParam&&activeParameters.Contains(target))throw new InvalidDataException("Cyclic composite DrawParam dependency.");
                if(!checkedIds.Add(target))return;
                ChargeCompositeDependency(raw.Descriptor.BoundedXmlCost); // Before descriptor.ToXml clones.
                var xml=raw.Descriptor.ToXml();
                if(kind==ResourceKind.DrawParam)
                {
                    activeParameters.Add(target);
                    if(xml.Attribute("Relative")is{}relative)Reference(OfdId.Parse(relative.Value),ResourceKind.DrawParam,depth+1);
                }
                foreach(var color in xml.DescendantsAndSelf().Where(e=>e.Name==OfdXml.Namespace+"FillColor"||e.Name==OfdXml.Namespace+"StrokeColor"||e.Name==OfdXml.Namespace+"Color"&&e.Parent?.Name==OfdXml.Namespace+"Segment"))if(color.Attribute("ColorSpace")is{}cs)Reference(OfdId.Parse(cs.Value),ResourceKind.ColorSpace,depth+1);
                if(kind==ResourceKind.DrawParam)activeParameters.Remove(target);
            }
            foreach(var graphic in vector.Objects)
            {
                foreach(var e in graphic.ToXml().DescendantsAndSelf())foreach(var attribute in e.Attributes())
                {
                    if(attribute.Name.Namespace!=XNamespace.None)continue;
                    var kind=attribute.Name.LocalName switch{"Font"=>ResourceKind.Font,"ResourceID"=>e.Name==OfdXml.Namespace+"CompositeObject"?ResourceKind.CompositeGraphicUnit:ResourceKind.MultiMedia,"ImageMask"or"Substitution"=>ResourceKind.MultiMedia,"DrawParam"=>ResourceKind.DrawParam,"ColorSpace"=>ResourceKind.ColorSpace,_=>ResourceKind.Unknown};
                    if(kind==ResourceKind.CompositeGraphicUnit)
                    {
                        ChargeCompositeDependency();var target=OfdId.Parse(attribute.Value);ResolvedResource declaredChild;
                        try{declaredChild=declaration.Get(target);}catch(KeyNotFoundException){throw new NotSupportedException("Nested Composite is not visible in the parent vector declaration scope.");}
                        var effectiveChild=scope.Get(target);
                        if(declaredChild.Descriptor.Kind!=ResourceKind.CompositeGraphicUnit||effectiveChild.Descriptor.Kind!=ResourceKind.CompositeGraphicUnit)throw new InvalidDataException("Nested Composite dependency has the wrong resource kind.");
                        if(!ReferenceEquals(declaredChild.Descriptor,effectiveChild.Descriptor)||declaredChild.DescriptorPath!=effectiveChild.DescriptorPath)throw new NotSupportedException("Nested Composite dependency shadowing is unsupported.");
                        var child=BoundVector(scope,target,document,active,depth+1);height=Math.Max(height,1+compositeHeights[(scope,effectiveChild.Descriptor)]);
                    }
                    else if(kind!=ResourceKind.Unknown)Reference(OfdId.Parse(attribute.Value),kind);
                }
            }
            if(GetDocument(document).DefaultColorSpace is{}defaultCs)Reference(defaultCs,ResourceKind.ColorSpace);
            compositeHeights.Add(key,height);compositeClosures.Add(key);return vector;
        }
        catch(Exception error)when(CompositeError(error)){if(depth==1)compositeClosureFailures.TryAdd(key,ExceptionDispatchInfo.Capture(error));throw;}
        finally{active.Remove(declared.Descriptor);if(!compositeClosures.Contains(key)&&!compositeClosureFailures.ContainsKey(key))compositeAdmissions.Remove(key);}
    }
    /// <summary>Document-scoped acyclic vector resource closure, at most8definitions per reference path. No graphics/action execution.</summary>
    public CompositeGraphicUnit GetComposite(OfdId resourceId,int documentIndex=0)=>BoundVector(GetResources(documentIndex),resourceId,documentIndex);
    /// <summary>Validate a vector in this document's reader-owned page/template resource view.
    /// Declaration-local dependencies must remain visible without ID shadowing; no cross-page fallback.</summary>
    public CompositeGraphicUnit GetScopedComposite(OfdId resourceId,ResourceCatalog resourceScope,int documentIndex=0)
    {
        ArgumentNullException.ThrowIfNull(resourceScope);
        if(!ReferenceEquals(resourceScope.DocumentScope,GetResources(documentIndex)))throw new ArgumentException("Composite resource scope belongs to another reader/document.",nameof(resourceScope));
        return BoundVector(resourceScope,resourceId,documentIndex);
    }
    private void ValidateCompositeLayerStyle(ResourceCatalog scope,OfdId id,int document)
    {
        var key=(scope,id);if(compositeLayerStyles.TryGetValue(key,out var previous)){previous?.Throw();return;}
        if(compositeLayerStyles.Count>=compositeLimits.MaxInstances)throw new InvalidDataException("Composite host-style scope admission budget exceeded.");
        try
        {
            var seen=new HashSet<OfdId>();
            void Require(OfdId target,ResourceKind kind)
            {
                ChargeCompositeDependency();var declared=scope.Get(target);
                if(declared.Descriptor.Kind!=kind)throw new InvalidDataException("Composite host-style reference has wrong resource kind.");
                ChargeCompositeDependency(declared.Descriptor.BoundedXmlCost);
            }
            var current=id;
            while(true)
            {
                if(!seen.Add(current)||seen.Count>128)throw new InvalidDataException("Composite host-style Relative cycle/depth limit.");
                Require(current,ResourceKind.DrawParam);var fields=scope.DrawingParameterFields(current);
                foreach(var color in new[]{fields.FillColor,fields.StrokeColor}.OfType<OfdColor>())
                {
                    if(color.ColorSpace is{}cs){Require(cs,ResourceKind.ColorSpace);_=scope.GetColorSpace(cs);}
                    var stops=color.HasAxialShading?color.ReadAxial().Stops:color.HasRadialShading?color.ReadRadial().Stops:Array.Empty<GradientStop>();
                    foreach(var stop in stops)if(stop.Color.ColorSpace is{}stopCs){Require(stopCs,ResourceKind.ColorSpace);_=scope.GetColorSpace(stopCs);}
                }
                if(fields.Relative is not{}parent)break;current=parent;
            }
            scope.ValidateDrawingParameters(id);compositeLayerStyles.Add(key,null);
        }
        catch(Exception error)when(CompositeError(error)){compositeLayerStyles.Add(key,ExceptionDispatchInfo.Capture(error));throw;}
    }
    /// <summary>Render-only vector expansion; raw GetDrawingSequence and page object identity remain unchanged.
    /// Wrapper drawing fields are instance-local; group opacity and ambiguous resource scope refuse.
    /// Nested references are planned per occurrence before geometry clones and retain every viewport clip.</summary>
    public IReadOnlyList<SceneLayer> GetRenderableSequence(int pageNumber,int documentIndex=0)
    {
        var document=GetDocument(documentIndex);var key=(document,CanonicalPartPath(GetPagePath(pageNumber,documentIndex)),document.Pages[pageNumber-1].Id);
        if(compositeScenes.TryGetValue(key,out var cached))return cached;if(compositeFailures.TryGetValue(key,out var failure))failure.Throw();
        if(compositeScenes.Count+compositeFailures.Count>=compositeLimits.MaxScenes)throw new InvalidDataException("Reader composite scene admission budget exceeded.");
        try
        {
            var sources=GetDrawingSequence(pageNumber,documentIndex);if(sources.Any(s=>s.Layer.Objects.Any(o=>o.Style.FillColor?.HasTilingPattern==true)))AuditCompositeIds(documentIndex);if(!sources.Any(s=>s.Layer.Objects.Any(o=>o.Kind=="CompositeObject")))return sources;
            var planned=new List<(SceneLayer Source,GraphicObject Owner,CompositeGraphicUnit? Vector,DrawingParameterDefinition? Parent)>();long objects=0,chars=0,nodes=0;var instances=0;
            void Plan(SceneLayer source,GraphicObject owner,CompositeGraphicUnit vector,CompositeXmlCost ownerCost,int ownerClipGroups,int depth)
            {
                if(depth>MaxCompositeDepth)throw new InvalidDataException("Composite expansion depth exceeds8.");
                if(owner.Style.DrawParameter is{}wrapperParameter)ValidateCompositeLayerStyle(source.Resources,wrapperParameter,documentIndex);
                var cost=vector.ExpansionCost(ownerCost);
                if(cost.Nodes>100000||cost.Characters>4*1024*1024)throw new InvalidDataException("Composite instance exceeds projected clone bounds.");
                chars=checked(chars+cost.Characters);nodes=checked(nodes+cost.Nodes);instances++;
                if(instances>compositeLimits.MaxInstances-compositeInstances||objects>compositeLimits.MaxExpandedObjects-compositeObjects||chars>compositeLimits.MaxExpandedCharacters-compositeExpandedChars||nodes>compositeLimits.MaxExpandedNodes-compositeExpandedNodes)throw new InvalidDataException("Reader aggregate composite instance/object/XML expansion budget exceeded before cloning.");
                foreach(var child in vector.Objects)
                {
                    var clipGroups=ownerClipGroups+(child.Style.Clips?.ToXml().Elements().Count()??0)+2;
                    if(clipGroups>128)throw new InvalidDataException("Nested composite accumulated clip groups exceed128 before cloning.");
                    if(child.Kind!="CompositeObject")objects++;
                    else
                    {
                        var childCost=CompositeGraphicUnit.ValidateInstance(child);var nested=BoundVector(source.Resources,child.ResourceId!.Value,documentIndex);
                        // A placed owner carries child XML, inherited owner clips, two viewport clips,
                        // and bounded matrix/path serialization. Do not use unique-definition counts
                        // to discount repeated placements in a shared DAG.
                        var projected=new CompositeXmlCost(checked(childCost.Nodes+ownerCost.Nodes+32),checked(childCost.Characters+ownerCost.Characters+2048));
                        Plan(source,child,nested,projected,clipGroups,depth+1);
                    }
                    if(objects>4096||objects>compositeLimits.MaxExpandedObjects-compositeObjects)throw new InvalidDataException("Expanded vector page exceeds4096objects or reader aggregate object budget.");
                }
            }
            foreach(var source in sources)foreach(var owner in source.Layer.Objects)
            {
                if(owner.Kind!="CompositeObject"){objects++;planned.Add((source,owner,null,null));continue;}
                var ownerCost=CompositeGraphicUnit.ValidateInstance(owner,source.Layer.DrawParameter);var vector=BoundVector(source.Resources,owner.ResourceId!.Value,documentIndex);
                if(source.Layer.DrawParameter is{}layerParameter)ValidateCompositeLayerStyle(source.Resources,layerParameter,documentIndex);
                Plan(source,owner,vector,ownerCost,owner.Style.Clips?.ToXml().Elements().Count()??0,1);
                planned.Add((source,owner,vector,source.Resources.CompositeParameters(owner)));
            }
            if(objects>4096||objects>compositeLimits.MaxExpandedObjects-compositeObjects)throw new InvalidDataException("Expanded vector page exceeds4096objects or reader aggregate object budget.");
            compositeInstances+=instances;compositeObjects+=(int)objects;compositeExpandedChars+=chars;compositeExpandedNodes+=nodes;
            var result=new List<SceneLayer>();
            void Place(SceneLayer source,GraphicObject owner,CompositeGraphicUnit vector,DrawingParameterDefinition? parent,OfdId? rootOwner,OfdId? rootResource,int depth)
            {
                if(depth>MaxCompositeDepth)throw new InvalidDataException("Composite placement depth exceeds8.");
                var items=vector.ExpandGeometry(owner,source.Layer.DrawParameter);var run=new List<GraphicObject>();
                void Flush()
                {
                    if(run.Count==0)return;
                    result.Add(source with{Layer=source.Layer with{Objects=Array.AsReadOnly(run.ToArray()),Entries=null},CompositeOwnerId=rootOwner,CompositeResourceId=rootResource,ParentDrawingParameters=parent});run.Clear();
                }
                foreach(var child in items)
                {
                    if(child.Kind!="CompositeObject"){run.Add(child);continue;}
                    Flush();var next=BoundVector(source.Resources,child.ResourceId!.Value,documentIndex);
                    Place(source,child,next,source.Resources.CompositeParameters(child,parent),rootOwner,rootResource,depth+1);
                }
                Flush();
            }
            foreach(var item in planned)
            {
                if(item.Vector==null)result.Add(item.Source with{Layer=item.Source.Layer with{Objects=Array.AsReadOnly(new[]{item.Owner}),Entries=null},CompositeOwnerId=null,CompositeResourceId=null,ParentDrawingParameters=null});
                else Place(item.Source,item.Owner,item.Vector,item.Parent,item.Owner.Id,item.Owner.ResourceId,1);
            }
            cached=result.AsReadOnly();compositeScenes.Add(key,cached);return cached;
        }
        catch(Exception error)when(CompositeError(error)){compositeFailures.TryAdd(key,ExceptionDispatchInfo.Capture(error));throw;}
    }
    public void ValidateAllComposites(int documentIndex=0)
    {
        if(GetPageCount(documentIndex)>1000||GetDocument(documentIndex).Templates.Count>1000)throw new InvalidDataException("Composite document validation exceeds1000pages/templates.");
        void Validate(ResourceCatalog catalog)
        {foreach(var resource in catalog.Resources.Where(r=>r.Descriptor.Kind==ResourceKind.CompositeGraphicUnit))_=BoundVector(catalog,resource.Descriptor.Id,documentIndex);}
        Validate(GetResources(documentIndex));
        for(var p=1;p<=GetPageCount(documentIndex);p++){Validate(GetPageResources(p,documentIndex));_=GetRenderableSequence(p,documentIndex);}
        foreach(var template in GetDocument(documentIndex).Templates)Validate(GetTemplateResources(template.Id,documentIndex));
    }
}
