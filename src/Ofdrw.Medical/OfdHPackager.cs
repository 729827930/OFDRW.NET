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
            AllowTransformedTextMatrix = true,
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

        // 3. Normalize resource placement (Fonts/ColorSpaces in PublicRes.xml, shared MultiMedias/VectorG/DrawParams in DocumentRes.xml, single-page MultiMedias in Page_N/PageRes.xml)
        if (options.NormalizeResourcePlacement)
            NormalizeResources(parts, docEl, options.SplitSinglePageResources);

        // 4. Convert unsupported image formats (e.g. GIF -> PNG) per §7.2.d
        if (options.ConvertUnsupportedImagesToPng)
            ConvertNonWhitelistImages(parts);

        // 4b. Apply clickable internal/external media link actions per §7.3.f
        if (options.MediaLinks is { Count: > 0 })
            ApplyMediaLinks(parts, docEl, options.MediaLinks);

        // 4c. Pre-register empty Doc_0/Annots/Annotations.xml when post-sign annotations are enabled (§6.3.f)
        if (options.EnablePostSignAnnotations)
            EnsureAnnotationsIndex(parts, docEl);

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

        // 7. Optional one-step GM SM2 / SES signing (§6.3 & §8), then optional OFDEntries.xml and re-linearization
        byte[] resultBytes = unsignedBytes;
        if (options.SignContainer is not null)
        {
            var effectiveContainer = options.SignContainer;
            if (options.TimestampTokenProvider is not null && effectiveContainer is OfdSesSignContainerOptions ses && ses.TimestampTokenProvider is null)
                effectiveContainer = ses with { TimestampTokenProvider = options.TimestampTokenProvider };

            using var pkg = OfdPackage.Open(new MemoryStream(unsignedBytes, writable: false));
            var signOpts = new OfdDocumentSignOptions(
                effectiveContainer,
                SignatureDateTime: options.SignatureDateTime,
                StampAnnots: options.StampAnnots,
                PartFilter: p => !p.StartsWith("Doc_0/Annots/", StringComparison.OrdinalIgnoreCase));
            var signedResult = OfdDocumentSigning.Sign(pkg, signOpts);
            resultBytes = signedResult.PackageBytes;
        }

        if (options.IncludeEntryManifest)
            resultBytes = AttachEntryManifest(resultBytes);

        if (!options.Linearize) return resultBytes;
        return WriteParts(ReadAllParts(resultBytes), linearize: true);
    }

    /// <summary>
    /// Appends a post-sign or pre-sign annotation record under <c>Doc_0/Annots/</c> per GB/T 48666-2026 §3.12 / §6.3.f/g.
    /// On signed packages, prior signatures remain valid if <c>EnablePostSignAnnotations</c> was enabled before signing.
    /// </summary>
    public static byte[] AddAnnotationRecord(
        byte[] ofdHBytes,
        OfdHAnnotationRecord record,
        OfdSignContainerOptions? reSignContainer = null,
        string? signatureDateTime = null)
    {
        ArgumentNullException.ThrowIfNull(ofdHBytes);
        ArgumentNullException.ThrowIfNull(record);
        if (record.PageNumber < 1) throw new ArgumentOutOfRangeException(nameof(record), "PageNumber must be >= 1.");
        if (string.IsNullOrWhiteSpace(record.Creator)) throw new ArgumentException("Annotation Creator is required.", nameof(record));
        if (string.IsNullOrWhiteSpace(record.Content)) throw new ArgumentException("Annotation Content is required.", nameof(record));
        record.Boundary.Validate();

        var parts = ReadAllParts(ofdHBytes);
        var isSigned = parts.Keys.Any(k => k.EndsWith("/Signatures.xml", StringComparison.OrdinalIgnoreCase));
        if (!parts.TryGetValue("Doc_0/Document.xml", out var docBytes))
            throw new InvalidDataException("Missing Doc_0/Document.xml.");
        var docXml = LoadXml(docBytes);
        var docEl = docXml.Root!;
        var pageEntries = docEl.Element(Ofd + "Pages")?.Elements(Ofd + "Page").ToArray() ?? [];
        if (record.PageNumber > pageEntries.Length)
            throw new ArgumentOutOfRangeException(nameof(record), $"PageNumber {record.PageNumber} exceeds page count {pageEntries.Length}.");

        var pageIdx = record.PageNumber - 1;
        var pageId = pageEntries[pageIdx].RequireAttribute("ID");
        var annotsPtr = docEl.Element(Ofd + "Annotations")?.Value.Trim();
        string idxPath;
        if (string.IsNullOrWhiteSpace(annotsPtr))
        {
            if (isSigned)
                throw new NotSupportedException("Signed OFD-H requires EnablePostSignAnnotations=true before signing to add annotations without invalidating prior signatures.");
            EnsureAnnotationsIndex(parts, docEl);
            parts["Doc_0/Document.xml"] = OfdXml.Serialize(docXml);
            idxPath = "Doc_0/Annots/Annotations.xml";
        }
        else
        {
            idxPath = PackagePath.Resolve("Doc_0", annotsPtr);
        }

        var idxDir = PackagePath.Directory(idxPath);
        var idxXml = parts.TryGetValue(idxPath, out var existingIdx)
            ? LoadXml(existingIdx)
            : OfdXml.Document(OfdXml.Element("Annotations"));
        var idxRoot = idxXml.Root!;

        var pageAnnotFile = $"Annot_{pageIdx}.xml";
        var pageAnnotEntry = idxRoot.Elements(Ofd + "Page").FirstOrDefault(e => (string?)e.Attribute("PageID") == pageId);
        if (pageAnnotEntry is not null && pageAnnotEntry.Element(Ofd + "FileLoc")?.Value.Trim() is { Length: > 0 } existingLoc)
            pageAnnotFile = existingLoc;
        else
            idxRoot.Add(OfdXml.Element("Page", new XAttribute("PageID", pageId), OfdXml.Element("FileLoc", pageAnnotFile)));

        var pageAnnotPath = PackagePath.Resolve(idxDir, pageAnnotFile);
        var pageAnnotXml = parts.TryGetValue(pageAnnotPath, out var existingPa)
            ? LoadXml(existingPa)
            : OfdXml.Document(OfdXml.Element("PageAnnot"));
        var paRoot = pageAnnotXml.Root!;

        var annotId = !string.IsNullOrWhiteSpace(record.Id)
            ? record.Id.Trim()
            : NextSafeAnnotId(parts, idxRoot, idxDir);
        var modDate = (record.LastModDate ?? DateOnly.FromDateTime(DateTime.Now)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var annotEl = OfdXml.Element("Annot",
            new XAttribute("ID", annotId),
            new XAttribute("Type", "Path"),
            new XAttribute("Subtype", string.IsNullOrWhiteSpace(record.SubType) ? "Text" : record.SubType.Trim()),
            new XAttribute("Creator", record.Creator.Trim()),
            new XAttribute("LastModDate", modDate),
            new XAttribute("Visible", "true"),
            new XAttribute("ReadOnly", "false"),
            OfdXml.Element("Remark", record.Content),
            OfdXml.Element("Appearance", new XAttribute("Boundary", record.Boundary)));
        paRoot.Add(annotEl);

        parts[idxPath] = OfdXml.Serialize(idxXml);
        parts[pageAnnotPath] = OfdXml.Serialize(pageAnnotXml);

        var updatedBytes = WriteParts(parts, linearize: true);
        if (reSignContainer is null) return updatedBytes;

        using var pkg = OfdPackage.Open(new MemoryStream(updatedBytes, writable: false));
        var reSigned = OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(
            reSignContainer,
            SignatureDateTime: signatureDateTime)
        {
            SignMode = isSigned ? OfdSignMode.ContinueSign : OfdSignMode.WholeProtected
        });
        return WriteParts(ReadAllParts(reSigned.PackageBytes), linearize: true);
    }

    /// <summary>Reads all annotation records from an OFD-H package (works on signed and unsigned packages, §3.12 / §5.3.3).</summary>
    public static IReadOnlyList<OfdHAnnotationHit> ReadAnnotationRecords(byte[] ofdHBytes)
    {
        ArgumentNullException.ThrowIfNull(ofdHBytes);
        var parts = ReadAllParts(ofdHBytes);
        if (!parts.TryGetValue("Doc_0/Document.xml", out var docBytes)) return [];
        var docEl = LoadXml(docBytes).Root;
        var annotsPtr = docEl?.Element(Ofd + "Annotations")?.Value.Trim();
        if (string.IsNullOrWhiteSpace(annotsPtr)) return [];
        var idxPath = PackagePath.Resolve("Doc_0", annotsPtr);
        if (!parts.TryGetValue(idxPath, out var idxBytes)) return [];

        var pageIdToNum = new Dictionary<string, int>(StringComparer.Ordinal);
        var pageEls = docEl?.Element(Ofd + "Pages")?.Elements(Ofd + "Page").ToArray() ?? [];
        for (var i = 0; i < pageEls.Length; i++)
        {
            if (pageEls[i].Attribute("ID")?.Value is { Length: > 0 } id)
                pageIdToNum[id] = i + 1;
        }

        var results = new List<OfdHAnnotationHit>();
        var idxDir = PackagePath.Directory(idxPath);
        foreach (var pg in LoadXml(idxBytes).Root?.Elements(Ofd + "Page") ?? [])
        {
            var pageId = (string?)pg.Attribute("PageID") ?? "";
            var pageNum = pageIdToNum.TryGetValue(pageId, out var num) ? num : 0;
            var loc = pg.Element(Ofd + "FileLoc")?.Value.Trim();
            if (string.IsNullOrWhiteSpace(loc)) continue;
            var paPath = PackagePath.Resolve(idxDir, loc);
            if (!parts.TryGetValue(paPath, out var paBytes)) continue;
            foreach (var annot in LoadXml(paBytes).Root?.Elements(Ofd + "Annot") ?? [])
            {
                var id = (string?)annot.Attribute("ID") ?? "";
                var creator = (string?)annot.Attribute("Creator") ?? "";
                var lastMod = (string?)annot.Attribute("LastModDate");
                var remark = annot.Element(Ofd + "Remark")?.Value ?? "";
                Box? boundary = null;
                if (annot.Element(Ofd + "Appearance")?.Attribute("Boundary")?.Value is { Length: > 0 } bStr)
                {
                    try { boundary = Box.Parse(bStr); } catch (FormatException) { }
                }
                results.Add(new OfdHAnnotationHit(pageNum, id, creator, lastMod, remark, boundary));
            }
        }
        return results;
    }

    /// <summary>Searches annotation remarks and creators for a keyword (case-insensitive, §5.3.3).</summary>
    public static IReadOnlyList<OfdHAnnotationHit> SearchAnnotations(byte[] ofdHBytes, string keyword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyword);
        return ReadAnnotationRecords(ofdHBytes)
            .Where(h => h.Content.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || h.Creator.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    /// <summary>
    /// Combines multiple OFD-H documents into one patient-level OFD-H package per GB/T 48666-2026 §3.10 / §5.3.2:
    /// strips original signatures, optionally strips machine-readable payloads and de-identifies patient metadata,
    /// merges all pages, linearizes, and optionally re-signs.
    /// </summary>
    public static byte[] CombineForExchange(IReadOnlyList<byte[]> sourceOfdHPackages, OfdHCombineOptions options)
    {
        ArgumentNullException.ThrowIfNull(sourceOfdHPackages);
        ArgumentNullException.ThrowIfNull(options);
        if (sourceOfdHPackages.Count == 0) throw new ArgumentException("At least one OFD-H package is required.", nameof(sourceOfdHPackages));

        var effectiveMeta = options.DeIdentifyMetadata
            ? options.Metadata with
            {
                PatientId = string.IsNullOrWhiteSpace(options.AnonymizedPatientId) ? "ANONYMIZED" : options.AnonymizedPatientId.Trim(),
                PatientName = null,
                VisitId = null
            }
            : options.Metadata;
        effectiveMeta.Validate();

        var readers = new List<OfdReader>(sourceOfdHPackages.Count);
        try
        {
            foreach (var raw in sourceOfdHPackages)
            {
                var stripped = StripForCombine(raw, options.StripMachineReadable);
                readers.Add(OfdReader.Open(new MemoryStream(stripped, writable: false)));
            }
            var sources = readers.Select(r => new MergeSource(r)).ToArray();
            var mergedPkg = OfdMerger.Build(sources, effectiveMeta.ToDocumentInfo());
            using var ms = new MemoryStream();
            mergedPkg.Write(ms);

            var packOpts = new OfdHPackageOptions(effectiveMeta)
            {
                Linearize = options.Linearize,
                NormalizeResourcePlacement = true,
                SplitSinglePageResources = true,
                EnablePostSignAnnotations = options.EnablePostSignAnnotations,
                SignContainer = options.ReSignContainer,
                StampAnnots = options.StampAnnots,
                SignatureDateTime = options.SignatureDateTime,
                TimestampTokenProvider = options.TimestampTokenProvider
            };
            return PackageFromOfd(ms.ToArray(), packOpts);
        }
        finally
        {
            foreach (var r in readers) r.Dispose();
        }
    }

    /// <summary>
    /// Saves a full <c>Versions</c> / <c>DocVersion.xml</c> snapshot inside an unsigned OFD-H per GB/T 48666-2026 §7.6.
    /// </summary>
    public static byte[] AppendVersionSnapshot(byte[] unsignedOfdHBytes, string versionId, string versionName)
    {
        ArgumentNullException.ThrowIfNull(unsignedOfdHBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(versionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(versionName);
        var parts = ReadAllParts(unsignedOfdHBytes);
        if (parts.Keys.Any(k => k.EndsWith("/Signatures.xml", StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException("Signed OFD-H cannot append version snapshots in place.");
        if (!parts.TryGetValue("OFD.xml", out var ofdBytes) || !parts.TryGetValue("Doc_0/Document.xml", out var docBytes))
            throw new InvalidDataException("Missing OFD.xml or Doc_0/Document.xml.");

        var safeId = SanitizeFileToken(versionId, "v1");
        var snapshotDocPath = $"Doc_0/Versions/Doc_{safeId}.xml";
        var manifestPath = $"Doc_0/Versions/DocVersion_{safeId}.xml";
        parts[snapshotDocPath] = docBytes;

        var docFiles = new List<OfdDocVersionFile>
        {
            new("doc-root", "Doc_0/Document.xml")
        };
        var manifest = new OfdDocVersion(
            safeId,
            versionId.Trim(),
            versionName.Trim(),
            DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            docFiles,
            snapshotDocPath);
        parts[manifestPath] = OfdXml.Serialize(manifest.ToXml());

        var ofdXml = LoadXml(ofdBytes);
        var docBody = ofdXml.Root?.Element(Ofd + "DocBody") ?? throw new InvalidDataException("Missing DocBody.");
        var versionsEl = docBody.Element(Ofd + "Versions");
        if (versionsEl is null)
        {
            versionsEl = OfdXml.Element("Versions");
            docBody.Add(versionsEl);
        }
        foreach (var prev in versionsEl.Elements(Ofd + "Version"))
            prev.SetAttributeValue("Current", "false");
        var nextIndex = versionsEl.Elements(Ofd + "Version").Count();
        versionsEl.Add(OfdXml.Element("Version",
            new XAttribute("ID", safeId),
            new XAttribute("Index", nextIndex),
            new XAttribute("Current", "true"),
            new XAttribute("BaseLoc", manifestPath)));
        parts["OFD.xml"] = OfdXml.Serialize(ofdXml);
        return WriteParts(parts, linearize: true);
    }

    /// <summary>
    /// Writes a metadata revision file (<c>Doc_0/DocInfo_N.xml</c>) and updates <c>OFD.xml</c> <c>DocInfo</c>
    /// on an unsigned OFD-H per GB/T 48666-2026 Table 1 / §7.1.c.
    /// </summary>
    public static byte[] WriteDocInfoRevision(byte[] unsignedOfdHBytes, OfdHDocInfoRevision revision)
    {
        ArgumentNullException.ThrowIfNull(unsignedOfdHBytes);
        ArgumentNullException.ThrowIfNull(revision);
        revision.Metadata.Validate();
        var parts = ReadAllParts(unsignedOfdHBytes);
        if (parts.Keys.Any(k => k.EndsWith("/Signatures.xml", StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException("Signed OFD-H cannot modify metadata revisions in place.");
        if (!parts.TryGetValue("OFD.xml", out var ofdBytes))
            throw new InvalidDataException("Missing OFD.xml.");

        var ofdXml = LoadXml(ofdBytes);
        var existingRoot = OfdRoot.Parse(ofdXml);
        var revInfo = revision.Metadata.ToDocumentInfo(existingRoot.Documents[0].Info.DocId);
        var nextNum = parts.Keys.Count(k => k.StartsWith("Doc_0/DocInfo_", StringComparison.Ordinal) && k.EndsWith(".xml", StringComparison.Ordinal)) + 1;
        var newRoot = new OfdRoot([new DocumentBody(revInfo, existingRoot.Documents[0].DocumentRoot, existingRoot.Documents[0].Signatures, existingRoot.Documents[0].Versions)], existingRoot.Version, existingRoot.DocType);
        var newRootXml = newRoot.ToXml();
        var docInfoEl = new XElement(newRootXml.Root!.Element(Ofd + "DocBody")!.Element(Ofd + "DocInfo")!);
        if (!string.IsNullOrWhiteSpace(revision.Reason))
        {
            var customDatas = docInfoEl.Element(Ofd + "CustomDatas");
            if (customDatas is null)
            {
                customDatas = OfdXml.Element("CustomDatas");
                docInfoEl.Add(customDatas);
            }
            customDatas.Add(OfdXml.Element("CustomData", new XAttribute("Name", "RevisionReason"), revision.Reason));
        }
        parts[$"Doc_0/DocInfo_{nextNum}.xml"] = OfdXml.Serialize(OfdXml.Document(docInfoEl));
        parts["OFD.xml"] = OfdXml.Serialize(newRootXml);
        return WriteParts(parts, linearize: true);
    }

    /// <summary>
    /// Attaches an <c>OFDEntries.xml</c> anti-smuggling manifest listing every package part per GB/T 48666-2026 Table 1.
    /// </summary>
    public static byte[] AttachEntryManifest(
        byte[] ofdHBytes,
        string manifestId = "entries-1",
        string signedValueLoc = "Doc_0/Signs/Sign_1/SignedValue.dat")
    {
        ArgumentNullException.ThrowIfNull(ofdHBytes);
        var parts = ReadAllParts(ofdHBytes);
        var files = parts.Keys
            .Where(k => !string.Equals(k, OfdEntryManifest.PartName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k, StringComparer.Ordinal)
            .Select((name, idx) => new OfdEntryFile($"f{idx + 1}", "/" + name))
            .ToArray();
        var manifest = new OfdEntryManifest(
            manifestId,
            signedValueLoc,
            files,
            creatorName: "OFDRW.NET",
            version: "1.0",
            creationDate: DateTime.Now.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture));
        parts[OfdEntryManifest.PartName] = OfdXml.Serialize(manifest.ToXml());
        return WriteParts(parts, linearize: true);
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

    private static void EnsureAnnotationsIndex(Dictionary<string, byte[]> parts, XElement docEl)
    {
        var ptr = docEl.Element(Ofd + "Annotations");
        if (ptr is null)
        {
            docEl.Add(OfdXml.Element("Annotations", "Annots/Annotations.xml"));
            if (!parts.ContainsKey("Doc_0/Annots/Annotations.xml"))
                parts["Doc_0/Annots/Annotations.xml"] = OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Annotations")));
        }
        else
        {
            var idxPath = PackagePath.Resolve("Doc_0", ptr.Value.Trim());
            if (!parts.ContainsKey(idxPath))
                parts[idxPath] = OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Annotations")));
        }
    }

    private static string NextSafeAnnotId(Dictionary<string, byte[]> parts, XElement idxRoot, string idxDir)
    {
        uint max = 9000;
        foreach (var pg in idxRoot.Elements(Ofd + "Page"))
        {
            var loc = pg.Element(Ofd + "FileLoc")?.Value.Trim();
            if (string.IsNullOrWhiteSpace(loc)) continue;
            var path = PackagePath.Resolve(idxDir, loc);
            if (!parts.TryGetValue(path, out var bytes)) continue;
            foreach (var a in LoadXml(bytes).Root?.Elements(Ofd + "Annot") ?? [])
            {
                if (uint.TryParse((string?)a.Attribute("ID"), out var id) && id >= max) max = id + 1;
            }
        }
        return max.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] StripForCombine(byte[] ofdBytes, bool stripMachineReadable)
    {
        var parts = ReadAllParts(ofdBytes);
        foreach (var sigKey in parts.Keys.Where(k => k.StartsWith("Doc_0/Signs/", StringComparison.OrdinalIgnoreCase)).ToArray())
            parts.Remove(sigKey);
        parts.Remove(OfdEntryManifest.PartName);

        if (parts.TryGetValue("OFD.xml", out var ofdXmlBytes))
        {
            var ofdXml = LoadXml(ofdXmlBytes);
            ofdXml.Root?.SetAttributeValue("DocType", "OFD");
            foreach (var body in ofdXml.Root?.Elements(Ofd + "DocBody") ?? [])
            {
                body.Element(Ofd + "Signatures")?.Remove();
                body.Element(Ofd + "Versions")?.Remove();
            }
            parts["OFD.xml"] = OfdXml.Serialize(ofdXml);
        }

        if (stripMachineReadable && parts.TryGetValue("Doc_0/Document.xml", out var docBytes))
        {
            var docXml = LoadXml(docBytes);
            var docEl = docXml.Root!;
            docEl.Element(Ofd + "CustomTags")?.Remove();
            foreach (var tagKey in parts.Keys.Where(k => k.StartsWith("Doc_0/Tags/", StringComparison.OrdinalIgnoreCase)).ToArray())
                parts.Remove(tagKey);

            if (docEl.Element(Ofd + "Attachments")?.Value.Trim() is { Length: > 0 } attPtr)
            {
                var attPath = PackagePath.Resolve("Doc_0", attPtr);
                if (parts.TryGetValue(attPath, out var attBytes))
                {
                    var attXml = LoadXml(attBytes);
                    var attDir = PackagePath.Directory(attPath);
                    var kept = new List<XElement>();
                    foreach (var el in attXml.Root?.Elements(Ofd + "Attachment") ?? [])
                    {
                        var usage = (string?)el.Attribute("Usage") ?? "";
                        if (usage.Equals("MachineReadable", StringComparison.OrdinalIgnoreCase))
                        {
                            var loc = el.Element(Ofd + "FileLoc")?.Value.Trim();
                            if (!string.IsNullOrWhiteSpace(loc) && !loc.Contains("://", StringComparison.Ordinal))
                                parts.Remove(PackagePath.Resolve(attDir, loc));
                            continue;
                        }
                        kept.Add(el);
                    }
                    if (kept.Count > 0)
                        parts[attPath] = OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Attachments", kept)));
                    else
                    {
                        parts.Remove(attPath);
                        docEl.Element(Ofd + "Attachments")?.Remove();
                    }
                }
            }
            parts["Doc_0/Document.xml"] = OfdXml.Serialize(docXml);
        }
        return WriteParts(parts, linearize: false);
    }

    private static void ApplyMediaLinks(Dictionary<string, byte[]> parts, XElement docEl, IReadOnlyList<OfdHMediaLinkSpec> links)
    {
        var pageEls = docEl.Element(Ofd + "Pages")?.Elements(Ofd + "Page").ToArray() ?? [];
        var maxId = FindMaxUnitId(parts);
        foreach (var link in links)
        {
            if (link.PageNumber < 1 || link.PageNumber > pageEls.Length)
                throw new ArgumentOutOfRangeException(nameof(links), $"MediaLink PageNumber {link.PageNumber} out of range.");
            link.Boundary.Validate();
            var pageRel = pageEls[link.PageNumber - 1].RequireAttribute("BaseLoc");
            var pagePath = PackagePath.Resolve("Doc_0", pageRel);
            if (!parts.TryGetValue(pagePath, out var pageBytes)) continue;

            XElement actionChild;
            if (!string.IsNullOrWhiteSpace(link.ExternalUri))
            {
                actionChild = OfdXml.Element("URI", new XAttribute("URI", link.ExternalUri.Trim()));
            }
            else if (link.TargetPageNumber is { } targetPage && targetPage >= 1 && targetPage <= pageEls.Length)
            {
                var targetId = pageEls[targetPage - 1].RequireAttribute("ID");
                actionChild = OfdXml.Element("Goto", OfdXml.Element("Dest", new XAttribute("Type", "Fit"), new XAttribute("PageID", targetId)));
            }
            else if (!string.IsNullOrWhiteSpace(link.AttachmentId))
            {
                actionChild = OfdXml.Element("GotoA", new XAttribute("AttachID", link.AttachmentId.Trim()));
            }
            else
            {
                throw new ArgumentException("OfdHMediaLinkSpec must specify ExternalUri, TargetPageNumber, or AttachmentId.");
            }

            var pageXml = LoadXml(pageBytes);
            var contentEl = pageXml.Root!.Element(Ofd + "Content");
            if (contentEl is null)
            {
                contentEl = OfdXml.Element("Content");
                pageXml.Root!.Add(contentEl);
            }
            var layer = contentEl.Elements(Ofd + "Layer").FirstOrDefault(l => (string?)l.Attribute("Type") == "Body")
                ?? contentEl.Elements(Ofd + "Layer").FirstOrDefault();
            if (layer is null)
            {
                layer = OfdXml.Element("Layer", new XAttribute("ID", ++maxId), new XAttribute("Type", "Body"));
                contentEl.Add(layer);
            }

            var b = link.Boundary;
            var rectData = $"M 0 0 L {OfdXml.Number(b.Width)} 0 L {OfdXml.Number(b.Width)} {OfdXml.Number(b.Height)} L 0 {OfdXml.Number(b.Height)} C";
            var linkObj = OfdXml.Element("PathObject",
                new XAttribute("ID", ++maxId),
                new XAttribute("Boundary", b),
                new XAttribute("Stroke", "false"),
                new XAttribute("Fill", "false"),
                OfdXml.Element("AbbreviatedData", rectData),
                OfdXml.Element("Actions",
                    OfdXml.Element("Action",
                        new XAttribute("Event", "CLICK"),
                        actionChild)));
            layer.Add(linkObj);
            parts[pagePath] = OfdXml.Serialize(pageXml);
        }

        var maxEl = docEl.Element(Ofd + "CommonData")?.Element(Ofd + "MaxUnitID");
        if (maxEl is not null)
            maxEl.Value = maxId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void NormalizeResources(Dictionary<string, byte[]> parts, XElement docEl, bool splitSinglePageResources)
    {
        var commonData = docEl.Element(Ofd + "CommonData");
        if (commonData is null) return;
        const string pubPath = "Doc_0/PublicRes.xml";
        const string docResPath = "Doc_0/DocumentRes.xml";

        XDocument? pubXml = parts.TryGetValue(pubPath, out var pb) ? LoadXml(pb) : null;
        XDocument? docResXml = parts.TryGetValue(docResPath, out var db) ? LoadXml(db) : null;
        var pubChanged = false;
        var docResChanged = false;

        // 1. PublicRes -> DocumentRes: MultiMedias, CompositeGraphicUnits, DrawParams
        if (pubXml?.Root is { } pubRoot)
        {
            foreach (var tag in new[] { "MultiMedias", "CompositeGraphicUnits", "DrawParams" })
            {
                var container = pubRoot.Element(Ofd + tag);
                if (container is null) continue;
                var items = container.Elements().ToArray();
                container.Remove();
                pubChanged = true;
                if (items.Length == 0) continue;

                if (docResXml is null)
                {
                    var baseLoc = (string?)pubRoot.Attribute("BaseLoc") ?? "Res";
                    docResXml = OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", baseLoc)));
                    EnsureCommonDataResPointer(commonData, "DocumentRes", "DocumentRes.xml");
                }
                var dst = docResXml.Root!.Element(Ofd + tag);
                if (dst is null)
                {
                    dst = OfdXml.Element(tag);
                    docResXml.Root!.Add(dst);
                }
                dst.Add(items);
                docResChanged = true;
            }
        }

        // 2. DocumentRes -> PublicRes: Fonts, ColorSpaces
        if (docResXml?.Root is { } drRoot)
        {
            foreach (var tag in new[] { "Fonts", "ColorSpaces" })
            {
                var container = drRoot.Element(Ofd + tag);
                if (container is null) continue;
                var items = container.Elements().ToArray();
                container.Remove();
                docResChanged = true;
                if (items.Length == 0) continue;

                if (pubXml is null)
                {
                    var baseLoc = (string?)drRoot.Attribute("BaseLoc") ?? "Res";
                    pubXml = OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", baseLoc)));
                    EnsureCommonDataResPointer(commonData, "PublicRes", "PublicRes.xml");
                }
                var dst = pubXml.Root!.Element(Ofd + tag);
                if (dst is null)
                {
                    dst = OfdXml.Element(tag);
                    pubXml.Root!.Add(dst);
                }
                dst.Add(items);
                pubChanged = true;
            }
        }

        // 3. Split single-page-only MultiMedia items from DocumentRes.xml into Page_N/PageRes.xml (§7.2.a)
        if (splitSinglePageResources && docResXml?.Root?.Element(Ofd + "MultiMedias") is { } docMediaContainer)
        {
            var pagePaths = parts.Keys
                .Where(k => k.StartsWith("Doc_0/Pages/Page_", StringComparison.Ordinal) && k.EndsWith("/Content.xml", StringComparison.Ordinal))
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToArray();
            var sharedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tempPath in parts.Keys.Where(k => k.StartsWith("Doc_0/Temps/", StringComparison.Ordinal) && k.EndsWith(".xml", StringComparison.Ordinal)))
            {
                foreach (var img in LoadXml(parts[tempPath]).Descendants(Ofd + "ImageObject"))
                    if ((string?)img.Attribute("ResourceID") is { Length: > 0 } rid) sharedIds.Add(rid);
            }
            if (docResXml.Root.Element(Ofd + "CompositeGraphicUnits") is { } cgu)
            {
                foreach (var img in cgu.Descendants(Ofd + "ImageObject"))
                    if ((string?)img.Attribute("ResourceID") is { Length: > 0 } rid) sharedIds.Add(rid);
            }

            var refPages = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var pageDocs = new Dictionary<string, XDocument>(StringComparer.Ordinal);
            foreach (var pp in pagePaths)
            {
                var pDoc = LoadXml(parts[pp]);
                pageDocs[pp] = pDoc;
                foreach (var img in pDoc.Descendants(Ofd + "ImageObject"))
                {
                    if ((string?)img.Attribute("ResourceID") is not { Length: > 0 } rid) continue;
                    if (!refPages.TryGetValue(rid, out var set))
                        refPages[rid] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(pp);
                }
            }

            var docBaseLoc = ((string?)docResXml.Root.Attribute("BaseLoc") ?? "Res").Trim('/');
            var pageResBaseLoc = string.IsNullOrEmpty(docBaseLoc) ? "../.." : $"../../{docBaseLoc}";
            var toMoveByPage = new Dictionary<string, List<XElement>>(StringComparer.Ordinal);
            foreach (var mm in docMediaContainer.Elements(Ofd + "MultiMedia").ToArray())
            {
                var id = (string?)mm.Attribute("ID");
                if (string.IsNullOrWhiteSpace(id) || sharedIds.Contains(id)) continue;
                if (refPages.TryGetValue(id, out var users) && users.Count == 1)
                {
                    var onlyPage = users.First();
                    mm.Remove();
                    docResChanged = true;
                    if (!toMoveByPage.TryGetValue(onlyPage, out var list))
                        toMoveByPage[onlyPage] = list = [];
                    list.Add(mm);
                }
            }
            if (!docMediaContainer.HasElements)
            {
                docMediaContainer.Remove();
                docResChanged = true;
            }

            foreach (var (pagePath, items) in toMoveByPage)
            {
                var pageDir = PackagePath.Directory(pagePath);
                var pageResPath = $"{pageDir}/PageRes.xml";
                var prDoc = parts.TryGetValue(pageResPath, out var existingPr)
                    ? LoadXml(existingPr)
                    : OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", pageResBaseLoc)));
                var prMedias = prDoc.Root!.Element(Ofd + "MultiMedias");
                if (prMedias is null)
                {
                    prMedias = OfdXml.Element("MultiMedias");
                    prDoc.Root!.Add(prMedias);
                }
                prMedias.Add(items);
                parts[pageResPath] = OfdXml.Serialize(prDoc);

                var pDoc = pageDocs[pagePath];
                var pRoot = pDoc.Root!;
                if (!pRoot.Elements(Ofd + "PageRes").Any(e => string.Equals(e.Value.Trim(), "PageRes.xml", StringComparison.Ordinal)))
                {
                    var contentEl = pRoot.Element(Ofd + "Content");
                    var ptrEl = OfdXml.Element("PageRes", "PageRes.xml");
                    if (contentEl is not null) contentEl.AddBeforeSelf(ptrEl);
                    else pRoot.Add(ptrEl);
                    parts[pagePath] = OfdXml.Serialize(pDoc);
                }
            }
        }

        if (pubChanged && pubXml is not null)
            parts[pubPath] = OfdXml.Serialize(pubXml);

        if (docResChanged && docResXml is not null)
        {
            if (docResXml.Root!.HasElements)
            {
                parts[docResPath] = OfdXml.Serialize(docResXml);
            }
            else
            {
                parts.Remove(docResPath);
                foreach (var ptr in commonData.Elements(Ofd + "DocumentRes").Where(e => e.Value.Trim().EndsWith("DocumentRes.xml", StringComparison.Ordinal)).ToArray())
                    ptr.Remove();
            }
        }
    }

    private static void EnsureCommonDataResPointer(XElement commonData, string tag, string value)
    {
        if (commonData.Elements(Ofd + tag).Any(e => string.Equals(e.Value.Trim(), value, StringComparison.Ordinal)))
            return;
        var newEl = OfdXml.Element(tag, value);
        var afterEl = commonData.Elements().FirstOrDefault(e =>
            tag == "PublicRes"
                ? e.Name.LocalName is "DocumentRes" or "TemplatePage" or "DefaultCS"
                : e.Name.LocalName is "TemplatePage" or "DefaultCS");
        if (afterEl is not null) afterEl.AddBeforeSelf(newEl);
        else commonData.Add(newEl);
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

    internal static byte[] LinearizeBytes(byte[] ofdBytes)
        => WriteParts(ReadAllParts(ofdBytes), linearize: true);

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

    /// <summary>
    /// Opt-in streaming ZIP64 repackaging for very large OFD-H archives (&gt;4 GB or &gt;65,535 entries).
    /// Streams entries file-to-file without buffering the entire archive in memory and emits §7.4.c
    /// external-attachment advisories for large embedded audio/video assets.
    /// </summary>
    public static IReadOnlyList<string> PackageLargeArchiveStreaming(
        string sourceOfdPath,
        string outputOfdPath,
        long largeMediaAdvisoryBytes = 10 * 1024 * 1024,
        Zip64WriteOptions? writeOptions = null,
        Zip64ReadOptions? readOptions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceOfdPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputOfdPath);
        var advisories = new List<string>();
        var tmp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputOfdPath)) ?? ".", $".ofdh-z64-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var reader = StreamingZip64Reader.Open(sourceOfdPath, readOptions))
            using (var outFs = new FileStream(tmp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var writer = new StreamingZip64Writer(outFs, writeOptions ?? new Zip64WriteOptions(ForceZip64Headers: true), leaveOpen: true))
            {
                foreach (var entry in reader.Entries)
                {
                    if (entry.UncompressedSize > largeMediaAdvisoryBytes &&
                        (entry.Name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ||
                         entry.Name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
                         entry.Name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                         entry.Name.EndsWith(".flac", StringComparison.OrdinalIgnoreCase)))
                    {
                        advisories.Add($"GB/T 48666-2026 §7.4.c advisory: large embedded media '{entry.Name}' ({entry.UncompressedSize} bytes) should prefer external attachment storage.");
                    }
                    using var src = reader.OpenEntryStream(entry.Name);
                    writer.WriteEntry(entry.Name, src);
                }
                writer.Finish();
            }
            if (File.Exists(outputOfdPath)) File.Replace(tmp, outputOfdPath, null);
            else File.Move(tmp, outputOfdPath);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        return advisories.AsReadOnly();
    }
}
