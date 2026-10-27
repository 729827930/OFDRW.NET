using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

/// <summary>Native .NET reader for document metadata, ordered pages, resource paths and literal TextCode content.</summary>
public sealed class OfdReader : IDisposable
{
    private readonly OfdPackage package;
    private readonly Dictionary<int, OfdDocument> documents = [];
    private bool disposed;
    public OfdRoot Root { get; }

    private OfdReader(OfdPackage package)
    {
        this.package = package;
        try { Root = OfdRoot.Parse(package.ReadXml("OFD.xml")); }
        catch { package.Dispose(); throw; }
    }

    public static OfdReader Open(string path, PackageLimits? limits = null) => new(OfdPackage.Open(path, limits));
    public static OfdReader Open(Stream stream, PackageLimits? limits = null, bool leaveOpen = true) => new(OfdPackage.Open(stream, limits, leaveOpen));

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
        var document = OfdDocument.Parse(package.ReadXml(path));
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

    public OfdPage GetPage(int pageNumber, int documentIndex = 0) => OfdPage.Parse(package.ReadXml(GetPagePath(pageNumber, documentIndex)));

    public Box GetPageBox(int pageNumber, int documentIndex = 0)
    {
        var page = GetPage(pageNumber, documentIndex);
        if (page.PhysicalBox is { } physical) return physical;
        if (page.HasTemplates) throw new NotSupportedException("Template page area inheritance has not been ported yet.");
        return GetDocument(documentIndex).DefaultPageBox ?? Box.A4;
    }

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

    public XDocument ReadXmlPart(string location) { EnsureOpen(); return package.ReadXml(location); }
    public byte[] ReadPart(string location) { EnsureOpen(); return package.ReadPart(location); }
    public IReadOnlyList<string> Parts { get { EnsureOpen(); return package.Parts; } }
    private void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        package.Dispose();
    }
}
