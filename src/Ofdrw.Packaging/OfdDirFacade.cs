using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Packaging;

/// <summary>Typed virtual directory facade over <see cref="OfdPackage"/> mirroring Java <c>ofdrw-pkg</c>
/// (<c>OFDDir</c> / <c>DocDir</c> / <c>PageDir</c> / <c>SignsDir</c>).</summary>
public sealed class OfdDir
{
    private readonly OfdPackage package;

    public OfdDir(OfdPackage package)
    {
        this.package = package ?? throw new ArgumentNullException(nameof(package));
    }

    public static OfdDir Open(OfdPackage package) => new(package);

    public XDocument GetOfdXml() => package.ReadXml("OFD.xml");

    public int DocumentCount => OfdRoot.Parse(GetOfdXml()).Documents.Count;

    public DocDir GetDocDir(int index = 0)
    {
        var root = OfdRoot.Parse(GetOfdXml());
        if (index < 0 || index >= root.Documents.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var body = root.Documents[index];
        var docRootPath = PackagePath.Resolve("", body.DocumentRoot.TrimStart('/'));
        var dirPath = PackagePath.Directory(docRootPath);
        var signsPath = body.Signatures is null ? null : PackagePath.Resolve("", body.Signatures.TrimStart('/'));
        return new DocDir(package, dirPath, docRootPath, signsPath);
    }
}

public sealed class DocDir
{
    private readonly OfdPackage package;
    public string Path { get; }
    public string DocumentXmlPath { get; }
    private readonly string? signaturesXmlPath;

    internal DocDir(OfdPackage package, string path, string documentXmlPath, string? signaturesXmlPath)
    {
        this.package = package;
        Path = path;
        DocumentXmlPath = documentXmlPath;
        this.signaturesXmlPath = signaturesXmlPath;
    }

    public XDocument GetDocumentXml() => package.ReadXml(DocumentXmlPath);

    public XDocument? GetPublicResXml() => ReadOptionalDocRes("PublicRes");
    public XDocument? GetDocumentResXml() => ReadOptionalDocRes("DocumentRes");

    private XDocument? ReadOptionalDocRes(string elementName)
    {
        var common = GetDocumentXml().Root?.Element(OfdXml.Namespace + "CommonData");
        var loc = common?.Element(OfdXml.Namespace + elementName)?.Value;
        if (string.IsNullOrWhiteSpace(loc)) return null;
        return package.ReadXml(PackagePath.Resolve(Path, loc));
    }

    public IReadOnlyList<PageDir> GetPages()
    {
        var doc = OfdDocument.Parse(GetDocumentXml());
        var list = new List<PageDir>(doc.Pages.Count);
        for (var i = 0; i < doc.Pages.Count; i++)
        {
            var contentPath = PackagePath.Resolve(Path, doc.Pages[i].BaseLocation);
            list.Add(new PageDir(package, i + 1, PackagePath.Directory(contentPath), contentPath));
        }
        return list.AsReadOnly();
    }

    public SignsDir? GetSignsDir()
        => signaturesXmlPath is null ? null : new SignsDir(package, PackagePath.Directory(signaturesXmlPath), signaturesXmlPath);

    public byte[] GetPartBytes(string relativePath)
        => package.ReadPart(PackagePath.Resolve(Path, relativePath));
}

public sealed class PageDir
{
    private readonly OfdPackage package;
    public int PageNumber { get; }
    public string Path { get; }
    public string ContentPath { get; }

    internal PageDir(OfdPackage package, int pageNumber, string path, string contentPath)
    {
        this.package = package;
        PageNumber = pageNumber;
        Path = path;
        ContentPath = contentPath;
    }

    public XDocument GetContentXml() => package.ReadXml(ContentPath);
}

public sealed class SignsDir
{
    private readonly OfdPackage package;
    public string Path { get; }
    public string SignaturesXmlPath { get; }

    internal SignsDir(OfdPackage package, string path, string signaturesXmlPath)
    {
        this.package = package;
        Path = path;
        SignaturesXmlPath = signaturesXmlPath;
    }

    public XDocument GetSignaturesXml() => package.ReadXml(SignaturesXmlPath);

    public IReadOnlyList<string> ListPartPaths()
    {
        var prefix = string.IsNullOrEmpty(Path) ? "" : Path + "/";
        return package.Parts
            .Where(p => string.IsNullOrEmpty(prefix) || p.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
    }
}
