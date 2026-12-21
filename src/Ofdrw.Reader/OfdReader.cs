using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Font;

namespace Ofdrw.Reader;

/// <summary>Native .NET reader for document metadata, ordered pages, resource paths and literal TextCode content.</summary>
public sealed partial class OfdReader : IDisposable
{
    private readonly OfdPackage package;
    private readonly OfdParsingOptions parsing;
    private readonly ResourceBudget resourceBudget;
    public StyleUsage StyleUsage {get{EnsureOpen();return resourceBudget.Styles.Usage;}}
    private readonly Dictionary<OfdDocument,ResourceCatalog> canonicalDocumentResources=[];
    private readonly Dictionary<int,IReadOnlyList<string>> documentResourcePaths=[];
    private readonly Dictionary<string,IReadOnlyList<string>> localResourcePaths=new(StringComparer.Ordinal);
    private readonly Dictionary<(ResourceCatalog Basis,string Paths),ResourceCatalog> scopedResources=[];
    private readonly EmbeddedFontCache embeddedFonts;
    public EmbeddedFontUsage EmbeddedFontUsage {get{EnsureOpen();return embeddedFonts.Usage;}}
    public EmbeddedFontNameUsage EmbeddedFontNameUsage {get{EnsureOpen();return embeddedFonts.NameUsage;}}
    private readonly Dictionary<int, OfdDocument> documents = [];
    private readonly Dictionary<int,string> documentPaths=[];
    private Dictionary<string,string>? canonicalPartPaths;
    private readonly Dictionary<(OfdDocument Document,OfdId Id),string> templatePaths=[];
    private long templatePathWorkBytes;
    private string CanonicalPartPath(string path)
    {
        canonicalPartPaths??=package.Parts.ToDictionary(p=>p,p=>p,StringComparer.Ordinal);
        return canonicalPartPaths.GetValueOrDefault(path,path);
    }
    private readonly Dictionary<string,OfdDocument> documentModelsByPath=new(StringComparer.Ordinal);
    private long documentModelInputBytes;
    private readonly Dictionary<OfdDocument, Dictionary<OfdId, TemplateDefinition>> templateDefinitions = [];
    private readonly Dictionary<string, OfdPage> pages = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ResourceCatalog> documentResources = [];
    private readonly Dictionary<string, ResourceDocument> resourceDocuments = new(StringComparer.Ordinal);
    private readonly Dictionary<string,System.Runtime.ExceptionServices.ExceptionDispatchInfo> resourceFailures=new(StringComparer.Ordinal);
    private long resourceInputBytes;
    public int ResourceCachedFailures { get {EnsureOpen();return resourceFailures.Count;} }
    public long ResourceInputWorkBytes { get {EnsureOpen();return resourceInputBytes;} }
    private readonly Dictionary<(int Document, string Path), ResourceCatalog> pageResources = [];
    private readonly bool leaveOpen;
    private bool disposed;
    public OfdRoot Root { get; }

    private OfdReader(OfdPackage package, OfdParsingOptions? parsing,ResourceLimits? resourceLimits,CompositeLimits? compositeLimits,bool leaveOpen=false)
    {
        this.package = package;
        this.leaveOpen = leaveOpen;
        this.parsing = parsing ?? new();
        try { InitializeComposites(compositeLimits);resourceBudget=new(resourceLimits??new());embeddedFonts=new(resourceBudget.Limits.Fonts,EnsureOpen,GetPartLength,ReadPart);Root = OfdRoot.Parse(package.ReadXml("OFD.xml"), this.parsing); }
        catch { if (!leaveOpen) package.Dispose(); throw; }
    }

    public static OfdReader Open(OfdPackage package, bool leaveOpen = true, OfdParsingOptions? parsing = null, ResourceLimits? resourceLimits = null, CompositeLimits? compositeLimits = null) => new(package ?? throw new ArgumentNullException(nameof(package)), parsing, resourceLimits, compositeLimits, leaveOpen);

    public static OfdReader Open(string path, PackageLimits? limits = null, OfdParsingOptions? parsing = null,ResourceLimits? resourceLimits=null,CompositeLimits? compositeLimits=null) => new(OfdPackage.Open(path, limits), parsing,resourceLimits,compositeLimits);
    public static OfdReader Open(Stream stream, PackageLimits? limits = null, bool leaveOpen = true, OfdParsingOptions? parsing = null,ResourceLimits? resourceLimits=null,CompositeLimits? compositeLimits=null) => new(OfdPackage.Open(stream, limits, leaveOpen), parsing,resourceLimits,compositeLimits);
    public ResourceUsage ResourceUsage { get {EnsureOpen();return resourceBudget.Usage;} }

    public string GetDocumentPath(int documentIndex = 0)
    {
        EnsureOpen();
        if (documentIndex < 0 || documentIndex >= Root.Documents.Count) throw new ArgumentOutOfRangeException(nameof(documentIndex));
        if(documentPaths.TryGetValue(documentIndex,out var cached))return cached;
        var path=CanonicalPartPath(PackagePath.Resolve("",Root.Documents[documentIndex].DocumentRoot));
        documentPaths.Add(documentIndex,path);return path;
    }

    /// <summary>Bounded passive Document/Extensions subtree, or null when absent. Extension semantics are never interpreted or fetched.</summary>
    public OfdExtensions? GetDocumentExtensions(int documentIndex = 0) => GetDocument(documentIndex).Extensions;
    public OfdDocument GetDocument(int documentIndex = 0)
    {
        var path = GetDocumentPath(documentIndex);
        if (documents.TryGetValue(documentIndex, out var cached)) return cached;
        if(documentModelsByPath.TryGetValue(path,out cached)){documents.Add(documentIndex,cached);return cached;}
        var length=package.GetPartLength(path);if(length>128*1024*1024-documentModelInputBytes)throw new InvalidDataException("Reader cumulative document model XML input exceeds128MiB.");documentModelInputBytes+=length;
        var xml=ReadXmlPart(path);var pending=PreflightNavigationDefinition(xml);var document = OfdDocument.Parse(xml);
        RetainNavigationDefinition(pending);documentModelsByPath.Add(path,document);
        documents.Add(documentIndex, document);
        return document;
    }
    public int GetPageCount(int documentIndex = 0) => GetDocument(documentIndex).Pages.Count;

    public string GetPagePath(int pageNumber, int documentIndex = 0)
    {
        var document = GetDocument(documentIndex);
        if (pageNumber <= 0 || pageNumber > document.Pages.Count) throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page numbers start at one.");
        return PackagePath.Resolve(PackagePath.Directory(GetDocumentPath(documentIndex)), document.Pages[pageNumber - 1].BaseLocation);
    }

    public OfdPage GetPage(int pageNumber, int documentIndex = 0) => LoadPage(GetPagePath(pageNumber, documentIndex));

    private OfdPage LoadPage(string path)
    {
        EnsureOpen();
        path=CanonicalPartPath(path);
        if (pages.TryGetValue(path, out var cached)) return cached;
        if(pageFailures.TryGetValue(path,out var failure))failure.Throw();
        if(pages.Count+pageFailures.Count>=2048)throw new InvalidDataException("Reader physical page/template model admission exceeds2048.");
        try
        {
        var length=package.GetPartLength(path);if(length>128*1024*1024-pageModelInputBytes)throw new InvalidDataException("Reader cumulative page model XML input exceeds128MiB.");pageModelInputBytes+=length;
        var input=package.ReadXml(path);PageBlockTree.PreflightXml(input);
        var xml=parsing.NormalizeNamespaces(input);var pending=PreflightObjectLinks(xml);
        ChargePageStructure(PageBlockTree.MeasurePage(xml,!parsing.AllowAnonymousPageBlocks));
        var page = OfdPage.Parse(xml,parsing);
        if(pending>0){physicalLinkedPages++;physicalLinks+=pending;}
        pages.Add(path, page);
        return page;
        }
        catch(Exception error)when(CompositeError(error)){pageFailures.Add(path,System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error));throw;}
    }

    public string GetTemplatePath(OfdId id, int documentIndex = 0)
    {
        var definition = GetTemplateDefinition(id, documentIndex);
        var key=(GetDocument(documentIndex),id);if(templatePaths.TryGetValue(key,out var cached))return cached;
        var documentPath=GetDocumentPath(documentIndex);
        // Charge actual uncached path resolution before joins/splitting allocate strings.
        // Reused existing ZIP keys keep per-instance SourcePath from duplicating long names.
        var work=2L*(documentPath.Length+definition.BaseLocation.Length+1);
        if(work>128*1024*1024-templatePathWorkBytes)throw new InvalidDataException("Reader cumulative template path resolution exceeds128MiB.");templatePathWorkBytes+=work;
        var path=PackagePath.Resolve(PackagePath.Directory(documentPath),definition.BaseLocation);
        var canonical=CanonicalPartPath(path);
        if(canonicalPartPaths!.ContainsKey(path)&&templatePaths.Count<10000)templatePaths.Add(key,canonical);
        return canonical;
    }

    private TemplateDefinition GetTemplateDefinition(OfdId id, int documentIndex)
    {
        id.Validate();
        var document = GetDocument(documentIndex);
        if (!templateDefinitions.TryGetValue(document, out var index))
        {
            index = [];
            foreach (var definition in document.Templates)
                if (!index.TryAdd(definition.Id, definition)) throw new InvalidDataException("Duplicate template definition ID.");
            templateDefinitions.Add(document, index);
        }
        return index.TryGetValue(id, out var result) ? result : throw new InvalidDataException($"Template {id} is not declared in document {documentIndex}.");
    }

    public Box GetPageBox(int pageNumber, int documentIndex = 0)
    {
        return GetPageArea(pageNumber, documentIndex).EffectiveBox ?? throw new InvalidDataException("Page Area has no physical, application or content box.");
    }

    public PageArea GetPageArea(int pageNumber, int documentIndex = 0)
    {
        var page = GetPage(pageNumber, documentIndex);
        if (page.Area is { } area) return area;
        if (page.Templates.Count >= 4096) throw new InvalidDataException("Template reference limit exceeded.");
        PageArea? templateArea = null;
        var highestOrder = -1;
        foreach (var reference in page.Templates)
        {
            var definition = GetTemplateDefinition(reference.Id, documentIndex);
            var template = LoadPage(GetTemplatePath(reference.Id, documentIndex));
            if (template.Area?.EffectiveBox is not null && (int)definition.Order > highestOrder)
            {
                templateArea = template.Area;
                highestOrder = (int)definition.Order;
            }
        }
        return templateArea ?? GetDocument(documentIndex).DefaultArea ?? new PageArea(Box.A4);
    }

    public ResourceCatalog GetResources(int documentIndex = 0)
    {
        EnsureOpen();
        if (documentResources.TryGetValue(documentIndex, out var cached)) return cached;
        var document=GetDocument(documentIndex);
        if(canonicalDocumentResources.TryGetValue(document,out cached)){documentResources.Add(documentIndex,cached);return cached;}
        var result = new ResourceCatalog(GetResourcePaths(documentIndex), LoadResourceDocument, ReadPart,resourceBudget,embeddedFonts);
        canonicalDocumentResources.Add(document,result);
        documentResources.Add(documentIndex, result);
        return result;
    }

    private ResourceDocument LoadResourceDocument(string path)
    {
        EnsureOpen();
        path=CanonicalPartPath(path);
        if (resourceDocuments.TryGetValue(path, out var cached)) return cached;
        if(resourceFailures.TryGetValue(path,out var failure))failure.Throw();
        if(resourceDocuments.Count+resourceFailures.Count>=resourceBudget.Limits.MaxDocuments)throw new InvalidDataException("Resource physical model admission budget exceeded.");
        try
        {
        var length=GetPartLength(path);if(length>128*1024*1024-resourceInputBytes)throw new InvalidDataException("Resource XML input-work exceeds128MiB.");resourceInputBytes+=length;
        var input=package.ReadXml(path);var cost=XmlSnapshot.Measure(input,1000000,16*1024*1024);
        var inputRoot=input.Root??throw new InvalidDataException("Missing resource XML root.");
        resourceBudget.Document(inputRoot.Elements().Sum(c=>c.Elements().Count()),cost.Nodes);
        var xml=parsing.NormalizeNamespaces(input);
        _=OfdXml.RequireRoot(xml,"Res");
        var document = ResourceDocument.Parse(xml);
        CacheDefinitionIds(path,xml,false);
        resourceDocuments.Add(path, document);
        return document;
        }
        catch(Exception error)when(CompositeError(error)){resourceFailures.Add(path,System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error));throw;}
    }

    public ResourceCatalog GetPageResources(int pageNumber, int documentIndex = 0) => ResourcesForPage(GetPagePath(pageNumber, documentIndex), documentIndex);
    public OfdPage GetTemplate(OfdId id,int documentIndex=0)=>LoadPage(GetTemplatePath(id,documentIndex));
    public ResourceCatalog GetTemplateResources(OfdId id,int documentIndex=0)=>ResourcesForPage(GetTemplatePath(id,documentIndex),documentIndex);

    private ResourceCatalog ResourcesForPage(string path, int documentIndex)
    {
        EnsureOpen();
        if (pageResources.TryGetValue((documentIndex, path), out var cached)) return cached;
        var page = LoadPage(path);
        var basis = GetResources(documentIndex);
        if (page.ResourcePaths.Count == 0) return basis;
        var paths=LocalResourcePaths(path,page);
        // NUL cannot occur in a canonical package path (PackagePath rejects all controls), so the ordered key is unambiguous.
        var key=(basis,string.Join('\0',paths));
        if(scopedResources.TryGetValue(key,out var shared)){pageResources.Add((documentIndex,path),shared);return shared;}
        var result = new ResourceCatalog(paths, LoadResourceDocument, ReadPart,resourceBudget,embeddedFonts,basis);
        scopedResources.Add(key,result);
        pageResources.Add((documentIndex, path), result);
        return result;
    }

    /// <summary>Orders whole template/host pages, then each page's layers; never recursively expands template-of-template nodes.</summary>
    private IReadOnlyList<SceneLayer> BuildDrawingSequence(int pageNumber, int documentIndex = 0)
    {
        var hostPath = GetPagePath(pageNumber, documentIndex);
        var host = LoadPage(hostPath);
        if (host.Templates.Count >= 4096) throw new InvalidDataException("Drawing scene source limit exceeded.");
        var sources = new List<(string Path, bool IsTemplate, LayerType Order,int Instance)>();
        long layerCount = 0, objectCount = 0, structureCount = 0;
        void AddSource(string path, bool template, LayerType order,int instance=-1)
        {
            if (sources.Count >= 4096) throw new InvalidDataException("Drawing scene source limit exceeded.");
            var page = LoadPage(path);
            layerCount += page.Layers.Count; objectCount += page.Objects.Count;
            structureCount+=page.Structure.Blocks+page.Structure.Objects;
            if (layerCount > 4096 || objectCount > 100000 || structureCount>100000) throw new InvalidDataException("Expanded drawing scene layer/object/container limit exceeded.");
            sources.Add((path, template, order,instance));
        }
        // Count every reference occurrence before creating any expanded SceneLayer array.
        for(var i=0;i<host.Templates.Count;i++){var reference=host.Templates[i];AddSource(GetTemplatePath(reference.Id,documentIndex),true,reference.Order??LayerType.Body,i);}
        AddSource(hostPath, false, LayerType.Body);
        if(structureCount>1000000-sceneOccurrences)throw new InvalidDataException("Reader aggregate drawing scene occurrences exceeds1000000 before expansion.");
        sceneOccurrences+=structureCount;
        var result=sources.OrderBy(s => s.Order).SelectMany(source => LoadPage(source.Path).Layers.OrderBy(l => l.Type)
            .Select(layer => new SceneLayer(source.Path, source.IsTemplate, layer, ResourcesForPage(source.Path, documentIndex), GetDocument(documentIndex).DefaultColorSpace,TemplateInstance:source.Instance))).ToList();
        var pageId=GetDocument(documentIndex).Pages[pageNumber-1].Id;
        foreach(var page in GetAnnotationAppearances(documentIndex).Where(p=>p.PageId==pageId))
            foreach(var annotation in page.Annotations.Where(a=>a.Metadata.Visible))
            {
                var count=annotation.DrawingObjectCount;
                if(++layerCount>4096||count>100000-objectCount)throw new InvalidDataException("Expanded annotation scene limit exceeded.");objectCount+=count;
                if(count>1000000-sceneOccurrences)throw new InvalidDataException("Reader annotation scene occurrence budget exceeded before allocation.");sceneOccurrences+=count;
                result.Add(new(page.PartPath,false,new(annotation.Id,LayerType.Foreground,null,annotation.DrawingObjects),GetResources(documentIndex),GetDocument(documentIndex).DefaultColorSpace,true));
            }
        return result.AsReadOnly();
    }

    /// <summary>Literal text in supported template/body/vector drawing order; excludes sidecar annotations, not visual reading-order reconstruction.</summary>
    public IReadOnlyList<string> GetPageTextWithTemplates(int pageNumber, int documentIndex = 0)
    {RequireUnrestrictedPermissions(documentIndex,"Source text extraction");return Array.AsReadOnly(
        GetRenderableSequence(pageNumber, documentIndex).Where(l=>!l.IsAnnotation).SelectMany(l => l.Layer.Objects).Select(o => o.ToXml())
            .Where(e => e.Name == OfdXml.Namespace + "TextObject").SelectMany(e => e.Elements(OfdXml.Namespace + "TextCode")).Select(e => e.Value).ToArray());}

    /// <summary>Returns literal TextCode strings in XML order; does not reconstruct visual reading order or template text.</summary>
    public IReadOnlyList<string> GetPageText(int pageNumber, int documentIndex = 0)
    {RequireUnrestrictedPermissions(documentIndex,"Source text extraction");return Array.AsReadOnly(GetPage(pageNumber, documentIndex).TextObjects.SelectMany(t => t.Codes).Select(c => c.Text).ToArray());}

    public IReadOnlyList<string> ExtractText(int documentIndex = 0)
    {
        var text = new List<string>();
        var count = GetPageCount(documentIndex);
        for (var page = 1; page <= count; page++) text.AddRange(GetPageText(page, documentIndex));
        return text.AsReadOnly();
    }

    public IReadOnlyList<string> GetResourcePaths(int documentIndex = 0)
    {
        EnsureOpen();if(documentResourcePaths.TryGetValue(documentIndex,out var cached))return cached;
        var directory = PackagePath.Directory(GetDocumentPath(documentIndex));
        var doc = GetDocument(documentIndex);
        var result=ResolveResourcePaths(directory,doc.PublicResources.Concat(doc.DocumentResources));documentResourcePaths.Add(documentIndex,result);return result;
    }
    private IReadOnlyList<string> ResolveResourcePaths(string directory,IEnumerable<string> references)
    {var result=new List<string>();foreach(var location in references){resourceBudget.Reference(directory,location);result.Add(PackagePath.Resolve(directory,location));}return result.AsReadOnly();}
    private IReadOnlyList<string> LocalResourcePaths(string path,OfdPage page)
    {if(localResourcePaths.TryGetValue(path,out var old))return old;var result=ResolveResourcePaths(PackagePath.Directory(path),page.ResourcePaths);localResourcePaths.Add(path,result);return result;}

    public SfntFont GetFontMetrics(OfdId id, int documentIndex = 0) => LoadFont(GetResources(documentIndex), id);
    public SfntFont GetPageFontMetrics(int pageNumber, OfdId id, int documentIndex = 0) => LoadFont(GetPageResources(pageNumber, documentIndex), id);
    private SfntFont LoadFont(ResourceCatalog catalog, OfdId id)
    {
        EnsureOpen();
        return catalog.ResolveEmbeddedFont(id).Font;
    }

    public XDocument ReadXmlPart(string location) { EnsureOpen(); return parsing.NormalizeNamespaces(package.ReadXml(location)); }
    public byte[] ReadPart(string location) { EnsureOpen(); return package.ReadPart(location); }
    public long GetPartLength(string location) { EnsureOpen(); return package.GetPartLength(location); }
    public byte[] ReadPart(string location,long maxBytes) { EnsureOpen(); return package.ReadPart(location,maxBytes); }
    public IReadOnlyList<string> Parts { get { EnsureOpen(); return package.Parts; } }
    private void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (!leaveOpen) package.Dispose();
    }
}
