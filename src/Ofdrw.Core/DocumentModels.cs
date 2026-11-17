using System.Globalization;
using System.Xml.Linq;

namespace Ofdrw.Core;

public sealed partial record DocumentInfo(string DocId, string? Title = null, string? Author = null,
    string? Creator = null, string? CreatorVersion = null, DateOnly? CreationDate = null, string? OriginalCreationDate = null,
    DateOnly? ModificationDate = null, string? OriginalModificationDate = null)
{
    internal XElement ToElement()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(DocId);
        DocumentMetadata.ValidateExtended(this);
        return OfdXml.Element("DocInfo", OfdXml.Element("DocID", DocId),
            Title is null ? null : OfdXml.Element("Title", Title),
            Author is null ? null : OfdXml.Element("Author", Author),
            Subject is null ? null : OfdXml.Element("Subject", Subject),
            Abstract is null ? null : OfdXml.Element("Abstract", Abstract),
            CreationDate is null ? null : OfdXml.Element("CreationDate", CreationDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ModificationDate is null ? null : OfdXml.Element("ModDate", ModificationDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            DocUsage is null ? null : OfdXml.Element("DocUsage",DocUsage),
            Keywords is null ? null : OfdXml.Element("Keywords", Keywords.Select(s => OfdXml.Element("Keyword", s))),
            Creator is null ? null : OfdXml.Element("Creator", Creator),
            CreatorVersion is null ? null : OfdXml.Element("CreatorVersion", CreatorVersion),
            CustomData is null ? null : OfdXml.Element("CustomDatas", CustomData.Select(d => OfdXml.Element("CustomData",new XAttribute("Name",d.Name),d.Value))));
    }

    internal static DocumentInfo Parse(XElement e, OfdParsingOptions options)
    {
        var raw = e.Element(OfdXml.Namespace + "CreationDate")?.Value.Trim();
        var date = raw is null ? (DateOnly?)null : options.ParseDate(raw);
        var rawModified=e.Element(OfdXml.Namespace+"ModDate")?.Value.Trim();
        var modified=rawModified is null?(DateOnly?)null:options.ParseDate(rawModified);
        var result = new DocumentInfo(e.RequiredText("DocID"),
        (string?)e.Element(OfdXml.Namespace + "Title"), (string?)e.Element(OfdXml.Namespace + "Author"),
        (string?)e.Element(OfdXml.Namespace + "Creator"), (string?)e.Element(OfdXml.Namespace + "CreatorVersion"),
        date, date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == raw ? null : raw,
        modified,modified?.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)==rawModified?null:rawModified);
        return DocumentMetadata.ParseExtended(e,result);
    }
}

public sealed record OfdDocumentVersion(string Id, int Index, string BaseLocation, bool? Current = null);

public sealed record DocumentBody(DocumentInfo Info, string DocumentRoot, string? Signatures = null, IReadOnlyList<OfdDocumentVersion>? Versions = null);

/// <summary>OFD.xml document entries; version/doc type are read from the document, not hard-coded on read.</summary>
public sealed class OfdRoot
{
    public const int MaxVersionsPerDocument = 256;
    public string Version { get; }
    public string DocType { get; }
    public IReadOnlyList<DocumentBody> Documents { get; }

    public OfdRoot(IEnumerable<DocumentBody> documents, string version = "1.2", string docType = "OFD")
    {
        Version = ValidateVersion(version);
        DocType = ValidateDocType(docType);
        Documents = Array.AsReadOnly(documents.ToArray());
        if (Documents.Count == 0) throw new InvalidDataException("OFD requires a DocBody.");
        foreach (var document in Documents)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(document.DocumentRoot);
            if (document.Versions is { } versions)
                ValidateVersionsList(versions);
        }
    }

    private static void ValidateVersionsList(IReadOnlyList<OfdDocumentVersion> versions)
    {
        if (versions.Count > MaxVersionsPerDocument)
            throw new InvalidDataException($"OFD DocBody/Versions count exceeds limit ({MaxVersionsPerDocument}).");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var indices = new HashSet<int>();
        foreach (var v in versions)
        {
            ArgumentNullException.ThrowIfNull(v);
            ArgumentException.ThrowIfNullOrWhiteSpace(v.Id);
            if (v.Id.Length > 256) throw new ArgumentException("Version ID exceeds 256 characters.", nameof(versions));
            if (v.Index < 0) throw new ArgumentOutOfRangeException(nameof(versions), "Version Index must be non-negative.");
            ArgumentException.ThrowIfNullOrWhiteSpace(v.BaseLocation);
            ValidateVersionBaseLoc(v.BaseLocation);
            if (!ids.Add(v.Id)) throw new InvalidDataException($"Duplicate Version ID '{v.Id}'.");
            if (!indices.Add(v.Index)) throw new InvalidDataException($"Duplicate Version Index {v.Index}.");
        }
    }

    private static void ValidateVersionBaseLoc(string path)
    {
        if (path.Length > 1024 || path.Contains('\\') || path.Contains("://", StringComparison.Ordinal) || path.IndexOf('\0') >= 0)
            throw new InvalidDataException($"Invalid Version BaseLoc '{path}'.");
        foreach (var seg in path.TrimStart('/').Split('/'))
            if (seg is "" or "." or "..") throw new InvalidDataException($"Unsafe path segment in Version BaseLoc '{path}'.");
    }

    private static string ValidateVersion(string? version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        if(version.Length is <1 or >16||version[0]=='.'||version[^1]=='.'||version.Contains("..",StringComparison.Ordinal)||version.Any(c=>c!='.'&&(c<'0'||c>'9')))
            throw new ArgumentException("OFD Version must be1..16 ASCII digits and dots with no empty segments.",nameof(version));
        return version;
    }

    private static string ValidateDocType(string? docType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(docType);
        if(docType.Length is <1 or >32||docType.Any(c=>c is < ' ' or > '~'))throw new ArgumentException("OFD DocType must be1..32 printable ASCII characters.",nameof(docType));
        return docType;
    }

    public XDocument ToXml() => OfdXml.Document(OfdXml.Element("OFD",
        new XAttribute("Version", Version), new XAttribute("DocType", DocType),
        Documents.Select(d => OfdXml.Element("DocBody",
            d.Info.ToElement(),
            OfdXml.Element("DocRoot", d.DocumentRoot),
            d.Versions is { Count: > 0 } ? OfdXml.Element("Versions", d.Versions.Select(v =>
            {
                var el = OfdXml.Element("Version",
                    new XAttribute("ID", v.Id),
                    new XAttribute("Index", v.Index.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("BaseLoc", v.BaseLocation));
                if (v.Current is { } cur) el.SetAttributeValue("Current", cur ? "true" : "false");
                return el;
            })) : null,
            d.Signatures is null ? null : OfdXml.Element("Signatures", d.Signatures)))));

    public static OfdRoot Parse(XDocument xml, OfdParsingOptions? options = null)
    {
        options ??= new();
        var e = OfdXml.RequireRoot(options.NormalizeNamespaces(xml), "OFD");
        return new OfdRoot(e.Elements(OfdXml.Namespace + "DocBody").Select(d => new DocumentBody(
            DocumentInfo.Parse(d.RequireElement("DocInfo"), options), d.RequiredText("DocRoot"),
            (string?)d.Element(OfdXml.Namespace + "Signatures"),
            ParseVersions(d))), e.RequireAttribute("Version"), e.RequireAttribute("DocType"));
    }

    private static IReadOnlyList<OfdDocumentVersion>? ParseVersions(XElement docBody)
    {
        var containers = docBody.Elements(OfdXml.Namespace + "Versions").Take(2).ToArray();
        if (containers.Length == 0) return null;
        if (containers.Length > 1) throw new InvalidDataException("DocBody contains multiple Versions elements.");
        var container = containers[0];
        if (container.Attributes().Any(a => !a.IsNamespaceDeclaration)
            || container.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
            throw new InvalidDataException("Unexpected attributes or text in DocBody/Versions.");
        var items = new List<OfdDocumentVersion>();
        foreach (var child in container.Elements())
        {
            if (child.Name != OfdXml.Namespace + "Version")
                throw new InvalidDataException($"Unexpected element '{child.Name.LocalName}' inside DocBody/Versions.");
            if (items.Count >= MaxVersionsPerDocument)
                throw new InvalidDataException($"OFD DocBody/Versions count exceeds limit ({MaxVersionsPerDocument}).");
            if (child.HasElements || child.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
                throw new InvalidDataException("DocBody/Versions/Version cannot contain child elements or text.");
            foreach (var attr in child.Attributes())
                if (!attr.IsNamespaceDeclaration && attr.Name.LocalName is not ("ID" or "Index" or "BaseLoc" or "Current"))
                    throw new InvalidDataException($"Unexpected attribute '{attr.Name.LocalName}' on DocBody/Versions/Version.");
            var id = child.RequireAttribute("ID");
            var idxRaw = child.RequireAttribute("Index");
            if (!int.TryParse(idxRaw, NumberStyles.None, CultureInfo.InvariantCulture, out var idx))
                throw new InvalidDataException($"Invalid Version Index '{idxRaw}'.");
            var baseLoc = child.RequireAttribute("BaseLoc");
            bool? cur = null;
            if (child.Attribute("Current") is { } curAttr)
            {
                cur = curAttr.Value.Trim() switch
                {
                    "true" or "1" => true,
                    "false" or "0" => false,
                    _ => throw new InvalidDataException($"Invalid Version Current boolean '{curAttr.Value}'.")
                };
            }
            items.Add(new OfdDocumentVersion(id, idx, baseLoc, cur));
        }
        if (items.Count == 0) throw new InvalidDataException("DocBody/Versions must contain at least one Version element.");
        ValidateVersionsList(items);
        return Array.AsReadOnly(items.ToArray());
    }
}

public sealed record PageReference(OfdId Id, string BaseLocation);

/// <summary>Document.xml foundation: common data, resources and ordered page tree.</summary>
public sealed class OfdDocument
{
    public uint MaxUnitId { get; }
    public Box? DefaultPageBox { get; }
    public PageArea? DefaultArea { get; }
    public IReadOnlyList<TemplateDefinition> Templates { get; }
    public OfdId? DefaultColorSpace { get; }
    public IReadOnlyList<PageReference> Pages { get; }
    public IReadOnlyList<string> PublicResources { get; }
    public IReadOnlyList<string> DocumentResources { get; }
    public string? Annotations { get; }
    public string? Attachments { get; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomTags { get; init; }
    public OfdNavigation Navigation { get; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OfdPermissions? Permissions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OfdViewPreferences? ViewPreferences { get; init; }
    public OfdExtensions? Extensions { get; }

    public OfdDocument(uint maxUnitId, Box? defaultPageBox, IEnumerable<PageReference> pages,
        IEnumerable<string>? publicResources = null, IEnumerable<string>? documentResources = null,
        IEnumerable<TemplateDefinition>? templates = null, PageArea? defaultArea = null, OfdId? defaultColorSpace = null,
        string? annotations = null, string? attachments = null, OfdNavigation? navigation = null, OfdExtensions? extensions = null)
    {
        MaxUnitId = maxUnitId;
        Annotations = annotations;
        Attachments = attachments;
        Extensions = extensions;
        Navigation = navigation??OfdNavigation.Empty;
        defaultColorSpace?.Validate(); DefaultColorSpace = defaultColorSpace;
        DefaultArea = defaultArea ?? (defaultPageBox is null ? null : new PageArea(defaultPageBox));
        DefaultArea?.Validate();
        DefaultPageBox = DefaultArea?.PhysicalBox;
        Templates = Array.AsReadOnly(templates?.ToArray() ?? []);
        foreach (var template in Templates)
        {
            template.Id.Validate(); ArgumentException.ThrowIfNullOrWhiteSpace(template.BaseLocation);
            if (!Enum.IsDefined(template.Order)) throw new ArgumentOutOfRangeException(nameof(templates));
        }
        if (Templates.Select(t => t.Id).Distinct().Count() != Templates.Count) throw new InvalidDataException("Duplicate template IDs.");
        Pages = Array.AsReadOnly(pages.ToArray());
        PublicResources = Array.AsReadOnly(publicResources?.ToArray() ?? []);
        DocumentResources = Array.AsReadOnly(documentResources?.ToArray() ?? []);
        DefaultPageBox?.Validate();
        foreach (var page in Pages)
        {
            page.Id.Validate();
            ArgumentException.ThrowIfNullOrWhiteSpace(page.BaseLocation);
        }
        if (Pages.Select(p => p.Id).Distinct().Count() != Pages.Count)
            throw new InvalidDataException("Duplicate page IDs.");
        var pageIds=Pages.Select(p=>p.Id).ToHashSet();foreach(var target in Navigation.Destinations())if(!pageIds.Contains(target.PageId))throw new InvalidDataException("Navigation target PageID is not a document page.");
    }

    public XDocument ToXml() => OfdXml.Document(OfdXml.Element("Document",
        OfdXml.Element("CommonData", OfdXml.Element("MaxUnitID", MaxUnitId),
            DefaultArea?.ToElement("PageArea"),
            DefaultColorSpace is null ? null : OfdXml.Element("DefaultCS", DefaultColorSpace),
            PublicResources.Select(p => OfdXml.Element("PublicRes", p)), DocumentResources.Select(p => OfdXml.Element("DocumentRes", p)),
            Templates.Select(t => OfdXml.Element("TemplatePage", new XAttribute("ID", t.Id), new XAttribute("BaseLoc", t.BaseLocation),
                new XAttribute("ZOrder", t.Order), t.Name is null ? null : new XAttribute("Name", t.Name)))),
        Permissions?.ToXml(), ViewPreferences?.ToXml(),
        OfdXml.Element("Pages", Pages.Select(p => OfdXml.Element("Page", new XAttribute("ID", p.Id), new XAttribute("BaseLoc", p.BaseLocation)))),
        Navigation.ToElements(),
        Annotations is null ? null : OfdXml.Element("Annotations", Annotations),
        Attachments is null ? null : OfdXml.Element("Attachments", Attachments),
        CustomTags is null ? null : OfdXml.Element("CustomTags", CustomTags), Extensions?.ToXml()));

    public static OfdDocument Parse(XDocument xml)
    {
        var root = OfdXml.RequireRoot(xml, "Document");
        var common = root.RequireElement("CommonData");
        var box = common.Element(OfdXml.Namespace + "PageArea")?.Element(OfdXml.Namespace + "PhysicalBox");
        return new OfdDocument(uint.Parse(common.RequiredText("MaxUnitID"), CultureInfo.InvariantCulture),
            box is null ? null : Box.Parse(box.Value),
            root.RequireElement("Pages").Elements(OfdXml.Namespace + "Page").Select(p => new PageReference(
                OfdId.Parse(p.RequireAttribute("ID")), p.RequireAttribute("BaseLoc"))),
            common.Elements(OfdXml.Namespace + "PublicRes").Select(e => e.Value.Trim()),
            common.Elements(OfdXml.Namespace + "DocumentRes").Select(e => e.Value.Trim()),
            common.Elements(OfdXml.Namespace + "TemplatePage").Select(e => new TemplateDefinition(OfdId.Parse(e.RequireAttribute("ID")),
                e.RequireAttribute("BaseLoc"), GraphicXml.ParseLayerType((string?)e.Attribute("ZOrder"), LayerType.Background), (string?)e.Attribute("Name"))),
            PageArea.Parse(common.Element(OfdXml.Namespace + "PageArea")),
            common.Element(OfdXml.Namespace + "DefaultCS") is { } cs ? OfdId.Parse(cs.Value.Trim()) : null,
            (string?)root.Element(OfdXml.Namespace + "Annotations"),
            (string?)root.Element(OfdXml.Namespace + "Attachments"),OfdNavigation.ParseDocument(xml),OfdExtensions.FromDocument(root)){Permissions=OfdPermissions.ParseDocument(root),ViewPreferences=OfdViewPreferences.ParseDocument(root),CustomTags=CustomTagPointer(root)};
    }
    private static string? CustomTagPointer(XElement root)
    {
        var pointers=root.Elements().Where(e=>e.Name.LocalName=="CustomTags").ToArray();if(pointers.Length>1)throw new InvalidDataException("Duplicate document CustomTags pointer.");if(pointers.Length==0)return null;if(pointers[0].Name!=OfdXml.Namespace+"CustomTags")throw new NotSupportedException("Foreign CustomTags pointer namespace.");
        var p=pointers[0];if(p.HasElements||p.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Unsupported document CustomTags pointer.");var value=p.Value.Trim(' ','\t','\r','\n');if(value.Length is <1 or >1024)throw new InvalidDataException("CustomTags pointer length outside limits.");return value;
    }
}
