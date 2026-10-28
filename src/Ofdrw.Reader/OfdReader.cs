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
    private readonly Dictionary<string, SfntFont> fonts = new(StringComparer.Ordinal);
    private readonly Dictionary<int, OfdDocument> documents = [];
    private readonly Dictionary<int, Dictionary<OfdId, TemplateDefinition>> templateDefinitions = [];
    private readonly Dictionary<string, OfdPage> pages = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ResourceCatalog> documentResources = [];
    private readonly Dictionary<string, ResourceDocument> resourceDocuments = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Document, string Path), ResourceCatalog> pageResources = [];
    private bool disposed;
    public OfdRoot Root { get; }

    private OfdReader(OfdPackage package, OfdParsingOptions? parsing)
    {
        this.package = package;
        this.parsing = parsing ?? new();
        try { Root = OfdRoot.Parse(package.ReadXml("OFD.xml"), this.parsing); }
        catch { package.Dispose(); throw; }
    }

    public static OfdReader Open(string path, PackageLimits? limits = null, OfdParsingOptions? parsing = null) => new(OfdPackage.Open(path, limits), parsing);
    public static OfdReader Open(Stream stream, PackageLimits? limits = null, bool leaveOpen = true, OfdParsingOptions? parsing = null) => new(OfdPackage.Open(stream, limits, leaveOpen), parsing);

    public string GetDocumentPath(int documentIndex = 0)
    {
        EnsureOpen();
        if (documentIndex < 0 || documentIndex >= Root.Documents.Count) throw new ArgumentOutOfRangeException(nameof(documentIndex));
        return PackagePath.Resolve("", Root.Documents[documentIndex].DocumentRoot);
    }

    public OfdDocument GetDocument(int documentIndex = 0)
    {
        var path = GetDocumentPath(documentIndex);
        if (documents.TryGetValue(documentIndex, out var cached)) return cached;
        var document = OfdDocument.Parse(ReadXmlPart(path));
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
        if (pages.TryGetValue(path, out var cached)) return cached;
        var page = OfdPage.Parse(ReadXmlPart(path));
        pages.Add(path, page);
        return page;
    }

    public string GetTemplatePath(OfdId id, int documentIndex = 0)
    {
        var definition = GetTemplateDefinition(id, documentIndex);
        return PackagePath.Resolve(PackagePath.Directory(GetDocumentPath(documentIndex)), definition.BaseLocation);
    }

    private TemplateDefinition GetTemplateDefinition(OfdId id, int documentIndex)
    {
        id.Validate();
        var document = GetDocument(documentIndex);
        if (!templateDefinitions.TryGetValue(documentIndex, out var index))
        {
            index = [];
            foreach (var definition in document.Templates)
                if (!index.TryAdd(definition.Id, definition)) throw new InvalidDataException("Duplicate template definition ID.");
            templateDefinitions.Add(documentIndex, index);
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
        var result = new ResourceCatalog(GetResourcePaths(documentIndex), LoadResourceDocument, ReadPart);
        documentResources.Add(documentIndex, result);
        return result;
    }

    private ResourceDocument LoadResourceDocument(string path)
    {
        EnsureOpen();
        if (resourceDocuments.TryGetValue(path, out var cached)) return cached;
        var document = ResourceDocument.Parse(ReadXmlPart(path));
        resourceDocuments.Add(path, document);
        return document;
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
        var paths = page.ResourcePaths.Select(p => PackagePath.Resolve(PackagePath.Directory(path), p));
        var result = new ResourceCatalog(paths, LoadResourceDocument, ReadPart, basis);
        pageResources.Add((documentIndex, path), result);
        return result;
    }

    /// <summary>Orders whole template/host pages, then each page's layers; never recursively expands template-of-template nodes.</summary>
    public IReadOnlyList<SceneLayer> GetDrawingSequence(int pageNumber, int documentIndex = 0)
    {
        var hostPath = GetPagePath(pageNumber, documentIndex);
        var host = LoadPage(hostPath);
        if (host.Templates.Count >= 4096) throw new InvalidDataException("Drawing scene source limit exceeded.");
        var sources = new List<(string Path, bool IsTemplate, LayerType Order)>();
        long layerCount = 0, objectCount = 0;
        void AddSource(string path, bool template, LayerType order)
        {
            if (sources.Count >= 4096) throw new InvalidDataException("Drawing scene source limit exceeded.");
            var page = LoadPage(path);
            layerCount += page.Layers.Count; objectCount += page.Objects.Count;
            if (layerCount > 4096 || objectCount > 100000) throw new InvalidDataException("Expanded drawing scene layer/object limit exceeded.");
            sources.Add((path, template, order));
        }
        // Count every reference occurrence before creating any expanded SceneLayer array.
        foreach (var reference in host.Templates) AddSource(GetTemplatePath(reference.Id, documentIndex), true, reference.Order ?? LayerType.Body);
        AddSource(hostPath, false, LayerType.Body);
        var result=sources.OrderBy(s => s.Order).SelectMany(source => LoadPage(source.Path).Layers.OrderBy(l => l.Type)
            .Select(layer => new SceneLayer(source.Path, source.IsTemplate, layer, ResourcesForPage(source.Path, documentIndex), GetDocument(documentIndex).DefaultColorSpace))).ToList();
        var pageId=GetDocument(documentIndex).Pages[pageNumber-1].Id;
        foreach(var page in GetAnnotations(documentIndex).Where(p=>p.PageId==pageId))
            foreach(var annotation in page.Annotations.Where(a=>a.Rectangle.Visible))
            {
                if(++layerCount>4096||++objectCount>100000)throw new InvalidDataException("Expanded annotation scene limit exceeded.");
                result.Add(new(page.PartPath,false,new(annotation.Id,LayerType.Foreground,null,Array.AsReadOnly(new[]{annotation.DrawingObject})),GetResources(documentIndex),GetDocument(documentIndex).DefaultColorSpace,true));
            }
        return result.AsReadOnly();
    }

    public IReadOnlyList<string> GetPageTextWithTemplates(int pageNumber, int documentIndex = 0) => Array.AsReadOnly(
        GetDrawingSequence(pageNumber, documentIndex).SelectMany(l => l.Layer.Objects).Select(o => o.ToXml())
            .Where(e => e.Name == OfdXml.Namespace + "TextObject").SelectMany(e => e.Elements(OfdXml.Namespace + "TextCode")).Select(e => e.Value).ToArray());

    /// <summary>Returns literal TextCode strings in XML order; does not reconstruct visual reading order or template text.</summary>
    public IReadOnlyList<string> GetPageText(int pageNumber, int documentIndex = 0) =>
        Array.AsReadOnly(GetPage(pageNumber, documentIndex).TextObjects.SelectMany(t => t.Codes).Select(c => c.Text).ToArray());

    public IReadOnlyList<string> ExtractText(int documentIndex = 0)
    {
        var text = new List<string>();
        var count = GetPageCount(documentIndex);
        for (var page = 1; page <= count; page++) text.AddRange(GetPageText(page, documentIndex));
        return text.AsReadOnly();
    }

    public IReadOnlyList<string> GetResourcePaths(int documentIndex = 0)
    {
        var directory = PackagePath.Directory(GetDocumentPath(documentIndex));
        var doc = GetDocument(documentIndex);
        return Array.AsReadOnly(doc.PublicResources.Concat(doc.DocumentResources).Select(p => PackagePath.Resolve(directory, p)).ToArray());
    }

    public SfntFont GetFontMetrics(OfdId id, int documentIndex = 0) => LoadFont(GetResources(documentIndex), id);
    public SfntFont GetPageFontMetrics(int pageNumber, OfdId id, int documentIndex = 0) => LoadFont(GetPageResources(pageNumber, documentIndex), id);
    private SfntFont LoadFont(ResourceCatalog catalog, OfdId id)
    {
        EnsureOpen();
        _ = catalog.GetFont(id);
        var path = catalog.Get(id).DataPath ?? throw new InvalidOperationException("Font is referenced by name and has no embedded metrics.");
        if (fonts.TryGetValue(path, out var cached)) return cached;
        var font = SfntFont.Load(catalog.ReadFontData(id));
        fonts.Add(path, font);
        return font;
    }

    public XDocument ReadXmlPart(string location) { EnsureOpen(); return parsing.NormalizeNamespaces(package.ReadXml(location)); }
    public byte[] ReadPart(string location) { EnsureOpen(); return package.ReadPart(location); }
    public byte[] ReadPart(string location,long maxBytes) { EnsureOpen(); return package.ReadPart(location,maxBytes); }
    public IReadOnlyList<string> Parts { get { EnsureOpen(); return package.Parts; } }
    private void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        package.Dispose();
    }
}
