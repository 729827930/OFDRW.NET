using System.Text;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Writer;

/// <summary>Foundational fixed-coordinate OFD generation. No font measurement, shaping or automatic layout.</summary>
public sealed class FixedDocumentBuilder
{
    private readonly List<FixedPageBuilder> pages = [];
    private readonly List<FontResource> fonts = [];
    private uint lastId;
    public DocumentInfo Info { get; }
    public Box DefaultPageBox { get; }

    public FixedDocumentBuilder(DocumentInfo? info = null, Box? defaultPageBox = null)
    {
        Info = info ?? new DocumentInfo(Guid.NewGuid().ToString("N"), Creator: "OFDRW.NET", CreatorVersion: "0.1.0");
        DefaultPageBox = defaultPageBox ?? Box.A4;
        ValidateBox(DefaultPageBox);
    }

    internal OfdId NextId() => new(checked(++lastId));

    /// <summary>References an installed viewer font. No font data is copied or embedded.</summary>
    public OfdId AddFont(string fontName, string? familyName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontName);
        var id = NextId();
        fonts.Add(new FontResource(id, fontName, familyName));
        return id;
    }

    public FixedPageBuilder AddPage(Box? physicalBox = null)
    {
        if (physicalBox is { } box) ValidateBox(box);
        var page = new FixedPageBuilder(this, NextId(), NextId(), physicalBox);
        pages.Add(page);
        return page;
    }

    internal bool HasFont(OfdId id) => fonts.Any(f => f.Id == id);
    internal static void ValidateBox(Box box) => _ = new Box(box.X, box.Y, box.Width, box.Height);

    public OfdPackageBuilder BuildPackage()
    {
        if (pages.Count == 0) throw new InvalidOperationException("Add at least one page before generating an OFD.");
        var document = new OfdDocument(lastId, DefaultPageBox,
            pages.Select((p, index) => new PageReference(p.Id, $"Pages/Page_{index}/Content.xml")),
            fonts.Count == 0 ? [] : ["PublicRes.xml"]);
        var package = new OfdPackageBuilder()
            .AddXml("OFD.xml", new OfdRoot([new DocumentBody(Info, "Doc_0/Document.xml")]).ToXml())
            .AddXml("Doc_0/Document.xml", document.ToXml());
        if (fonts.Count > 0) package.AddXml("Doc_0/PublicRes.xml", OfdResources.CreateFonts(fonts));
        for (var i = 0; i < pages.Count; i++) package.AddXml($"Doc_0/Pages/Page_{i}/Content.xml", pages[i].Build().ToXml());
        return package;
    }

    public void Write(Stream output, bool leaveOpen = true) => BuildPackage().Write(output, leaveOpen);
    public void Write(string path, bool overwrite = false) => BuildPackage().Write(path, overwrite);
}

public sealed class FixedPageBuilder
{
    private readonly FixedDocumentBuilder document;
    private readonly OfdId layerId;
    private readonly Box? physicalBox;
    private readonly List<TextObject> texts = [];
    public OfdId Id { get; }

    internal FixedPageBuilder(FixedDocumentBuilder document, OfdId id, OfdId layerId, Box? physicalBox) =>
        (this.document, Id, this.layerId, this.physicalBox) = (document, id, layerId, physicalBox);

    /// <summary>All positions, font sizes and caller-supplied advances are in millimetres.</summary>
    public FixedPageBuilder AddText(string text, Box boundary, OfdId font, double size, double x = 0, double? y = null,
        IReadOnlyList<double>? advances = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        FixedDocumentBuilder.ValidateBox(boundary);
        if (!document.HasFont(font)) throw new ArgumentException("The font must belong to this document.", nameof(font));
        if (!double.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (!double.IsFinite(x) || !double.IsFinite(y ?? size)) throw new ArgumentOutOfRangeException(nameof(x));
        var scalarCount = text.EnumerateRunes().Count();
        if (advances is not null && advances.Count != Math.Max(0, scalarCount - 1))
            throw new ArgumentException("Supply one advance between each pair of Unicode scalar values.", nameof(advances));
        var delta = advances is null || advances.Count == 0 ? null : string.Join(' ', advances.Select(OfdXml.Number));
        texts.Add(new TextObject(document.NextId(), boundary, font, size,
            Array.AsReadOnly(new[] { new TextCode(text, x, y ?? size, delta) })));
        return this;
    }

    internal OfdPage Build() => OfdPage.Create(layerId, texts, physicalBox);
}
