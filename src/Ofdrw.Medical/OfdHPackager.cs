using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

namespace Ofdrw.Medical;

/// <summary>
/// Packages, converts, reads, and updates GB/T 48666-2026 (OFD-H) electronic medical record documents.
/// </summary>
public static class OfdHPackager
{
    private static readonly XNamespace Ofd = OfdXml.Namespace;

    /// <summary>
    /// Converts a PDF byte array into a GB/T 48666-2026 (OFD-H) package with multi-font matching,
    /// weight/italic fidelity, required medical metadata, optional structured XML/JSON machine-readable data,
    /// attachments, ZIP linearization, and optional SM2/SES signing.
    /// </summary>
    public static byte[] ConvertPdfToOfdH(
        ReadOnlySpan<byte> pdfBytes,
        ReadOnlySpan<byte> fallbackFontBytes,
        OfdHPackageOptions options,
        Func<PdfFontReference, PdfResolvedFont?>? fontResolver = null,
        string? pdfPassword = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Metadata.Validate();
        var conv = PdfOfdConverter.Convert(pdfBytes, fallbackFontBytes, new PdfOfdConversionOptions(IncludeGraphics: true, IncludeImages: true)
        {
            AllowClipOperators = true,
            OmitUnusedFont = true,
            AutoSubsetFont = options.AutoSubsetFonts,
            FontResolver = fontResolver ?? PdfFontResolver.FromSystemFonts(),
            InputLimits = new PdfInputLimits
            {
                AllowXRefStreams = true,
                AllowCropBoxAndRotate = true,
                AllowStandardEncryption = true,
                AllowOffsetStartXRef = true,
                Password = pdfPassword
            }
        });
        using var ms = new MemoryStream();
        conv.Package.Write(ms);
        return PackageFromOfd(ms.ToArray(), options);
    }

    /// <summary>
    /// Creates a GB/T 48666-2026 §3.11 / §7.3.e double-layer scanned EMR OFD-H:
    /// each page places the scanned image on a <c>Background</c> layer and invisible OCR text
    /// (<c>Stroke="false" Fill="false"</c>) on the <c>Body</c> layer for selectable/searchable archiving.
    /// </summary>
    public static byte[] CreateDoubleLayerOfdH(
        IReadOnlyList<OfdHDoubleLayerPage> pages,
        ReadOnlySpan<byte> embeddedFontBytes,
        OfdHPackageOptions options)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(options);
        options.Metadata.Validate();
        if (pages.Count == 0) throw new ArgumentException("At least one page is required.", nameof(pages));

        var normalizedFont = embeddedFontBytes.Length >= 4
            && embeddedFontBytes[0] == (byte)'t' && embeddedFontBytes[1] == (byte)'t'
            && embeddedFontBytes[2] == (byte)'c' && embeddedFontBytes[3] == (byte)'f'
            ? SfntFontCollection.Load(embeddedFontBytes).ExtractFace(0, stripBitmapTables: true)
            : SfntFontCollection.StripOptionalBitmapTables(embeddedFontBytes);
        var sfnt = SfntFont.Load(normalizedFont);
        if (!sfnt.CanEmbedOutlines) throw new NotSupportedException("Embedded font does not allow outline embedding.");

        var docInfo = options.Metadata.ToDocumentInfo();
        var builder = new FixedDocumentBuilder(docInfo, new Box(0, 0, pages[0].WidthMm, pages[0].HeightMm))
        {
            DocType = "OFD-H",
            LinearizePackage = options.Linearize,
            AutoSubsetEmbeddedFonts = options.AutoSubsetFonts
        };
        var fontId = builder.AddEmbeddedFont("EMRFont", normalizedFont);

        var pageMetas = new List<(OfdId Id, string Path, XDocument Xml)>(pages.Count);
        for (var i = 0; i < pages.Count; i++)
        {
            var spec = pages[i];
            if (spec.WidthMm <= 0 || spec.HeightMm <= 0)
                throw new ArgumentOutOfRangeException(nameof(pages), "Page dimensions must be positive.");
            var imgBytes = spec.ScanImageBytes;
            var imgFmt = spec.ImageFormat.Trim().ToUpperInvariant();
            if (options.ConvertUnsupportedImagesToPng && imgFmt is "GIF")
            {
                var decoded = GifDecoder.Decode(imgBytes);
                imgBytes = PngEncoder.EncodeRgba(decoded.Width, decoded.Height, decoded.Rgba);
                imgFmt = "PNG";
            }
            var imgId = builder.AddEncodedImage(imgBytes, imgFmt);
            var placeholder = builder.AddPage(new Box(0, 0, spec.WidthMm, spec.HeightMm));
            pageMetas.Add((placeholder.Id, $"Pages/Page_{i}/Content.xml", BuildDoubleLayerPageXml(i, spec, imgId, fontId, sfnt)));
        }

        // Write base package via builder to obtain PublicRes/DocumentRes/Res/auto-subsetted font cleanly,
        // then replace each page Content.xml with explicit Background + Body layers.
        using var baseMs = new MemoryStream();
        builder.Write(baseMs);
        var parts = ReadAllParts(baseMs.ToArray());
        var maxUnitId = FindMaxUnitId(parts);
        for (var i = 0; i < pageMetas.Count; i++)
        {
            var pageXml = pageMetas[i].Xml;
            RenumberLayerIds(pageXml, ref maxUnitId);
            parts[$"Doc_0/{pageMetas[i].Path}"] = OfdXml.Serialize(pageXml);
        }
        if (parts.TryGetValue("Doc_0/Document.xml", out var docBytes))
        {
            var docXml = LoadXml(docBytes);
            var maxEl = docXml.Root?.Element(Ofd + "CommonData")?.Element(Ofd + "MaxUnitID");
            if (maxEl is not null)
            {
                maxEl.Value = maxUnitId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                parts["Doc_0/Document.xml"] = OfdXml.Serialize(docXml);
            }
        }
        return PackageFromOfd(WriteParts(parts, options.Linearize), options);
    }

    /// <summary>
    /// Normalizes and packages an existing unsigned, unencrypted single-document OFD into a
    /// GB/T 48666-2026 compliant OFD-H package.
    /// </summary>
    public static byte[] PackageFromOfd(byte[] sourceOfdBytes, OfdHPackageOptions options)
    {
        ArgumentNullException.ThrowIfNull(sourceOfdBytes);
        ArgumentNullException.ThrowIfNull(options);
        options.Metadata.Validate();

        var parts = ReadAllParts(sourceOfdBytes);
        if (parts.Keys.Any(k => k.Equals("Encryptions.xml", StringComparison.OrdinalIgnoreCase)
            || k.EndsWith("/Encryptions.xml", StringComparison.OrdinalIgnoreCase)))
        {
            throw new NotSupportedException("Encrypted OFD cannot be archived as OFD-H; decrypt first per GB/T 48666-2026 §8.b.");
        }
        if (parts.Keys.Any(k => k.Equals("Doc_0/Signs/Signatures.xml", StringComparison.OrdinalIgnoreCase)
            || k.EndsWith("/Signatures.xml", StringComparison.OrdinalIgnoreCase)))
        {
            throw new NotSupportedException("Signed OFD cannot be repackaged in place; remove signatures or package before signing per GB/T 48666-2026 §3.10.");
        }
        if (!parts.TryGetValue("OFD.xml", out var ofdBytes))
            throw new InvalidDataException("Missing OFD.xml.");

        var ofdXml = LoadXml(ofdBytes);
        var ofdRoot = ofdXml.Root ?? throw new InvalidDataException("OFD.xml has no root element.");
        var docBodies = ofdRoot.Elements(Ofd + "DocBody").ToArray();
        if (docBodies.Length != 1)
            throw new NotSupportedException("OFD-H requires exactly one DocBody (Doc_0) per GB/T 48666-2026 §6.1.2.");

        var existingRoot = OfdRoot.Parse(ofdXml);
        var docRootPath = PackagePath.Resolve("", docBodies[0].RequireElement("DocRoot").Value.Trim());
        if (!docRootPath.StartsWith("Doc_0/", StringComparison.Ordinal))
            throw new NotSupportedException("OFD-H requires DocRoot under Doc_0/ per GB/T 48666-2026 Table 1.");

        // 1. Update OFD.xml: DocType="OFD-H", Version 1.2, required medical metadata
        var docInfo = options.Metadata.ToDocumentInfo(existingRoot.Documents[0].Info.DocId);
        var effectiveVersion = existingRoot.Version.StartsWith("1.", StringComparison.Ordinal) ? existingRoot.Version : "1.2";
        var newRoot = new OfdRoot([new DocumentBody(docInfo, docRootPath, Signatures: null, Versions: existingRoot.Documents[0].Versions)], effectiveVersion, "OFD-H");
        parts["OFD.xml"] = OfdXml.Serialize(newRoot.ToXml());

        if (!parts.TryGetValue(docRootPath, out var docBytes))
            throw new InvalidDataException($"Missing document root part: {docRootPath}");
        var docXml = LoadXml(docBytes);
        var docEl = docXml.Root ?? throw new InvalidDataException("Document.xml has no root element.");

        // 2. Ensure Permissions do not prohibit metadata editing, annotation, export/combination, or signing (§7.3.g)
        var perms = docEl.Element(Ofd + "Permissions");
        if (perms is not null)
        {
            foreach (var tag in new[] { "Edit", "Annot", "Export", "Signature" })
            {
                var el = perms.Element(Ofd + tag);
                if (el is not null && string.Equals(el.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase))
                    el.Value = "true";
            }
        }

        // 3. Normalize resource placement (Fonts/ColorSpaces in PublicRes.xml, MultiMedias/VectorG/DrawParams in DocumentRes.xml)
        if (options.NormalizeResourcePlacement)
            NormalizeResources(parts, docEl);

        // 4. Convert unsupported image formats (e.g. GIF -> PNG) per §7.2.d
        if (options.ConvertUnsupportedImagesToPng)
            ConvertNonWhitelistImages(parts);

        // 5. Write machine-readable structured data (§7.3.c & §7.5)
        var attachEntries = new List<XElement>();
        LoadExistingAttachments(parts, docEl, attachEntries);
        var nextAttachNum = attachEntries.Count + 1;

        if (options.MachineReadable is { } mr)
        {
            var payload = mr.SerializeUtf8();
            if (mr.Format == OfdHMachineReadableFormat.Xml && mr.StoreAsCustomTag)
            {
                var safeTag = SanitizeFileToken(mr.TagTypeId, "EMR");
                var tagFileName = $"CustomTag_{safeTag}.xml";
                var tagPart = $"Doc_0/Tags/{tagFileName}";
                parts[tagPart] = payload;

                var existingTags = new List<OfdCustomTag>();
                var tagsPtr = docEl.Element(Ofd + "CustomTags");
                if (tagsPtr is not null)
                {
                    var oldTagsPath = PackagePath.Resolve("Doc_0", tagsPtr.Value.Trim());
                    if (parts.TryGetValue(oldTagsPath, out var oldTagsBytes))
                    {
                        var parsed = OfdCustomTags.Parse(LoadXml(oldTagsBytes));
                        existingTags.AddRange(parsed.Entries.Where(e => !string.Equals(e.FileLocation, tagFileName, StringComparison.Ordinal)));
                        if (oldTagsPath != "Doc_0/Tags/CustomTags.xml") parts.Remove(oldTagsPath);
                    }
                    tagsPtr.Value = "Tags/CustomTags.xml";
                }
                else
                {
                    docEl.Add(OfdXml.Element("CustomTags", "Tags/CustomTags.xml"));
                }
                existingTags.Add(new OfdCustomTag(safeTag, tagFileName, mr.NameSpace));
                parts["Doc_0/Tags/CustomTags.xml"] = OfdXml.Serialize(new OfdCustomTags(existingTags).ToXml());
            }
            else
            {
                var ext = mr.Format == OfdHMachineReadableFormat.Json ? "json" : "xml";
                var fmt = mr.Format == OfdHMachineReadableFormat.Json ? "JSON" : "XML";
                var fileName = $"Attach_{nextAttachNum++}.{ext}";
                parts[$"Doc_0/Attachs/{fileName}"] = payload;
                attachEntries.Add(BuildAttachmentElement($"mr-{nextAttachNum - 1}", $"MachineReadable.{ext}", fmt, fileName, "MachineReadable"));
            }
        }

        // 6. Write additional internal/external attachments (§7.4)
        if (options.Attachments is { Count: > 0 })
        {
            foreach (var att in options.Attachments)
            {
                ArgumentNullException.ThrowIfNull(att);
                if (string.IsNullOrWhiteSpace(att.Id) || string.IsNullOrWhiteSpace(att.Name))
                    throw new ArgumentException("Attachment Id and Name are required.");
                if (att.Content is not null)
                {
                    var ext = SanitizeFileToken(att.Format.ToLowerInvariant().TrimStart('.'), "bin");
                    var fileName = $"Attach_{nextAttachNum++}.{ext}";
                    parts[$"Doc_0/Attachs/{fileName}"] = att.Content;
                    attachEntries.Add(BuildAttachmentElement(att.Id, att.Name, att.Format.ToUpperInvariant(), fileName, att.Usage));
                }
                else if (!string.IsNullOrWhiteSpace(att.ExternalUri))
                {
                    attachEntries.Add(BuildAttachmentElement(att.Id, att.Name, att.Format.ToUpperInvariant(), att.ExternalUri.Trim(), att.Usage));
                }
                else
                {
                    throw new ArgumentException($"Attachment '{att.Name}' must specify Content or ExternalUri.");
                }
            }
        }

        if (attachEntries.Count > 0)
        {
            var attXml = OfdXml.Document(OfdXml.Element("Attachments", attachEntries));
            parts["Doc_0/Attachs/Attachments.xml"] = OfdXml.Serialize(attXml);
            var attPtr = docEl.Element(Ofd + "Attachments");
            if (attPtr is not null) attPtr.Value = "Attachs/Attachments.xml";
            else docEl.Add(OfdXml.Element("Attachments", "Attachs/Attachments.xml"));
        }

        parts[docRootPath] = OfdXml.Serialize(docXml);
        var unsignedBytes = WriteParts(parts, options.Linearize);

        // 7. Optional one-step GM SM2 / SES signing (§6.3 & §8), then re-linearize without touching any part content
        if (options.SignContainer is null) return unsignedBytes;
        using var pkg = OfdPackage.Open(new MemoryStream(unsignedBytes, writable: false));
        var signedResult = OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(options.SignContainer, SignatureDateTime: options.SignatureDateTime, StampAnnots: options.StampAnnots));
        if (!options.Linearize) return signedResult.PackageBytes;

        var signedParts = ReadAllParts(signedResult.PackageBytes);
        return WriteParts(signedParts, linearize: true);
    }

    /// <summary>
    /// Stores a historical revision or diff as an internal attachment under <c>Doc_0/Attachs/</c> per GB/T 48666-2026 §7.6.
    /// </summary>
    public static byte[] AppendHistoryAttachment(
        byte[] unsignedOfdHBytes,
        string versionLabel,
        byte[] previousVersionOrDiffBytes,
        string format = "XML")
    {
        ArgumentNullException.ThrowIfNull(unsignedOfdHBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(versionLabel);
        ArgumentNullException.ThrowIfNull(previousVersionOrDiffBytes);
        var parts = ReadAllParts(unsignedOfdHBytes);
        if (parts.Keys.Any(k => k.EndsWith("/Signatures.xml", StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException("Signed OFD-H cannot be modified directly; record history before signing.");
        if (!parts.TryGetValue("Doc_0/Document.xml", out var docBytes))
            throw new InvalidDataException("Missing Doc_0/Document.xml.");
        var docXml = LoadXml(docBytes);
        var docEl = docXml.Root!;
        var attachEntries = new List<XElement>();
        LoadExistingAttachments(parts, docEl, attachEntries);
        var nextNum = attachEntries.Count + 1;
        var ext = SanitizeFileToken(format.ToLowerInvariant().TrimStart('.'), "bin");
        var fileName = $"Attach_history_{nextNum}.{ext}";
        parts[$"Doc_0/Attachs/{fileName}"] = previousVersionOrDiffBytes;
        attachEntries.Add(BuildAttachmentElement($"hist-{nextNum}", $"History_{versionLabel}.{ext}", format.ToUpperInvariant(), fileName, "HistoryVersion"));
        parts["Doc_0/Attachs/Attachments.xml"] = OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Attachments", attachEntries)));
        var attPtr = docEl.Element(Ofd + "Attachments");
        if (attPtr is not null) attPtr.Value = "Attachs/Attachments.xml";
        else docEl.Add(OfdXml.Element("Attachments", "Attachs/Attachments.xml"));
        parts["Doc_0/Document.xml"] = OfdXml.Serialize(docXml);
        return WriteParts(parts, linearize: true);
    }

    /// <summary>Reads summary OFD-H metadata, structure pointers, encryption, and linearization state.</summary>
    public static OfdHDocumentInfo ReadInfo(byte[] ofdHBytes)
    {
        ArgumentNullException.ThrowIfNull(ofdHBytes);
        var entryNames = ReadZipEntryNames(ofdHBytes);
        var isLinearized = IsOrderLinearized(entryNames);
        var isEncrypted = entryNames.Any(n => n.Equals("Encryptions.xml", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith("/Encryptions.xml", StringComparison.OrdinalIgnoreCase));

        using var reader = OfdReader.Open(new MemoryStream(ofdHBytes, writable: false));
        var doc0 = reader.Root.Documents[0];
        var meta = OfdHMetadata.TryParse(doc0.Info);
        var docRootPath = PackagePath.Resolve("", doc0.DocumentRoot);
        var docDir = PackagePath.Directory(docRootPath);
        var docXml = reader.Parts.Contains(docRootPath, StringComparer.Ordinal) ? reader.ReadXmlPart(docRootPath).Root : null;
        var customTags = Array.Empty<string>();
        if (docXml?.Element(Ofd + "CustomTags")?.Value.Trim() is { Length: > 0 } tagsRel)
        {
            var tagsPath = PackagePath.Resolve(docDir, tagsRel);
            if (reader.Parts.Contains(tagsPath, StringComparer.Ordinal))
            {
                var parsed = OfdCustomTags.Parse(reader.ReadXmlPart(tagsPath));
                var tagsDir = PackagePath.Directory(tagsPath);
                customTags = parsed.Entries.Select(e => PackagePath.Resolve(tagsDir, e.FileLocation)).ToArray();
            }
        }
        var attachments = Array.Empty<string>();
        if (docXml?.Element(Ofd + "Attachments")?.Value.Trim() is { Length: > 0 } attRel)
        {
            var attPath = PackagePath.Resolve(docDir, attRel);
            if (reader.Parts.Contains(attPath, StringComparer.Ordinal))
            {
                var attXml = reader.ReadXmlPart(attPath);
                attachments = attXml.Root?.Elements(Ofd + "Attachment")
                    .Select(e => (string?)e.Attribute("Name") ?? "")
                    .Where(n => n.Length > 0)
                    .ToArray() ?? [];
            }
        }
        var sigCount = 0;
        if (doc0.Signatures is not null)
        {
            var sigPath = PackagePath.Resolve("", doc0.Signatures);
            if (reader.Parts.Contains(sigPath, StringComparer.Ordinal))
            {
                var sigXml = reader.ReadXmlPart(sigPath);
                sigCount = sigXml.Root?.Elements(Ofd + "Signature").Count() ?? 0;
            }
        }
        return new OfdHDocumentInfo(
            reader.Root.DocType,
            reader.Root.Version,
            reader.GetPageCount(0),
            meta,
            customTags,
            attachments,
            sigCount,
            isEncrypted,
            isLinearized);
    }

    internal static bool IsOrderLinearized(IReadOnlyList<string> entryNames)
    {
        if (entryNames.Count == 0) return false;
        if (!string.Equals(entryNames[0].TrimStart('/'), "OFD.xml", StringComparison.Ordinal)) return false;
        var prevKey = OfdPackageBuilder.GetLinearizationKey(entryNames[0]);
        for (var i = 1; i < entryNames.Count; i++)
        {
            var key = OfdPackageBuilder.GetLinearizationKey(entryNames[i]);
            if (key.Rank < prevKey.Rank) return false;
            if (key.Rank == prevKey.Rank && key.PageIndex < prevKey.PageIndex) return false;
            if (key.Rank == prevKey.Rank && key.PageIndex == prevKey.PageIndex && key.SubOrder < prevKey.SubOrder) return false;
            prevKey = key;
        }
        return true;
    }

    internal static IReadOnlyList<string> ReadZipEntryNames(byte[] zipBytes)
    {
        using var ms = new MemoryStream(zipBytes, writable: false);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);
        return zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).Select(e => e.FullName.Replace('\\', '/')).ToArray();
    }

    private static XDocument BuildDoubleLayerPageXml(int pageIndex, OfdHDoubleLayerPage spec, OfdId imageId, OfdId fontId, SfntFont font)
    {
        var box = new Box(0, 0, spec.WidthMm, spec.HeightMm);
        var bgLayer = OfdXml.Element("Layer", new XAttribute("ID", 1), new XAttribute("Type", "Background"),
            OfdXml.Element("ImageObject",
                new XAttribute("ID", 2),
                new XAttribute("Boundary", box),
                new XAttribute("CTM", $"{OfdXml.Number(spec.WidthMm)} 0 0 {OfdXml.Number(spec.HeightMm)} 0 0"),
                new XAttribute("ResourceID", imageId)));

        var bodyLayer = OfdXml.Element("Layer", new XAttribute("ID", 3), new XAttribute("Type", "Body"));
        var nextLocalId = 4;
        foreach (var word in spec.OcrWords)
        {
            if (string.IsNullOrEmpty(word.Text)) continue;
            var wordBox = new Box(word.XMm, word.YMm, Math.Max(0.1, word.WidthMm), Math.Max(0.1, word.HeightMm));
            var deltaList = font.Measure(word.Text, word.FontSizeMm).Glyphs.SkipLast(1).Select(g => OfdXml.Number(g.Advance)).ToArray();
            var textEl = OfdXml.Element("TextObject",
                new XAttribute("ID", nextLocalId++),
                new XAttribute("Boundary", wordBox),
                new XAttribute("Font", fontId),
                new XAttribute("Size", OfdXml.Number(word.FontSizeMm)),
                new XAttribute("Stroke", "false"),
                new XAttribute("Fill", "false"),
                OfdXml.Element("TextCode",
                    new XAttribute("X", "0"),
                    new XAttribute("Y", OfdXml.Number(Math.Min(wordBox.Height, word.FontSizeMm))),
                    deltaList.Length > 0 ? new XAttribute("DeltaX", string.Join(' ', deltaList)) : null,
                    word.Text));
            bodyLayer.Add(textEl);
        }
        return OfdXml.Document(OfdXml.Element("Page",
            OfdXml.Element("Area", OfdXml.Element("PhysicalBox", box)),
            OfdXml.Element("Content", bgLayer, bodyLayer)));
    }

    private static uint FindMaxUnitId(Dictionary<string, byte[]> parts)
    {
        uint max = 1;
        if (parts.TryGetValue("Doc_0/Document.xml", out var docBytes))
        {
            var docXml = LoadXml(docBytes);
            var text = docXml.Root?.Element(Ofd + "CommonData")?.Element(Ofd + "MaxUnitID")?.Value;
            if (uint.TryParse(text, out var parsed) && parsed > max) max = parsed;
        }
        return max;
    }

    private static void RenumberLayerIds(XDocument pageXml, ref uint maxUnitId)
    {
        foreach (var el in pageXml.Descendants().Where(e => e.Name.Namespace == Ofd && e.Attribute("ID") is not null))
        {
            el.SetAttributeValue("ID", ++maxUnitId);
        }
    }

    private static void NormalizeResources(Dictionary<string, byte[]> parts, XElement docEl)
    {
        var commonData = docEl.Element(Ofd + "CommonData");
        if (commonData is null) return;
        const string pubPath = "Doc_0/PublicRes.xml";
        const string docResPath = "Doc_0/DocumentRes.xml";
        if (!parts.TryGetValue(pubPath, out var pubBytes)) return;
        var pubXml = LoadXml(pubBytes);
        var pubRoot = pubXml.Root;
        if (pubRoot is null) return;
        var moveTags = new[] { "MultiMedias", "CompositeGraphicUnits", "DrawParams" };
        var toMove = moveTags.SelectMany(t => pubRoot.Elements(Ofd + t)).ToArray();
        if (toMove.Length == 0) return;

        XDocument docResXml;
        if (parts.TryGetValue(docResPath, out var existingDocRes))
        {
            docResXml = LoadXml(existingDocRes);
        }
        else
        {
            var baseLoc = (string?)pubRoot.Attribute("BaseLoc") ?? "Res";
            docResXml = OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", baseLoc)));
            commonData.Add(OfdXml.Element("DocumentRes", "DocumentRes.xml"));
        }
        foreach (var container in toMove)
        {
            container.Remove();
            var existingContainer = docResXml.Root!.Element(container.Name);
            if (existingContainer is not null)
                existingContainer.Add(container.Elements());
            else
                docResXml.Root!.Add(container);
        }
        parts[pubPath] = OfdXml.Serialize(pubXml);
        parts[docResPath] = OfdXml.Serialize(docResXml);
    }

    private static void ConvertNonWhitelistImages(Dictionary<string, byte[]> parts)
    {
        foreach (var resPath in new[] { "Doc_0/DocumentRes.xml", "Doc_0/PublicRes.xml" })
        {
            if (!parts.TryGetValue(resPath, out var resBytes)) continue;
            var resXml = LoadXml(resBytes);
            var root = resXml.Root;
            if (root is null) continue;
            var baseLoc = ((string?)root.Attribute("BaseLoc") ?? "Res").Trim('/');
            var dir = PackagePath.Directory(resPath);
            var changed = false;
            foreach (var mm in root.Elements(Ofd + "MultiMedias").Elements(Ofd + "MultiMedia"))
            {
                if (!string.Equals((string?)mm.Attribute("Type"), "Image", StringComparison.OrdinalIgnoreCase)) continue;
                var fileEl = mm.Element(Ofd + "MediaFile");
                if (fileEl is null) continue;
                var rel = fileEl.Value.Trim();
                var full = PackagePath.Resolve(dir, string.IsNullOrEmpty(baseLoc) ? rel : $"{baseLoc}/{rel}");
                if (!parts.TryGetValue(full, out var imgBytes)) continue;
                if (imgBytes.AsSpan().StartsWith("GIF87a"u8) || imgBytes.AsSpan().StartsWith("GIF89a"u8))
                {
                    var decoded = GifDecoder.Decode(imgBytes);
                    var png = PngEncoder.EncodeRgba(decoded.Width, decoded.Height, decoded.Rgba);
                    var newRel = Path.ChangeExtension(rel, ".png").Replace('\\', '/');
                    var newFull = Path.ChangeExtension(full, ".png").Replace('\\', '/');
                    parts.Remove(full);
                    parts[newFull] = png;
                    fileEl.Value = newRel;
                    mm.SetAttributeValue("Format", "PNG");
                    changed = true;
                }
            }
            if (changed) parts[resPath] = OfdXml.Serialize(resXml);
        }
    }

    private static void LoadExistingAttachments(Dictionary<string, byte[]> parts, XElement docEl, List<XElement> target)
    {
        var attPtr = docEl.Element(Ofd + "Attachments");
        if (attPtr is null) return;
        var oldPath = PackagePath.Resolve("Doc_0", attPtr.Value.Trim());
        if (!parts.TryGetValue(oldPath, out var oldBytes)) return;
        var oldXml = LoadXml(oldBytes);
        var oldDir = PackagePath.Directory(oldPath);
        foreach (var el in oldXml.Root?.Elements(Ofd + "Attachment") ?? [])
        {
            var copy = new XElement(el);
            var locEl = copy.Element(Ofd + "FileLoc");
            if (locEl is not null && !locEl.Value.Contains("://", StringComparison.Ordinal))
            {
                var oldTarget = PackagePath.Resolve(oldDir, locEl.Value.Trim());
                if (parts.TryGetValue(oldTarget, out var payload) && !oldTarget.StartsWith("Doc_0/Attachs/", StringComparison.Ordinal))
                {
                    var newTarget = $"Doc_0/Attachs/{Path.GetFileName(oldTarget)}";
                    if (!parts.ContainsKey(newTarget))
                    {
                        parts.Remove(oldTarget);
                        parts[newTarget] = payload;
                    }
                    locEl.Value = Path.GetFileName(newTarget);
                }
            }
            target.Add(copy);
        }
        if (oldPath != "Doc_0/Attachs/Attachments.xml") parts.Remove(oldPath);
    }

    private static XElement BuildAttachmentElement(string id, string name, string format, string fileLoc, string? usage)
    {
        var el = OfdXml.Element("Attachment",
            new XAttribute("ID", id),
            new XAttribute("Name", name),
            new XAttribute("Format", format),
            OfdXml.Element("FileLoc", fileLoc));
        if (!string.IsNullOrWhiteSpace(usage)) el.SetAttributeValue("Usage", usage);
        return el;
    }

    private static string SanitizeFileToken(string raw, string fallback)
    {
        var cleaned = Regex.Replace(raw ?? "", @"[^A-Za-z0-9_\-]", "_").Trim('_');
        return cleaned.Length == 0 ? fallback : cleaned;
    }

    private static Dictionary<string, byte[]> ReadAllParts(byte[] zipBytes)
    {
        using var pkg = OfdPackage.Open(new MemoryStream(zipBytes, writable: false));
        var dict = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var p in pkg.Parts) dict[p] = pkg.ReadPart(p);
        return dict;
    }

    private static byte[] WriteParts(Dictionary<string, byte[]> parts, bool linearize)
    {
        var builder = new OfdPackageBuilder { LinearizeEntries = linearize };
        foreach (var (name, bytes) in parts) builder.AddPart(name, bytes);
        using var ms = new MemoryStream();
        builder.Write(ms);
        return ms.ToArray();
    }

    private static XDocument LoadXml(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes, writable: false);
        return OfdXml.Load(ms, 16 * 1024 * 1024, 64);
    }
}
