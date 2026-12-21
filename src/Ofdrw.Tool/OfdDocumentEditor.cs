using System.Globalization;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

namespace Ofdrw.Tool;

/// <summary>Options for stamping a text watermark across pages of an existing unsigned OFD document.</summary>
public sealed record OfdWatermarkOptions(
    string Text,
    byte[] EmbeddedFontBytes,
    string FontName = "watermark",
    double FontSizeMm = 14,
    RgbColor? Color = null,
    byte Alpha = 64,
    double RotationDegrees = -35,
    bool Tiled = false,
    double TileStepXMm = 70,
    double TileStepYMm = 60,
    IReadOnlyList<int>? PageNumbers = null,
    int DocumentIndex = 0);

/// <summary>Existing-OFD editing helpers mirroring Java <c>OFDDoc(reader, out)</c> watermark and overlay workflows.</summary>
public static class OfdDocumentEditor
{
    /// <summary>Stamps a centered or tiled rotated text watermark onto selected pages of an existing unsigned OFD.</summary>
    public static byte[] AddWatermark(byte[] sourceOfdBytes, OfdWatermarkOptions options)
    {
        ArgumentNullException.ThrowIfNull(sourceOfdBytes);
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrEmpty(options.Text)) throw new ArgumentException("Watermark text is required.", nameof(options));
        if (options.EmbeddedFontBytes is null || options.EmbeddedFontBytes.Length == 0)
            throw new ArgumentException("Embedded font bytes are required.", nameof(options));
        if (!double.IsFinite(options.FontSizeMm) || options.FontSizeMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "FontSizeMm must be positive.");

        var color = options.Color ?? new RgbColor(128, 128, 128);
        return OverlayPages(
            sourceOfdBytes,
            (_, box, page) =>
            {
                var metrics = SfntFont.Load(options.EmbeddedFontBytes);
                var fontId = page.RegisterEmbeddedFont(options.FontName, options.EmbeddedFontBytes, options.FontName);
                var textW = Math.Max(options.FontSizeMm, metrics.Measure(options.Text, options.FontSizeMm).Glyphs.Sum(g => g.Advance));
                var rad = options.RotationDegrees * Math.PI / 180.0;
                var cos = Math.Cos(rad);
                var sin = Math.Sin(rad);
                var pts = new List<(double Cx, double Cy)>();
                if (options.Tiled)
                {
                    var stepX = Math.Max(20, options.TileStepXMm);
                    var stepY = Math.Max(20, options.TileStepYMm);
                    for (var y = stepY * 0.5; y < box.Height; y += stepY)
                        for (var x = stepX * 0.5; x < box.Width; x += stepX)
                            pts.Add((x, y));
                    if (pts.Count == 0) pts.Add((box.Width * 0.5, box.Height * 0.5));
                }
                else
                {
                    pts.Add((box.Width * 0.5, box.Height * 0.5));
                }

                foreach (var (cx, cy) in pts)
                {
                    var lx = -textW * 0.5;
                    var ly = -options.FontSizeMm * 0.5;
                    var ctm = new AffineMatrix(cos, sin, -sin, cos, cx + lx * cos - ly * sin, cy + lx * sin + ly * cos);
                    var style = new GraphicStyle(Transform: ctm, Alpha: options.Alpha, FillColor: new OfdColor([color.Red, color.Green, color.Blue]));
                    page.AddText(options.Text, new Box(0, 0, box.Width, box.Height), fontId, options.FontSizeMm, x: 0, y: options.FontSizeMm, style: style);
                }
            },
            options.PageNumbers,
            options.DocumentIndex);
    }

    /// <summary>Overlays custom text/vector/image content onto selected pages of an existing unsigned OFD.</summary>
    public static byte[] OverlayPages(
        byte[] sourceOfdBytes,
        Action<int, Box, FixedPageBuilder> drawOverlay,
        IReadOnlyList<int>? pageNumbers = null,
        int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(sourceOfdBytes);
        ArgumentNullException.ThrowIfNull(drawOverlay);

        using var reader = OfdReader.Open(new MemoryStream(sourceOfdBytes, writable: false));
        var ofdDoc = reader.ReadXmlPart("OFD.xml");
        var root = ofdDoc.Root ?? throw new InvalidDataException("Missing OFD.xml root.");
        var bodies = root.Elements(OfdXml.Namespace + "DocBody").ToArray();
        if (bodies.Any(b => b.Element(OfdXml.Namespace + "Signatures") != null))
            throw new NotSupportedException("Cannot modify a signed OFD package.");
        if (documentIndex < 0 || documentIndex >= bodies.Length)
            throw new ArgumentOutOfRangeException(nameof(documentIndex));

        var docPath = reader.GetDocumentPath(documentIndex);
        var docDir = PackagePath.Directory(docPath);
        var docXml = reader.ReadXmlPart(docPath);
        var docRoot = docXml.Root ?? throw new InvalidDataException("Missing Document.xml root.");
        var commonData = docRoot.Element(OfdXml.Namespace + "CommonData")
            ?? throw new InvalidDataException("Document.xml missing CommonData.");
        var maxIdEl = commonData.Element(OfdXml.Namespace + "MaxUnitID");
        var maxUnitId = maxIdEl is not null && uint.TryParse(maxIdEl.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var mu) ? mu : 1u;

        var pageCount = reader.GetPageCount(documentIndex);
        var targets = pageNumbers is { Count: > 0 }
            ? pageNumbers.Distinct().ToArray()
            : Enumerable.Range(1, pageCount).ToArray();

        // Build overlay content into a temporary FixedDocumentBuilder so resources and IDs are valid.
        var overlayBuilder = new FixedDocumentBuilder(new DocumentInfo("overlay-tmp"), reader.GetPageBox(1, documentIndex));
        var overlayPageMap = new Dictionary<int, int>();
        foreach (var pn in targets)
        {
            if (pn < 1 || pn > pageCount) throw new ArgumentOutOfRangeException(nameof(pageNumbers));
            var box = reader.GetPageBox(pn, documentIndex);
            var ovPage = overlayBuilder.AddPage(box);
            drawOverlay(pn, box, ovPage);
            overlayPageMap[pn] = overlayPageMap.Count;
        }

        using var ovMs = new MemoryStream();
        overlayBuilder.Write(ovMs);
        using var ovReader = OfdReader.Open(new MemoryStream(ovMs.ToArray(), writable: false));

        // Copy overlay resources with ID offset = maxUnitId into target document.
        var idOffset = maxUnitId + 10;
        var extraBins = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var extraFontEls = new List<XElement>();
        var extraMediaEls = new List<XElement>();

        string RemapId(string raw)
            => uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? (v + idOffset).ToString(CultureInfo.InvariantCulture) : raw;

        void CollectRes(string resPart, List<XElement> targetList, string groupName, string itemName, string fileTag)
        {
            if (!ovReader.Parts.Contains(resPart)) return;
            var rx = ovReader.ReadXmlPart(resPart).Root!;
            var baseLoc = (string?)rx.Attribute("BaseLoc") ?? "Res";
            var resDir = PackagePath.Directory(resPart);
            foreach (var grp in rx.Elements(OfdXml.Namespace + groupName))
            {
                foreach (var item in grp.Elements(OfdXml.Namespace + itemName))
                {
                    var clone = new XElement(item);
                    if (clone.Attribute("ID") is { } ia) ia.Value = RemapId(ia.Value);
                    var fEl = clone.Element(OfdXml.Namespace + fileTag);
                    if (fEl is not null && !string.IsNullOrWhiteSpace(fEl.Value))
                    {
                        var srcBinPath = PackagePath.Resolve(PackagePath.Resolve(resDir, baseLoc), fEl.Value);
                        var newFileName = $"ov-{idOffset}-{Path.GetFileName(srcBinPath)}";
                        var dstBinPath = string.IsNullOrEmpty(docDir) ? $"Res/{newFileName}" : $"{docDir}/Res/{newFileName}";
                        extraBins[dstBinPath] = ovReader.ReadPart(srcBinPath);
                        fEl.Value = newFileName;
                    }
                    targetList.Add(clone);
                }
            }
        }

        CollectRes("Doc_0/PublicRes.xml", extraFontEls, "Fonts", "Font", "FontFile");
        CollectRes("Doc_0/DocumentRes.xml", extraMediaEls, "MultiMedias", "MultiMedia", "MediaFile");

        var modifiedParts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        string EnsureResXml(string resRelName, string groupName, List<XElement> additions)
        {
            if (additions.Count == 0) return "";
            var existingPtr = commonData.Elements(OfdXml.Namespace + (groupName == "Fonts" ? "PublicRes" : "DocumentRes")).FirstOrDefault();
            var resPath = existingPtr is not null
                ? PackagePath.Resolve(docDir, existingPtr.Value)
                : (string.IsNullOrEmpty(docDir) ? resRelName : $"{docDir}/{resRelName}");
            XDocument resDoc;
            if (reader.Parts.Contains(resPath))
                resDoc = reader.ReadXmlPart(resPath);
            else
            {
                resDoc = OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", "Res")));
                commonData.Add(OfdXml.Element(groupName == "Fonts" ? "PublicRes" : "DocumentRes", resRelName));
            }
            var group = resDoc.Root!.Element(OfdXml.Namespace + groupName);
            if (group is null) { group = OfdXml.Element(groupName); resDoc.Root!.Add(group); }
            foreach (var add in additions) group.Add(add);
            modifiedParts[resPath] = OfdXml.Serialize(resDoc);
            return resPath;
        }
        EnsureResXml("PublicRes.xml", "Fonts", extraFontEls);
        EnsureResXml("DocumentRes.xml", "MultiMedias", extraMediaEls);

        uint highestId = maxUnitId;
        void Bump(string raw) { if (uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v > highestId) highestId = v; }

        foreach (var (pn, ovIdx) in overlayPageMap)
        {
            var targetPagePath = reader.GetPagePath(pn, documentIndex);
            var targetPageDoc = reader.ReadXmlPart(targetPagePath);
            var contentEl = targetPageDoc.Root!.Element(OfdXml.Namespace + "Content")
                ?? throw new InvalidDataException($"Page {pn} missing Content element.");
            var ovPageDoc = ovReader.ReadXmlPart(ovReader.GetPagePath(ovIdx + 1, 0));
            var ovLayer = ovPageDoc.Root!.Element(OfdXml.Namespace + "Content")?.Element(OfdXml.Namespace + "Layer");
            if (ovLayer is not null)
            {
                var newLayer = new XElement(ovLayer);
                foreach (var el in newLayer.DescendantsAndSelf())
                {
                    if (el.Attribute("ID") is { } a) { a.Value = RemapId(a.Value); Bump(a.Value); }
                    if (el.Attribute("Font") is { } fa) fa.Value = RemapId(fa.Value);
                    if (el.Attribute("ResourceID") is { } ra) ra.Value = RemapId(ra.Value);
                }
                contentEl.Add(newLayer);
                modifiedParts[targetPagePath] = OfdXml.Serialize(targetPageDoc);
            }
        }

        foreach (var el in extraFontEls.Concat(extraMediaEls))
            if (el.Attribute("ID") is { } a) Bump(a.Value);

        if (maxIdEl is not null) maxIdEl.Value = highestId.ToString(CultureInfo.InvariantCulture);
        else commonData.AddFirst(OfdXml.Element("MaxUnitID", highestId.ToString(CultureInfo.InvariantCulture)));
        modifiedParts[docPath] = OfdXml.Serialize(docXml);

        var builder = new OfdPackageBuilder();
        foreach (var part in reader.Parts)
            builder.AddPart(part, modifiedParts.TryGetValue(part, out var upd) ? upd : reader.ReadPart(part));
        foreach (var (part, bytes) in extraBins)
            builder.AddPart(part, bytes);

        using var outMs = new MemoryStream();
        builder.Write(outMs);
        return outMs.ToArray();
    }
}
