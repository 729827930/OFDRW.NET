using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

namespace Ofdrw.Tool;

public sealed record ArchiveNormalizationOptions(
    bool EnsureDocTypeOfdA = true,
    bool PruneOrphans = false,
    bool RemovePermissions = false)
{
    /// <summary>Keeps only the first DocBody in OFD.xml (SINGLE_DOC).</summary>
    public bool KeepSingleDocument { get; init; }

    /// <summary>Removes Document/Extensions declarations (EXTENSION).</summary>
    public bool RemoveExtensions { get; init; }

    /// <summary>Removes non-Goto Action elements from Document/Actions (NON_GOTO_ACTION).</summary>
    public bool RemoveNonGotoActions { get; init; }

    /// <summary>Removes non-Goto Action elements from top-level OutlineElem/Actions (OUTLINE_ACTION).</summary>
    public bool RemoveOutlineActions { get; init; }

    /// <summary>Removes Audio/Video MultiMedia declarations and drops their unreferenced payload parts (AUDIO_VIDEO).</summary>
    public bool RemoveAudioVideo { get; init; }

    /// <summary>Removes attachments whose Format is not TXT or XML (ATTACHMENT).</summary>
    public bool RemoveUnsupportedAttachments { get; init; }

    /// <summary>Removes direct non-OFD-namespace child elements on Image MultiMedia entries (IMAGE_EXTENSION).</summary>
    public bool StripImageExtensions { get; init; }

    /// <summary>Moves MultiMedias, CompositeGraphicUnits, and DrawParams from fixed PublicRes.xml into DocumentRes.xml (RESOURCE_PLACEMENT).</summary>
    public bool MoveResourcesToDocumentRes { get; init; }

    /// <summary>Sets ReadOnly=true, NoZoom=true, NoRotate=true on annotations and flattens direct PageBlock children inside Appearance (ANNOTATION).</summary>
    public bool NormalizeAnnotationFlags { get; init; }

    /// <summary>Removes the Document/Annotations declaration entirely.</summary>
    public bool RemoveAnnotations { get; init; }

    /// <summary>Sets Interpolate=false on ImageObject elements declaring Interpolate=true (IMAGE_INTERPOLATE).</summary>
    public bool DisableImageInterpolate { get; init; }

    /// <summary>Flattens PageBlock nesting deeper than 3 levels by unwrapping inner PageBlocks (PAGEBLOCK_DEPTH).</summary>
    public bool FlattenPageBlocks { get; init; }

    /// <summary>Fills missing or empty TextObject/@Size with <see cref="DefaultTextSizeMm"/> (TEXT_SIZE).</summary>
    public bool FillMissingTextSize { get; init; }

    /// <summary>Default font size in mm applied when <see cref="FillMissingTextSize"/> fills a missing Size attribute.</summary>
    public double DefaultTextSizeMm { get; init; } = 3.5;

    /// <summary>Rewrites horizontal-only scale CTM on TextObject into explicit HScale attribute (TEXT_HSCALE).</summary>
    public bool NormalizeTextHScale { get; init; }

    /// <summary>Removes degenerate zero-width or zero-height rectangular clip areas (CLIP_AREA).</summary>
    public bool NormalizeClipAreas { get; init; }

    /// <summary>Decodes BMP/GIF/TIFF image resources and re-encodes them as PNG (IMAGE_FORMAT).</summary>
    public bool ConvertUnsupportedImagesToPng { get; init; }

    /// <summary>Subsets embedded TrueType fonts based on Unicode scalars referenced by TextObjects (FONT_SUBSET).</summary>
    public bool SubsetEmbeddedFonts { get; init; }

    /// <summary>Canonicalizes ColorSpace/@Type casing to Gray/RGB/CMYK (COLOR_SPACE).</summary>
    public bool NormalizeColorSpaces { get; init; }

    /// <summary>Removes Document/VPreferences declarations.</summary>
    public bool StripViewPreferences { get; init; }

    /// <summary>Preset enabling all safe OFD-A archive normalization and repair handlers.</summary>
    public static ArchiveNormalizationOptions OfdAStrict => new(
        EnsureDocTypeOfdA: true,
        PruneOrphans: true,
        RemovePermissions: true)
    {
        KeepSingleDocument = true,
        RemoveExtensions = true,
        RemoveNonGotoActions = true,
        RemoveOutlineActions = true,
        RemoveAudioVideo = true,
        RemoveUnsupportedAttachments = true,
        StripImageExtensions = true,
        MoveResourcesToDocumentRes = true,
        NormalizeAnnotationFlags = true,
        DisableImageInterpolate = true,
        FlattenPageBlocks = true,
        FillMissingTextSize = true,
        NormalizeTextHScale = true,
        NormalizeClipAreas = true,
        ConvertUnsupportedImagesToPng = true,
        SubsetEmbeddedFonts = true,
        NormalizeColorSpaces = true
    };
}

public sealed record ArchiveNormalizationResult(
    byte[] PackageBytes,
    ArchivePreflightReport BeforeReport,
    ArchivePreflightReport AfterReport,
    IReadOnlyList<string> AppliedActions);

/// <summary>Bounded non-cryptographic OFD archive normalizer addressing pinpointed
/// OfdArchivePreflight metadata/structure/resource/media/font issues (DocType="OFD-A",
/// optional single-doc, permissions, extensions, actions, audio/video, attachments,
/// resource placement, annotation flags, PageBlock flattening, text size/HScale,
/// clip normalization, BMP/GIF/TIFF→PNG, TTF subsetting, orphan pruning, and
/// deterministic PortableZip repack). Refuses signed OFDs because rewriting parts
/// invalidates existing signatures.</summary>
public static class OfdArchiveNormalizer
{
    private const long MaxPartCopyBytes = 64 * 1024 * 1024;
    private static readonly XNamespace Ofd = OfdXml.Namespace;

    public static ArchiveNormalizationResult Normalize(
        ReadOnlySpan<byte> sourceBytes,
        ArchiveNormalizationOptions? options = null,
        ArchiveCheckLimits? limits = null,
        PackageLimits? packageLimits = null)
    {
        options ??= new ArchiveNormalizationOptions();
        limits ??= new ArchiveCheckLimits();

        using var reader = OfdReader.Open(new MemoryStream(sourceBytes.ToArray()), packageLimits);
        var xmlCache = new Dictionary<string, XDocument>(StringComparer.Ordinal);
        var dirtyXml = new HashSet<string>(StringComparer.Ordinal);
        var extraParts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var removedParts = new HashSet<string>(StringComparer.Ordinal);
        var actions = new List<string>();

        XDocument GetXml(string part)
        {
            if (!xmlCache.TryGetValue(part, out var doc))
            {
                doc = reader.ReadXmlPart(part);
                xmlCache[part] = doc;
            }
            return doc;
        }
        void MarkDirty(string part) => dirtyXml.Add(part);

        bool PartExists(string part)
            => !removedParts.Contains(part) && (extraParts.ContainsKey(part) || xmlCache.ContainsKey(part) || reader.Parts.Contains(part));

        byte[] ReadPartBytes(string part)
            => extraParts.TryGetValue(part, out var upd) ? upd : reader.ReadPart(part, MaxPartCopyBytes);

        var ofdDoc = GetXml("OFD.xml");
        var root = ofdDoc.Root ?? throw new InvalidDataException("Missing OFD.xml root.");
        if (root.Name != Ofd + "OFD")
            throw new NotSupportedException("Archive normalization requires standard OFD namespace root.");

        var bodies = root.Elements(Ofd + "DocBody").ToArray();
        if (bodies.Length is < 1 or > 64)
            throw new InvalidDataException("Archive normalization requires 1..64 declared DocBody elements.");
        if (bodies.Any(b => b.Element(Ofd + "Signatures") != null))
            throw new NotSupportedException("Archive normalization refuses signed OFD packages because rewriting parts invalidates signatures.");

        var beforeReport = OfdArchivePreflight.Check(reader, limits: limits);
        var docRoot = bodies[0].Element(Ofd + "DocRoot")?.Value;
        if (string.IsNullOrWhiteSpace(docRoot))
            throw new InvalidDataException("Default DocBody missing DocRoot.");
        var normalizedDocRoot = PackagePath.Resolve("", docRoot.TrimStart('/'));
        var docDir = PackagePath.Directory(normalizedDocRoot);

        // 1. DOC_TYPE
        if (options.EnsureDocTypeOfdA)
        {
            var docTypeAttr = root.Attribute("DocType")?.Value;
            if (!string.Equals(docTypeAttr, "OFD-A", StringComparison.Ordinal))
            {
                root.SetAttributeValue("DocType", "OFD-A");
                MarkDirty("OFD.xml");
                actions.Add("Set OFD/@DocType=OFD-A");
            }
        }

        // 2. SINGLE_DOC
        if (options.KeepSingleDocument && bodies.Length > 1)
        {
            for (var i = 1; i < bodies.Length; i++) bodies[i].Remove();
            MarkDirty("OFD.xml");
            actions.Add($"Removed {bodies.Length - 1} extra DocBody element(s)");
        }

        var docXml = GetXml(normalizedDocRoot);
        var docEl = docXml.Root ?? throw new InvalidDataException("Missing Document.xml root.");

        // 3. PERMISSION
        if (options.RemovePermissions)
        {
            var perms = docEl.Elements(Ofd + "Permissions").ToArray();
            if (perms.Length > 0)
            {
                foreach (var p in perms) p.Remove();
                MarkDirty(normalizedDocRoot);
                actions.Add($"Removed Permissions from {normalizedDocRoot}");
            }
        }

        // 4. EXTENSION
        if (options.RemoveExtensions)
        {
            var exts = docEl.Elements(Ofd + "Extensions").ToArray();
            if (exts.Length > 0)
            {
                foreach (var e in exts) e.Remove();
                MarkDirty(normalizedDocRoot);
                actions.Add($"Removed Extensions from {normalizedDocRoot}");
            }
        }

        // 5. VPreferences (optional)
        if (options.StripViewPreferences)
        {
            var vps = docEl.Elements(Ofd + "VPreferences").ToArray();
            if (vps.Length > 0)
            {
                foreach (var v in vps) v.Remove();
                MarkDirty(normalizedDocRoot);
                actions.Add($"Removed VPreferences from {normalizedDocRoot}");
            }
        }

        // 6. NON_GOTO_ACTION
        if (options.RemoveNonGotoActions)
        {
            var removed = RemoveNonGotoFromActionsContainer(docEl);
            if (removed > 0)
            {
                MarkDirty(normalizedDocRoot);
                actions.Add($"Removed {removed} non-Goto document action(s)");
            }
        }

        // 7. OUTLINE_ACTION
        if (options.RemoveOutlineActions)
        {
            var removed = 0;
            var outlines = docEl.Element(Ofd + "Outlines");
            if (outlines != null)
            {
                foreach (var outline in outlines.Elements(Ofd + "OutlineElem"))
                    removed += RemoveNonGotoFromActionsContainer(outline);
            }
            if (removed > 0)
            {
                MarkDirty(normalizedDocRoot);
                actions.Add($"Removed {removed} non-Goto outline action(s)");
            }
        }

        // 8. ATTACHMENT
        if (options.RemoveUnsupportedAttachments)
        {
            var attPtr = docEl.Element(Ofd + "Attachments");
            if (attPtr != null && !string.IsNullOrWhiteSpace(attPtr.Value))
            {
                var attIndexPart = PackagePath.Resolve(docDir, attPtr.Value.Trim());
                if (PartExists(attIndexPart))
                {
                    var attDoc = GetXml(attIndexPart);
                    var attRoot = attDoc.Root;
                    if (attRoot != null)
                    {
                        var entries = attRoot.Elements(Ofd + "Attachment").ToArray();
                        var removedCount = 0;
                        foreach (var entry in entries)
                        {
                            var fmt = (string?)entry.Attribute("Format");
                            if (fmt is null || !(fmt.Equals("TXT", StringComparison.OrdinalIgnoreCase) || fmt.Equals("XML", StringComparison.OrdinalIgnoreCase)))
                            {
                                var loc = entry.Element(Ofd + "FileLoc")?.Value;
                                if (!string.IsNullOrWhiteSpace(loc))
                                {
                                    var target = PackagePath.Resolve(PackagePath.Directory(attIndexPart), loc.Trim());
                                    if (PartExists(target)) removedParts.Add(target);
                                }
                                entry.Remove();
                                removedCount++;
                            }
                        }
                        if (removedCount > 0)
                        {
                            if (!attRoot.Elements(Ofd + "Attachment").Any())
                            {
                                attPtr.Remove();
                                removedParts.Add(attIndexPart);
                                dirtyXml.Remove(attIndexPart);
                                MarkDirty(normalizedDocRoot);
                            }
                            else
                            {
                                MarkDirty(attIndexPart);
                            }
                            actions.Add($"Removed {removedCount} unsupported attachment(s)");
                        }
                    }
                }
            }
        }

        // 9. Annotations (full remove or flag normalize)
        if (options.RemoveAnnotations)
        {
            var annPtr = docEl.Element(Ofd + "Annotations");
            if (annPtr != null)
            {
                annPtr.Remove();
                MarkDirty(normalizedDocRoot);
                actions.Add($"Removed Annotations pointer from {normalizedDocRoot}");
            }
        }
        else if (options.NormalizeAnnotationFlags)
        {
            var annPtr = docEl.Element(Ofd + "Annotations");
            if (annPtr != null && !string.IsNullOrWhiteSpace(annPtr.Value))
            {
                var annIndexPart = PackagePath.Resolve(docDir, annPtr.Value.Trim());
                if (PartExists(annIndexPart))
                {
                    var annIndex = GetXml(annIndexPart).Root;
                    var touchedPages = 0;
                    if (annIndex != null)
                    {
                        var indexDir = PackagePath.Directory(annIndexPart);
                        foreach (var row in annIndex.Elements(Ofd + "Page"))
                        {
                            var fileLoc = row.Element(Ofd + "FileLoc")?.Value;
                            if (string.IsNullOrWhiteSpace(fileLoc)) continue;
                            var pageAnnPart = PackagePath.Resolve(indexDir, fileLoc.Trim());
                            if (!PartExists(pageAnnPart)) continue;
                            var pageAnnRoot = GetXml(pageAnnPart).Root;
                            if (pageAnnRoot is null) continue;
                            var changed = false;
                            foreach (var annot in pageAnnRoot.Elements(Ofd + "Annot"))
                            {
                                foreach (var flag in new[] { "ReadOnly", "NoZoom", "NoRotate" })
                                {
                                    var cur = (string?)annot.Attribute(flag);
                                    if (!string.Equals(cur, "true", StringComparison.OrdinalIgnoreCase))
                                    {
                                        annot.SetAttributeValue(flag, "true");
                                        changed = true;
                                    }
                                }
                                var appearance = annot.Element(Ofd + "Appearance");
                                if (appearance != null)
                                {
                                    var directBlocks = appearance.Elements(Ofd + "PageBlock").ToArray();
                                    foreach (var pb in directBlocks)
                                    {
                                        pb.ReplaceWith(pb.Elements());
                                        changed = true;
                                    }
                                }
                            }
                            if (changed)
                            {
                                MarkDirty(pageAnnPart);
                                touchedPages++;
                            }
                        }
                    }
                    if (touchedPages > 0)
                        actions.Add($"Normalized annotation flags/appearance on {touchedPages} annotation page(s)");
                }
            }
        }

        // Helper to collect declared common resource parts.
        var commonData = docEl.Element(Ofd + "CommonData");
        List<string> GetCommonResourceParts()
        {
            var list = new List<string>();
            if (commonData is null) return list;
            foreach (var r in commonData.Elements().Where(e => e.Name == Ofd + "PublicRes" || e.Name == Ofd + "DocumentRes"))
            {
                if (string.IsNullOrWhiteSpace(r.Value)) continue;
                var part = PackagePath.Resolve(docDir, r.Value.Trim());
                if (PartExists(part) && !list.Contains(part, StringComparer.Ordinal))
                    list.Add(part);
            }
            return list;
        }

        // 10. RESOURCE_PLACEMENT: move MultiMedias / CompositeGraphicUnits / DrawParams from fixed PublicRes.xml to DocumentRes.xml
        if (options.MoveResourcesToDocumentRes && commonData != null)
        {
            var fixedPublic = PackagePath.Resolve(docDir, "PublicRes.xml");
            if (PartExists(fixedPublic))
            {
                var pubDoc = GetXml(fixedPublic);
                var pubRoot = pubDoc.Root;
                if (pubRoot != null)
                {
                    var moveGroups = new[] { "MultiMedias", "CompositeGraphicUnits", "DrawParams" };
                    var toMove = moveGroups.Select(g => pubRoot.Element(Ofd + g)).Where(e => e != null && e.HasElements).ToArray();
                    if (toMove.Length > 0)
                    {
                        var docResPtr = commonData.Element(Ofd + "DocumentRes");
                        var docResRel = docResPtr?.Value?.Trim();
                        var docResPart = !string.IsNullOrEmpty(docResRel)
                            ? PackagePath.Resolve(docDir, docResRel)
                            : PackagePath.Resolve(docDir, "DocumentRes.xml");

                        XDocument docResDoc;
                        if (PartExists(docResPart))
                        {
                            docResDoc = GetXml(docResPart);
                        }
                        else
                        {
                            docResDoc = OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", "Res")));
                            xmlCache[docResPart] = docResDoc;
                            if (docResPtr is null)
                            {
                                var relFromDoc = string.IsNullOrEmpty(docDir) ? docResPart : docResPart[(docDir.Length + 1)..];
                                commonData.Add(OfdXml.Element("DocumentRes", relFromDoc));
                                MarkDirty(normalizedDocRoot);
                            }
                        }
                        var docResRoot = docResDoc.Root!;
                        var pubBase = ResolveResourceBase(fixedPublic, pubRoot);
                        var dstBase = ResolveResourceBase(docResPart, docResRoot);

                        var movedCount = 0;
                        foreach (var grp in toMove)
                        {
                            if (grp is null) continue;
                            var dstGrp = docResRoot.Element(grp.Name);
                            if (dstGrp is null)
                            {
                                dstGrp = new XElement(grp.Name);
                                docResRoot.Add(dstGrp);
                            }
                            foreach (var item in grp.Elements().ToArray())
                            {
                                if (item.Name == Ofd + "MultiMedia")
                                {
                                    var mf = item.Element(Ofd + "MediaFile");
                                    if (mf != null && !string.IsNullOrWhiteSpace(mf.Value))
                                    {
                                        var absMedia = PackagePath.Resolve(pubBase, mf.Value.Trim());
                                        mf.Value = MakeRelative(dstBase, absMedia);
                                    }
                                }
                                item.Remove();
                                dstGrp.Add(item);
                                movedCount++;
                            }
                            if (!grp.HasElements) grp.Remove();
                        }
                        MarkDirty(fixedPublic);
                        MarkDirty(docResPart);
                        actions.Add($"Moved {movedCount} resource item(s) from PublicRes.xml to DocumentRes.xml");
                    }
                }
            }
        }

        // 11. AUDIO_VIDEO, IMAGE_EXTENSION, COLOR_SPACE
        var resParts = GetCommonResourceParts();
        var avRemoved = 0;
        var extRemoved = 0;
        var csFixed = 0;
        foreach (var resPart in resParts)
        {
            var resRoot = GetXml(resPart).Root;
            if (resRoot is null) continue;
            var resBase = ResolveResourceBase(resPart, resRoot);
            var changed = false;

            if (options.RemoveAudioVideo)
            {
                foreach (var medias in resRoot.Elements(Ofd + "MultiMedias").ToArray())
                {
                    foreach (var m in medias.Elements(Ofd + "MultiMedia").ToArray())
                    {
                        var type = (string?)m.Attribute("Type") ?? "Image";
                        if (type.Equals("Audio", StringComparison.OrdinalIgnoreCase) || type.Equals("Video", StringComparison.OrdinalIgnoreCase))
                        {
                            var mf = m.Element(Ofd + "MediaFile")?.Value;
                            if (!string.IsNullOrWhiteSpace(mf))
                            {
                                var target = PackagePath.Resolve(resBase, mf.Trim());
                                if (PartExists(target)) removedParts.Add(target);
                            }
                            m.Remove();
                            avRemoved++;
                            changed = true;
                        }
                    }
                    if (!medias.HasElements) medias.Remove();
                }
            }

            if (options.StripImageExtensions)
            {
                foreach (var medias in resRoot.Elements(Ofd + "MultiMedias"))
                {
                    foreach (var m in medias.Elements(Ofd + "MultiMedia"))
                    {
                        var type = (string?)m.Attribute("Type") ?? "Image";
                        if (!type.Equals("Image", StringComparison.OrdinalIgnoreCase)) continue;
                        var foreign = m.Elements().Where(e => e.Name.Namespace != Ofd).ToArray();
                        if (foreign.Length > 0)
                        {
                            foreach (var f in foreign) f.Remove();
                            extRemoved += foreign.Length;
                            changed = true;
                        }
                    }
                }
            }

            if (options.NormalizeColorSpaces)
            {
                foreach (var group in resRoot.Elements(Ofd + "ColorSpaces"))
                {
                    foreach (var cs in group.Elements(Ofd + "ColorSpace"))
                    {
                        var raw = ((string?)cs.Attribute("Type") ?? "").Trim();
                        var canonical = raw.ToUpperInvariant() switch
                        {
                            "GRAY" => "Gray",
                            "RGB" => "RGB",
                            "CMYK" => "CMYK",
                            _ => null
                        };
                        if (canonical != null && !string.Equals(raw, canonical, StringComparison.Ordinal))
                        {
                            cs.SetAttributeValue("Type", canonical);
                            csFixed++;
                            changed = true;
                        }
                    }
                }
            }

            if (changed) MarkDirty(resPart);
        }
        if (avRemoved > 0) actions.Add($"Removed {avRemoved} Audio/Video MultiMedia declaration(s)");
        if (extRemoved > 0) actions.Add($"Stripped {extRemoved} non-OFD image extension element(s)");
        if (csFixed > 0) actions.Add($"Canonicalized {csFixed} ColorSpace/@Type attribute(s)");

        // 12. IMAGE_FORMAT: Convert BMP/GIF/TIFF -> PNG
        if (options.ConvertUnsupportedImagesToPng)
        {
            var converted = 0;
            foreach (var resPart in resParts)
            {
                var resRoot = GetXml(resPart).Root;
                if (resRoot is null) continue;
                var resBase = ResolveResourceBase(resPart, resRoot);
                var changed = false;
                foreach (var medias in resRoot.Elements(Ofd + "MultiMedias"))
                {
                    foreach (var m in medias.Elements(Ofd + "MultiMedia"))
                    {
                        var type = (string?)m.Attribute("Type") ?? "Image";
                        if (!type.Equals("Image", StringComparison.OrdinalIgnoreCase)) continue;
                        var mf = m.Element(Ofd + "MediaFile");
                        if (mf is null || string.IsNullOrWhiteSpace(mf.Value)) continue;
                        var srcPart = PackagePath.Resolve(resBase, mf.Value.Trim());
                        if (!PartExists(srcPart)) continue;
                        var rawBytes = ReadPartBytes(srcPart);
                        var pngBytes = TryConvertToPng(rawBytes);
                        if (pngBytes is null) continue;

                        var newPart = ChangePartExtensionToPng(srcPart, PartExists);
                        extraParts[newPart] = pngBytes;
                        removedParts.Add(srcPart);
                        mf.Value = MakeRelative(resBase, newPart);
                        m.SetAttributeValue("Format", "PNG");
                        converted++;
                        changed = true;
                    }
                }
                if (changed) MarkDirty(resPart);
            }
            if (converted > 0) actions.Add($"Converted {converted} BMP/GIF/TIFF image(s) to PNG");
        }

        // 13. Physical page graphics repairs: PAGEBLOCK_DEPTH, TEXT_SIZE, TEXT_HSCALE, IMAGE_INTERPOLATE, CLIP_AREA
        var pagesEl = docEl.Element(Ofd + "Pages");
        var pageParts = new List<string>();
        if (pagesEl != null)
        {
            foreach (var p in pagesEl.Elements(Ofd + "Page"))
            {
                var baseLoc = (string?)p.Attribute("BaseLoc");
                if (string.IsNullOrWhiteSpace(baseLoc)) continue;
                var part = PackagePath.Resolve(docDir, baseLoc.Trim());
                if (PartExists(part) && !pageParts.Contains(part, StringComparer.Ordinal))
                    pageParts.Add(part);
            }
        }

        var needPageWalk = options.FlattenPageBlocks
            || options.FillMissingTextSize
            || options.NormalizeTextHScale
            || options.DisableImageInterpolate
            || options.NormalizeClipAreas;

        if (needPageWalk)
        {
            if (options.FillMissingTextSize && (!double.IsFinite(options.DefaultTextSizeMm) || options.DefaultTextSizeMm <= 0))
                throw new ArgumentOutOfRangeException(nameof(options), "DefaultTextSizeMm must be positive and finite.");

            int flattened = 0, filledSize = 0, fixedHScale = 0, disabledInterp = 0, fixedClips = 0;
            foreach (var pagePart in pageParts)
            {
                var pageRoot = GetXml(pagePart).Root;
                if (pageRoot is null) continue;
                var changed = false;

                if (options.FlattenPageBlocks)
                {
                    var n = FlattenDeepPageBlocks(pageRoot);
                    if (n > 0) { flattened += n; changed = true; }
                }

                if (options.DisableImageInterpolate)
                {
                    foreach (var img in pageRoot.Descendants(Ofd + "ImageObject"))
                    {
                        if (string.Equals((string?)img.Attribute("Interpolate"), "true", StringComparison.OrdinalIgnoreCase))
                        {
                            img.SetAttributeValue("Interpolate", "false");
                            disabledInterp++;
                            changed = true;
                        }
                    }
                }

                if (options.FillMissingTextSize)
                {
                    var sizeStr = OfdXml.Number(options.DefaultTextSizeMm);
                    foreach (var txt in pageRoot.Descendants(Ofd + "TextObject"))
                    {
                        if (string.IsNullOrEmpty((string?)txt.Attribute("Size")))
                        {
                            txt.SetAttributeValue("Size", sizeStr);
                            filledSize++;
                            changed = true;
                        }
                    }
                }

                if (options.NormalizeTextHScale)
                {
                    foreach (var txt in pageRoot.Descendants(Ofd + "TextObject"))
                    {
                        var ctmRaw = (string?)txt.Attribute("CTM");
                        if (string.IsNullOrEmpty(ctmRaw) || !string.IsNullOrEmpty((string?)txt.Attribute("HScale"))) continue;
                        if (TryParseCtm(ctmRaw, out var m)
                            && Math.Abs(m[1]) < 1e-6
                            && Math.Abs(m[2]) < 1e-6
                            && Math.Abs(m[3] - 1) < 1e-6
                            && Math.Abs(m[0] - 1) > 1e-6
                            && m[0] > 0)
                        {
                            txt.SetAttributeValue("HScale", OfdXml.Number(m[0]));
                            if (Math.Abs(m[4]) < 1e-12 && Math.Abs(m[5]) < 1e-12)
                                txt.Attribute("CTM")?.Remove();
                            else
                                txt.SetAttributeValue("CTM", $"1 0 0 1 {OfdXml.Number(m[4])} {OfdXml.Number(m[5])}");
                            fixedHScale++;
                            changed = true;
                        }
                    }
                }

                if (options.NormalizeClipAreas)
                {
                    var n = RemoveDegenerateClips(pageRoot);
                    if (n > 0) { fixedClips += n; changed = true; }
                }

                if (changed) MarkDirty(pagePart);
            }
            if (flattened > 0) actions.Add($"Flattened {flattened} deeply nested PageBlock(s)");
            if (disabledInterp > 0) actions.Add($"Set Interpolate=false on {disabledInterp} ImageObject(s)");
            if (filledSize > 0) actions.Add($"Filled missing Size on {filledSize} TextObject(s)");
            if (fixedHScale > 0) actions.Add($"Normalized horizontal-scale CTM to HScale on {fixedHScale} TextObject(s)");
            if (fixedClips > 0) actions.Add($"Removed {fixedClips} degenerate zero-area clip(s)");
        }

        // 14. FONT_SUBSET: subset embedded TrueType fonts based on TextObject usage
        if (options.SubsetEmbeddedFonts)
        {
            var usedCodePointsByFont = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
            var scanParts = new List<string>(pageParts);
            if (commonData != null)
            {
                foreach (var tpl in commonData.Elements(Ofd + "TemplatePage"))
                {
                    var bl = (string?)tpl.Attribute("BaseLoc");
                    if (string.IsNullOrWhiteSpace(bl)) continue;
                    var tp = PackagePath.Resolve(docDir, bl.Trim());
                    if (PartExists(tp) && !scanParts.Contains(tp, StringComparer.Ordinal))
                        scanParts.Add(tp);
                }
            }
            foreach (var part in scanParts)
            {
                var pRoot = GetXml(part).Root;
                if (pRoot is null) continue;
                foreach (var txt in pRoot.Descendants(Ofd + "TextObject"))
                {
                    var fid = (string?)txt.Attribute("Font");
                    if (string.IsNullOrWhiteSpace(fid)) continue;
                    if (!usedCodePointsByFont.TryGetValue(fid, out var set))
                    {
                        set = [];
                        usedCodePointsByFont[fid] = set;
                    }
                    foreach (var tc in txt.Elements(Ofd + "TextCode"))
                        foreach (var rune in tc.Value.EnumerateRunes())
                            set.Add(rune.Value);
                }
            }

            var subsettedCount = 0;
            foreach (var resPart in resParts)
            {
                var resRoot = GetXml(resPart).Root;
                if (resRoot is null) continue;
                var resBase = ResolveResourceBase(resPart, resRoot);
                foreach (var fonts in resRoot.Elements(Ofd + "Fonts"))
                {
                    foreach (var fontEl in fonts.Elements(Ofd + "Font"))
                    {
                        var fid = (string?)fontEl.Attribute("ID");
                        var ff = fontEl.Element(Ofd + "FontFile")?.Value;
                        if (string.IsNullOrWhiteSpace(fid) || string.IsNullOrWhiteSpace(ff)) continue;
                        if (!usedCodePointsByFont.TryGetValue(fid, out var cps) || cps.Count == 0) continue;
                        var fontPart = PackagePath.Resolve(resBase, ff.Trim());
                        if (!PartExists(fontPart)) continue;
                        var fontBytes = ReadPartBytes(fontPart);
                        try
                        {
                            var sfnt = SfntFont.Load(fontBytes);
                            var usedGids = new HashSet<ushort> { 0 };
                            foreach (var cp in cps)
                            {
                                var gid = sfnt.GetGlyphId(cp);
                                if (gid > 0 && gid <= ushort.MaxValue) usedGids.Add((ushort)gid);
                            }
                            var subset = TtfSubsetter.Subset(fontBytes, usedGids).FontBytes;
                            if (subset.Length < fontBytes.Length)
                            {
                                extraParts[fontPart] = subset;
                                subsettedCount++;
                            }
                        }
                        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException)
                        {
                            // Keep non-TTF/CFF or unparseable fonts untouched.
                        }
                    }
                }
            }
            if (subsettedCount > 0) actions.Add($"Subsetted {subsettedCount} embedded TrueType font(s)");
        }

        // Serialize all mutated XML parts (unless explicitly removed).
        foreach (var part in dirtyXml)
        {
            if (removedParts.Contains(part)) continue;
            if (xmlCache.TryGetValue(part, out var xdoc))
                extraParts[part] = OfdXml.Serialize(xdoc);
        }

        // 15. Optional orphan pruning using updated package snapshot before final write.
        var orphanSet = new HashSet<string>(StringComparer.Ordinal);
        if (options.PruneOrphans)
        {
            using var midMs = new MemoryStream();
            WritePackage(reader, extraParts, removedParts, orphanSet, midMs);
            using var midReader = OfdReader.Open(new MemoryStream(midMs.ToArray(), writable: false), packageLimits);
            var midReport = OfdArchivePreflight.Check(midReader, ["REFERENCE_CLOSURE"], limits);
            var closure = midReport.Rules.FirstOrDefault(r => r.Rule == "REFERENCE_CLOSURE");
            if (closure != null)
            {
                foreach (var issue in closure.Issues)
                {
                    if (issue.Severity == ArchiveIssueSeverity.Warn
                        && !string.IsNullOrWhiteSpace(issue.Location)
                        && !string.Equals(issue.Location, "OFD.xml", StringComparison.Ordinal))
                    {
                        var normLoc = PackagePath.Resolve("", issue.Location.TrimStart('/'));
                        orphanSet.Add(normLoc);
                    }
                }
            }
            if (orphanSet.Count > 0)
                actions.Add($"Pruned {orphanSet.Count} unreferenced orphan part(s)");
        }

        using var outMs = new MemoryStream();
        WritePackage(reader, extraParts, removedParts, orphanSet, outMs);
        var normalizedBytes = outMs.ToArray();
        if (actions.Count == 0)
            actions.Add("Repacked deterministically via PortableZip");

        using var afterReader = OfdReader.Open(new MemoryStream(normalizedBytes), packageLimits);
        var afterReport = OfdArchivePreflight.Check(afterReader, limits: limits);
        return new ArchiveNormalizationResult(normalizedBytes, beforeReport, afterReport, Array.AsReadOnly(actions.ToArray()));
    }

    public static ArchiveNormalizationResult NormalizeFile(
        string inputPath,
        string outputPath,
        ArchiveNormalizationOptions? options = null,
        ArchiveCheckLimits? limits = null,
        PackageLimits? packageLimits = null,
        bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(inputPath)) throw new ArgumentException("Input path required.", nameof(inputPath));
        if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Output path required.", nameof(outputPath));
        var dest = Path.GetFullPath(outputPath);
        if (!overwrite && (File.Exists(dest) || Directory.Exists(dest)))
            throw new IOException("Normalized archive output target already exists.");
        var srcBytes = File.ReadAllBytes(inputPath);
        var result = Normalize(srcBytes, options, limits, packageLimits);
        var tmp = Path.Combine(Path.GetDirectoryName(dest)!, $".{Path.GetFileName(dest)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(tmp, result.PackageBytes);
            if (overwrite && File.Exists(dest))
                File.Replace(tmp, dest, null);
            else
                File.Move(tmp, dest);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        return result;
    }

    private static void WritePackage(
        OfdReader reader,
        Dictionary<string, byte[]> extraParts,
        HashSet<string> removedParts,
        HashSet<string> orphanSet,
        Stream destination)
    {
        var builder = new OfdPackageBuilder();
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in reader.Parts)
        {
            if (removedParts.Contains(part) || orphanSet.Contains(part)) continue;
            var payload = extraParts.TryGetValue(part, out var updated)
                ? updated
                : reader.ReadPart(part, MaxPartCopyBytes);
            builder.AddPart(part, payload);
            written.Add(part);
        }
        foreach (var (part, bytes) in extraParts)
        {
            if (written.Contains(part) || removedParts.Contains(part) || orphanSet.Contains(part)) continue;
            builder.AddPart(part, bytes);
        }
        builder.Write(destination);
    }

    private static int RemoveNonGotoFromActionsContainer(XElement parent)
    {
        var container = parent.Element(Ofd + "Actions");
        if (container is null) return 0;
        var removed = 0;
        foreach (var action in container.Elements(Ofd + "Action").ToArray())
        {
            var ops = action.Elements().ToArray();
            if (ops.Length == 1 && ops[0].Name != Ofd + "Goto")
            {
                action.Remove();
                removed++;
            }
        }
        if (!container.HasElements) container.Remove();
        return removed;
    }

    private static int FlattenDeepPageBlocks(XElement pageRoot)
    {
        var count = 0;
        var changed = true;
        while (changed)
        {
            changed = false;
            var roots = new List<XElement>();
            foreach (var child in pageRoot.Elements())
            {
                if (child.Name == Ofd + "Content")
                    foreach (var layer in child.Elements(Ofd + "Layer"))
                        roots.AddRange(layer.Elements(Ofd + "PageBlock"));
                else if (child.Name == Ofd + "PageBlock")
                    roots.Add(child);
            }
            var stack = new Stack<(XElement Block, int Depth)>();
            foreach (var r in roots) stack.Push((r, 1));
            while (stack.TryPop(out var item))
            {
                if (item.Depth >= 4)
                {
                    item.Block.ReplaceWith(item.Block.Elements());
                    count++;
                    changed = true;
                    break;
                }
                foreach (var childPb in item.Block.Elements(Ofd + "PageBlock"))
                    stack.Push((childPb, item.Depth + 1));
            }
        }
        return count;
    }

    private static int RemoveDegenerateClips(XElement pageRoot)
    {
        var removed = 0;
        foreach (var clips in pageRoot.Descendants(Ofd + "Clips").ToArray())
        {
            foreach (var clip in clips.Elements(Ofd + "Clip").ToArray())
            {
                foreach (var area in clip.Elements(Ofd + "Area").ToArray())
                {
                    var path = area.Element(Ofd + "Path");
                    var data = path?.Element(Ofd + "AbbreviatedData")?.Value;
                    if (string.IsNullOrWhiteSpace(data)) continue;
                    try
                    {
                        var parsed = PathData.Parse(data);
                        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
                        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
                        foreach (var cmd in parsed.Commands)
                        {
                            for (var i = 0; i + 1 < cmd.Operands.Count; i += 2)
                            {
                                var x = cmd.Operands[i];
                                var y = cmd.Operands[i + 1];
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                        if (double.IsFinite(minX) && (Math.Abs(maxX - minX) == 0 || Math.Abs(maxY - minY) == 0))
                        {
                            area.Remove();
                            removed++;
                        }
                    }
                    catch (FormatException) { }
                }
                if (!clip.HasElements) clip.Remove();
            }
            if (!clips.HasElements) clips.Remove();
        }
        return removed;
    }

    private static bool TryParseCtm(string raw, out double[] values)
    {
        values = [];
        if (raw.Length > 1024 || raw.Any(ch => ch > 127)) return false;
        var parts = raw.Split([' ', '\t', '\r', '\n', '\f', '\v'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 6) return false;
        var parsed = new double[6];
        for (var i = 0; i < 6; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed[i]) || !double.IsFinite(parsed[i]))
                return false;
        values = parsed;
        return true;
    }

    private static string ResolveResourceBase(string resPart, XElement resRoot)
    {
        var basis = PackagePath.Directory(resPart);
        var raw = (string?)resRoot.Attribute("BaseLoc");
        if (raw is null) return basis;
        if (raw == "/") return "";
        return raw.Length == 0 ? basis : PackagePath.Resolve(basis, raw.TrimEnd('/'));
    }

    private static string MakeRelative(string baseDir, string fullPart)
    {
        if (string.IsNullOrEmpty(baseDir)) return fullPart;
        var prefix = baseDir.TrimEnd('/') + "/";
        if (fullPart.StartsWith(prefix, StringComparison.Ordinal))
            return fullPart[prefix.Length..];
        var baseSegs = baseDir.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var fullSegs = fullPart.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var common = 0;
        while (common < baseSegs.Length && common < fullSegs.Length && string.Equals(baseSegs[common], fullSegs[common], StringComparison.Ordinal))
            common++;
        var ups = Enumerable.Repeat("..", baseSegs.Length - common);
        return string.Join('/', ups.Concat(fullSegs.Skip(common)));
    }

    private static string ChangePartExtensionToPng(string srcPart, Func<string, bool> exists)
    {
        var dir = PackagePath.Directory(srcPart);
        var file = Path.GetFileNameWithoutExtension(srcPart);
        var candidate = string.IsNullOrEmpty(dir) ? $"{file}.png" : $"{dir}/{file}.png";
        var idx = 1;
        while (exists(candidate))
            candidate = string.IsNullOrEmpty(dir) ? $"{file}-{idx++}.png" : $"{dir}/{file}-{idx++}.png";
        return candidate;
    }

    private static byte[]? TryConvertToPng(byte[] bytes)
    {
        if (bytes.Length < 4) return null;
        string fmt;
        try { fmt = EncodedImageFormat.Detect(bytes); }
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException) { return null; }

        try
        {
            return fmt switch
            {
                "BMP" => EncodeBmp(BmpDecoder.Decode(bytes)),
                "GIF" => EncodeGif(GifDecoder.Decode(bytes)),
                "TIFF" => EncodeTiff(TiffDecoder.Decode(bytes)),
                _ => null
            };
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException)
        {
            return null;
        }

        static byte[] EncodeBmp(BmpDecodedImage img) => PngEncoder.EncodeRgba(img.Width, img.Height, img.Rgba);
        static byte[] EncodeGif(GifDecodedImage img) => PngEncoder.EncodeRgba(img.Width, img.Height, img.Rgba);
        static byte[] EncodeTiff(TiffDecodedImage img) => PngEncoder.EncodeRgba(img.Width, img.Height, img.Rgba);
    }
}
