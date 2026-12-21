using System.IO.Compression;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

namespace Ofdrw.Medical;

/// <summary>
/// Clause-by-clause read-only compliance evaluator for GB/T 48666-2026 (OFD-H).
/// Checks 20 concrete medical/archive clauses alongside base GB/T 42133 reference closure rules.
/// </summary>
public static class OfdHValidator
{
    public const string StandardId = "GB/T 48666-2026 (OFD-H)";
    private static readonly XNamespace Ofd = OfdXml.Namespace;

    private const long MaxDeepMediaInspectionBytes = 16L * 1024 * 1024;

    /// <summary>Validates an OFD-H package against GB/T 48666-2026 clauses using default byte-level media inspection.</summary>
    public static OfdHValidationReport Validate(byte[] ofdBytes, OfdTrustVerificationOptions? trust = null, long mediaThresholdBytes = OfdHAttachmentSpec.DefaultEmbeddedSizeLimitBytes)
        => Validate(ofdBytes, new OfdHValidationOptions { Trust = trust, MediaThresholdBytes = mediaThresholdBytes });

    /// <summary>Validates an OFD-H package using explicit <see cref="OfdHValidationOptions"/> including optional pluggable medical schema validators.</summary>
    public static OfdHValidationReport Validate(byte[] ofdBytes, OfdHValidationOptions options)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        ArgumentNullException.ThrowIfNull(options);
        var trust = options.Trust;
        var mediaThresholdBytes = options.MediaThresholdBytes;
        var clauses = new List<OfdHClauseResult>();
        string? detectedDocType = null;
        string? detectedVersion = null;
        ArchivePreflightReport? baseReport = null;

        // Inspect raw ZIP entries and compression methods (§6.1.3)
        var entryNames = new List<string>();
        var storedXmlEntries = new List<string>();
        using (var msZip = new MemoryStream(ofdBytes, writable: false))
        using (var zip = new ZipArchive(msZip, ZipArchiveMode.Read, leaveOpen: false))
        {
            foreach (var entry in zip.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                var full = entry.FullName.Replace('\\', '/');
                entryNames.Add(full);
                if (full.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && entry.Length > 0 && entry.CompressedLength == entry.Length)
                {
                    // Quick check of raw ZIP header compression method via local header isn't needed for typical ZIP;
                    // mark only if obviously uncompressed XML larger than 64 bytes.
                    if (entry.Length > 64) storedXmlEntries.Add(full);
                }
            }
        }

        // Check encryption first (§8.b)
        var isEncrypted = entryNames.Any(n => n.Equals("Encryptions.xml", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith("/Encryptions.xml", StringComparison.OrdinalIgnoreCase));

        OfdPackage pkg;
        try
        {
            pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or FormatException)
        {
            clauses.Add(new("OFDH_CONTAINER", "6.1.3", "ZIP 容器完整性", OfdHClauseStatus.Fail, ex.Message, []));
            return new OfdHValidationReport(false, false, StandardId, null, null, clauses, null);
        }

        using (pkg)
        {
            XDocument? ofdXml = null;
            if (!pkg.Parts.Contains("OFD.xml", StringComparer.Ordinal))
            {
                clauses.Add(new("OFDH_DOC_TYPE", "7.1.a", "DocType 声明为 OFD-H", OfdHClauseStatus.Fail, "缺少根目录 OFD.xml。", []));
                return new OfdHValidationReport(false, false, StandardId, null, null, clauses, null);
            }

            try
            {
                ofdXml = LoadXml(pkg.ReadPart("OFD.xml"));
                detectedDocType = (string?)ofdXml.Root?.Attribute("DocType");
                detectedVersion = (string?)ofdXml.Root?.Attribute("Version");
            }
            catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException)
            {
                clauses.Add(new("OFDH_DOC_TYPE", "7.1.a", "DocType 声明为 OFD-H", OfdHClauseStatus.Fail, "OFD.xml 解析失败: " + ex.Message, []));
                return new OfdHValidationReport(false, false, StandardId, null, null, clauses, null);
            }

            // 1. OFDH_DOC_TYPE (§7.1.a)
            clauses.Add(string.Equals(detectedDocType, "OFD-H", StringComparison.Ordinal)
                ? new("OFDH_DOC_TYPE", "7.1.a", "DocType 声明为 OFD-H", OfdHClauseStatus.Pass, "OFD.xml 根节点 DocType 为 OFD-H。", [])
                : new("OFDH_DOC_TYPE", "7.1.a", "DocType 声明为 OFD-H", OfdHClauseStatus.Fail, $"期望 OFD-H，实际为 '{detectedDocType ?? "(空)"}'。", []));

            // 2. OFDH_SINGLE_DOC (§6.1.2 / Table 1)
            var docBodies = ofdXml.Root!.Elements(Ofd + "DocBody").ToArray();
            var docRootText = docBodies.Length > 0 ? docBodies[0].Element(Ofd + "DocRoot")?.Value.Trim() : null;
            var docRootNorm = docRootText?.TrimStart('/');
            if (docBodies.Length == 1 && docRootNorm is not null && docRootNorm.StartsWith("Doc_0/", StringComparison.Ordinal))
                clauses.Add(new("OFDH_SINGLE_DOC", "6.1.2", "单文档结构 (Doc_0)", OfdHClauseStatus.Pass, $"单文档，DocRoot={docRootNorm}。", []));
            else
                clauses.Add(new("OFDH_SINGLE_DOC", "6.1.2", "单文档结构 (Doc_0)", OfdHClauseStatus.Fail, $"要求固定单文档 Doc_0；当前 DocBody 数={docBodies.Length}，DocRoot='{docRootNorm}'。", []));

            // 3. OFDH_VERSION_NAMESPACE (§6.2)
            var nsIssues = CheckVersionAndNamespaces(pkg, detectedVersion);
            clauses.Add(nsIssues.Count == 0
                ? new("OFDH_VERSION_NAMESPACE", "6.2", "版本号与命名空间规范", OfdHClauseStatus.Pass, $"Version={detectedVersion}，命名空间符合 GB/T 33190-2016。", [])
                : new("OFDH_VERSION_NAMESPACE", "6.2", "版本号与命名空间规范", OfdHClauseStatus.Fail, $"发现 {nsIssues.Count} 处版本或命名空间不规范。", nsIssues));

            // 4. OFDH_ZIP_DEFLATE (§6.1.3)
            clauses.Add(storedXmlEntries.Count == 0
                ? new("OFDH_ZIP_DEFLATE", "6.1.3", "ZIP 容器与 Deflate 压缩", OfdHClauseStatus.Pass, $"共 {entryNames.Count} 个条目，可压缩 XML 使用 Deflate。", [])
                : new("OFDH_ZIP_DEFLATE", "6.1.3", "ZIP 容器与 Deflate 压缩", OfdHClauseStatus.Warning, $"发现 {storedXmlEntries.Count} 个疑似未压缩的 XML 条目。", storedXmlEntries));

            // 5. OFDH_LINEARIZATION (§6.1.3)
            var linearized = OfdHPackager.IsOrderLinearized(entryNames);
            clauses.Add(linearized
                ? new("OFDH_LINEARIZATION", "6.1.3", "文档线性化条目顺序", OfdHClauseStatus.Pass, "ZIP 条目满足线性化顺序（OFD.xml -> Document.xml -> 公共资源 -> Page_0...）。", [])
                : new("OFDH_LINEARIZATION", "6.1.3", "文档线性化条目顺序", OfdHClauseStatus.Warning, "ZIP 条目未按线性化顺序排列，建议通过 OfdHPackager 开启 Linearize。", []));

            // 6. OFDH_ARCHIVE_DECRYPTED (§8.b)
            clauses.Add(!isEncrypted
                ? new("OFDH_ARCHIVE_DECRYPTED", "8.b", "归档前已解密", OfdHClauseStatus.Pass, "未检测到 Encryptions.xml。", [])
                : new("OFDH_ARCHIVE_DECRYPTED", "8.b", "归档前已解密", OfdHClauseStatus.Fail, "检测到 Encryptions.xml；长期保存的 OFD-H 文件在归档前必须解密。", []));

            // Parse Document.xml safely for remaining structural checks
            XDocument? docXml = null;
            if (docRootNorm is not null && pkg.Parts.Contains(docRootNorm, StringComparer.Ordinal))
                docXml = LoadXml(pkg.ReadPart(docRootNorm));

            // 7. OFDH_DIRECTORY_NAMING (§6.2 / §7.1)
            var dirWarnings = CheckCanonicalDirectories(docXml, docBodies.FirstOrDefault());
            clauses.Add(dirWarnings.Count == 0
                ? new("OFDH_DIRECTORY_NAMING", "6.2", "包内规范目录命名", OfdHClauseStatus.Pass, "所有已存在的子组件均位于规范目录。", [])
                : new("OFDH_DIRECTORY_NAMING", "6.2", "包内规范目录命名", OfdHClauseStatus.Warning, $"发现 {dirWarnings.Count} 处非典型目录路径（建议 Tags/Attachs/Annots/Signs）。", dirWarnings));

            // 8. OFDH_RESOURCE_PLACEMENT (§7.1.b / §7.2.a)
            var placementIssues = CheckResourcePlacement(pkg, docXml);
            clauses.Add(placementIssues.Count == 0
                ? new("OFDH_RESOURCE_PLACEMENT", "7.2.a", "资源文件注册位置", OfdHClauseStatus.Pass, "字型/颜色空间位于 PublicRes.xml，多媒体/图形参数位于 DocumentRes.xml 或 PageRes.xml。", [])
                : new("OFDH_RESOURCE_PLACEMENT", "7.2.a", "资源文件注册位置", OfdHClauseStatus.Warning, $"发现 {placementIssues.Count} 处资源注册位置建议调整。", placementIssues));

            // 9. OFDH_FONT_EMBEDDED (§7.2.b)
            var fontMissing = CheckFontsEmbedded(pkg);
            clauses.Add(fontMissing.Count == 0
                ? new("OFDH_FONT_EMBEDDED", "7.2.b", "字型全嵌入", OfdHClauseStatus.Pass, "所有声明的字型均包含包内 FontFile。", [])
                : new("OFDH_FONT_EMBEDDED", "7.2.b", "字型全嵌入", OfdHClauseStatus.Fail, $"存在 {fontMissing.Count} 个未嵌入字型文件。", fontMissing));

            // 10. OFDH_IMAGE_FORMAT (§7.2.d)
            var imgIssues = CheckImageWhitelist(pkg);
            clauses.Add(imgIssues.Count == 0
                ? new("OFDH_IMAGE_FORMAT", "7.2.d", "图像格式白名单 (BMP/JPEG/JPEG2000/TIFF/PNG/JBIG2)", OfdHClauseStatus.Pass, "所有内嵌图像均符合 OFD-H 格式白名单。", [])
                : new("OFDH_IMAGE_FORMAT", "7.2.d", "图像格式白名单 (BMP/JPEG/JPEG2000/TIFF/PNG/JBIG2)", OfdHClauseStatus.Fail, $"发现 {imgIssues.Count} 个不符合白名单的图像资源。", imgIssues));

            // 11. OFDH_MEDIA_FORMAT_SIZE (§7.2.e/f/g)
            var (mediaFail, mediaWarn) = CheckMediaFormatAndSize(pkg, mediaThresholdBytes, options.InspectMediaHeaders);
            if (mediaFail.Count > 0)
                clauses.Add(new("OFDH_MEDIA_FORMAT_SIZE", "7.2.e/f/g", "音视频格式与嵌入体积策略", OfdHClauseStatus.Fail, $"发现 {mediaFail.Count} 处音视频格式或编码不合规。", mediaFail.Concat(mediaWarn).ToArray()));
            else if (mediaWarn.Count > 0)
                clauses.Add(new("OFDH_MEDIA_FORMAT_SIZE", "7.2.e/f/g", "音视频格式与嵌入体积策略", OfdHClauseStatus.Warning, $"发现 {mediaWarn.Count} 项音视频体积或深检提示。", mediaWarn));
            else
                clauses.Add(new("OFDH_MEDIA_FORMAT_SIZE", "7.2.e/f/g", "音视频格式与嵌入体积策略", OfdHClauseStatus.Pass, "未发现违规音视频格式/编码或超限嵌入对象。", []));

            // 12. OFDH_METADATA_REQUIRED (§7.3.a / §7.3.b)
            var metaMissing = CheckRequiredMetadata(ofdXml);
            clauses.Add(metaMissing.Count == 0
                ? new("OFDH_METADATA_REQUIRED", "7.3.a/b", "医疗必填元数据", OfdHClauseStatus.Pass, "患者标识、责任者、生成时间、关键词、文件类型、秘密等级及 DocID 齐全。", [])
                : new("OFDH_METADATA_REQUIRED", "7.3.a/b", "医疗必填元数据", OfdHClauseStatus.Fail, $"缺少 {metaMissing.Count} 项必填元数据。", metaMissing));

            // 13. OFDH_PERMISSIONS (§7.3.g)
            var permIssues = CheckPermissions(docXml);
            clauses.Add(permIssues.Count == 0
                ? new("OFDH_PERMISSIONS", "7.3.g", "不禁止著录/注释/组合/签名", OfdHClauseStatus.Pass, "权限声明未禁止必备操作。", [])
                : new("OFDH_PERMISSIONS", "7.3.g", "不禁止著录/注释/组合/签名", OfdHClauseStatus.Fail, $"权限声明禁止了 {permIssues.Count} 项必备操作。", permIssues));

            // 14. OFDH_MACHINE_READABLE (§7.3.c / §7.5)
            var docMeta = TryParseOfdHMetadata(ofdXml);
            var (mrClause, mrContexts) = CheckMachineReadable(pkg, docXml, docMeta);
            clauses.Add(mrClause);

            // 15. OFDH_REFERENCE_CLOSURE (§6.1.2 / §7.1) via OfdArchivePreflight
            try
            {
                using var reader = OfdReader.Open(new MemoryStream(ofdBytes, writable: false));
                baseReport = OfdArchivePreflight.Check(reader, ["REFERENCE_CLOSURE", "EXTERNAL_RESOURCE"], new ArchiveCheckLimits { AllowSignedInput = true });
                // GB/T 48666-2026 §7.4.b/c permits http(s) external attachment URIs in Attachments.xml (never fetched).
                // CustomTags payloads (Doc_0/Tags/), signatures (Doc_0/Signs/), and valid Table 1 optional parts
                // (OFDEntries.xml, Doc_0/DocInfo_*.xml, Doc_0/Versions/*, Doc_0/Annots/*) are checked by dedicated rules.
                var remaining = baseReport.Rules
                    .SelectMany(r => r.Issues)
                    .Where(i => !(i.Rule == "REFERENCE_CLOSURE"
                        && string.Equals(i.Location, "Doc_0/Attachs/Attachments.xml", StringComparison.Ordinal)
                        && i.Actual is { } uri
                        && (uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                            || uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase))))
                    .Where(i => !(i.Severity == ArchiveIssueSeverity.Warn
                        && i.Location is { } loc
                        && (loc.StartsWith("Doc_0/Tags/", StringComparison.Ordinal)
                            || loc.StartsWith("Doc_0/Signs/", StringComparison.Ordinal)
                            || loc.StartsWith("Doc_0/Versions/", StringComparison.Ordinal)
                            || loc.StartsWith("Doc_0/Annots/", StringComparison.Ordinal)
                            || (loc.StartsWith("Doc_0/DocInfo_", StringComparison.Ordinal) && loc.EndsWith(".xml", StringComparison.Ordinal))
                            || string.Equals(loc, OfdEntryManifest.PartName, StringComparison.Ordinal))))
                    .ToArray();
                var closureErrors = remaining.Where(i => i.Severity == ArchiveIssueSeverity.Error).Select(i => $"{i.Rule}: {i.Description}").ToArray();
                var closureWarnings = remaining.Where(i => i.Severity == ArchiveIssueSeverity.Warn).Select(i => $"{i.Rule}: {i.Description}").ToArray();
                if (closureErrors.Length > 0)
                    clauses.Add(new("OFDH_REFERENCE_CLOSURE", "6.1.2", "内部引用闭包与外部资源安全", OfdHClauseStatus.Fail, $"发现 {closureErrors.Length} 项引用闭包问题。", closureErrors));
                else if (closureWarnings.Length > 0)
                    clauses.Add(new("OFDH_REFERENCE_CLOSURE", "6.1.2", "内部引用闭包与外部资源安全", OfdHClauseStatus.Warning, $"发现 {closureWarnings.Length} 项非阻塞引用提示。", closureWarnings));
                else
                    clauses.Add(new("OFDH_REFERENCE_CLOSURE", "6.1.2", "内部引用闭包与外部资源安全", OfdHClauseStatus.Pass, "所有内部引用闭合，无悬挂或危险路径。", []));
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
            {
                clauses.Add(new("OFDH_REFERENCE_CLOSURE", "6.1.2", "内部引用闭包与外部资源安全", OfdHClauseStatus.Fail, "引用闭包检查失败: " + ex.Message, []));
            }

            // 16. OFDH_SIGNATURE_COMPLIANCE (§6.3 / §7.3.d / §8.c/d/e)
            clauses.Add(CheckSignatures(ofdBytes, docBodies.FirstOrDefault(), pkg, trust));

            // 17. OFDH_DOUBLE_LAYER_CHECK (§3.11 / §7.3.e)
            clauses.Add(CheckDoubleLayerPages(pkg));

            // 18. OFDH_VERSION_HISTORY (§7.6)
            var hasVersions = docBodies.FirstOrDefault()?.Element(Ofd + "Versions") is not null
                || pkg.Parts.Any(p => p.StartsWith("Doc_0/Attachs/Attach_history_", StringComparison.OrdinalIgnoreCase));
            clauses.Add(hasVersions
                ? new("OFDH_VERSION_HISTORY", "7.6", "历史版本留痕", OfdHClauseStatus.Pass, "检测到 Versions 或历史版本内部附件。", [])
                : new("OFDH_VERSION_HISTORY", "7.6", "历史版本留痕", OfdHClauseStatus.NotApplicable, "单版本文档，无历史修订记录。", []));

            // 19. OFDH_TIMESTAMP (§6.3 末段)
            clauses.Add(CheckTimestamp(ofdBytes, docBodies.FirstOrDefault()));

            // 20. OFDH_ENTRY_MANIFEST (§6.2 表 1 OFDEntries.xml 防夹带)
            clauses.Add(CheckEntryManifest(pkg));

            // 21 (optional). OFDH_MEDICAL_SCHEMA (§7.5 医疗文书机读 Schema 校验)
            if (options.SchemaValidators is { Count: > 0 } validators)
                clauses.Add(CheckMedicalSchemas(mrContexts, validators));
        }

        var allRequiredPassed = clauses.All(c => c.Status != OfdHClauseStatus.Fail);
        return new OfdHValidationReport(allRequiredPassed, true, StandardId, detectedDocType, detectedVersion, clauses, baseReport);
    }

    private static List<string> CheckVersionAndNamespaces(OfdPackage pkg, string? version)
    {
        var issues = new List<string>();
        if (string.IsNullOrWhiteSpace(version) || !version.StartsWith("1.", StringComparison.Ordinal))
            issues.Add($"OFD.xml Version '{version}' 不是 1.X。");
        foreach (var part in pkg.Parts.Where(p => p.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            if (part.StartsWith("Doc_0/Tags/", StringComparison.Ordinal) && !part.EndsWith("/CustomTags.xml", StringComparison.Ordinal))
                continue; // CustomTag payloads may use medical domain XML namespaces.
            if (part.StartsWith("Doc_0/Attachs/", StringComparison.Ordinal) && !part.EndsWith("/Attachments.xml", StringComparison.Ordinal))
                continue; // Arbitrary XML attachments (e.g. CDA/FHIR/history diffs) use domain namespaces.
            try
            {
                var doc = LoadXml(pkg.ReadPart(part));
                if (doc.Root?.Name.Namespace != Ofd)
                    issues.Add($"{part}: 根命名空间不是 {Ofd.NamespaceName}");
            }
            catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException)
            {
                issues.Add($"{part}: XML 解析失败 ({ex.Message})");
            }
        }
        return issues;
    }

    private static List<string> CheckCanonicalDirectories(XDocument? docXml, XElement? docBody)
    {
        var warnings = new List<string>();
        if (docXml?.Root is { } docEl)
        {
            CheckPointer(docEl, "CustomTags", "Tags/CustomTags.xml", warnings);
            CheckPointer(docEl, "Attachments", "Attachs/Attachments.xml", warnings);
            CheckPointer(docEl, "Annotations", "Annots/Annotations.xml", warnings);
        }
        var sig = docBody?.Element(Ofd + "Signatures")?.Value.Trim().TrimStart('/');
        if (sig is not null && !sig.StartsWith("Doc_0/Signs/", StringComparison.Ordinal))
            warnings.Add($"Signatures='{sig}' 建议位于 Doc_0/Signs/。");
        return warnings;
    }

    private static void CheckPointer(XElement docEl, string tag, string expectedSuffix, List<string> warnings)
    {
        var val = docEl.Element(Ofd + tag)?.Value.Trim().Replace('\\', '/');
        if (val is not null && !val.EndsWith(expectedSuffix, StringComparison.Ordinal))
            warnings.Add($"{tag}='{val}' 建议使用规范路径 {expectedSuffix}。");
    }

    private static List<string> CheckResourcePlacement(OfdPackage pkg, XDocument? docXml)
    {
        var warnings = new List<string>();
        if (pkg.Parts.Contains("Doc_0/PublicRes.xml", StringComparer.Ordinal))
        {
            var pub = LoadXml(pkg.ReadPart("Doc_0/PublicRes.xml")).Root;
            if (pub is not null)
            {
                foreach (var bad in new[] { "MultiMedias", "CompositeGraphicUnits", "DrawParams" })
                    if (pub.Element(Ofd + bad) is not null)
                        warnings.Add($"PublicRes.xml 包含 {bad}，建议迁移至 DocumentRes.xml。");
            }
        }
        if (docXml?.Root is not null && pkg.Parts.Contains("Doc_0/DocumentRes.xml", StringComparer.Ordinal))
        {
            var dr = LoadXml(pkg.ReadPart("Doc_0/DocumentRes.xml")).Root;
            if (dr is not null)
            {
                foreach (var bad in new[] { "Fonts", "ColorSpaces" })
                    if (dr.Element(Ofd + bad) is not null)
                        warnings.Add($"DocumentRes.xml 包含 {bad}，建议置于 PublicRes.xml。");
            }
        }
        return warnings;
    }

    private static List<string> CheckFontsEmbedded(OfdPackage pkg)
    {
        var missing = new List<string>();
        foreach (var resPath in pkg.Parts.Where(p => p.EndsWith("Res.xml", StringComparison.Ordinal)))
        {
            var doc = LoadXml(pkg.ReadPart(resPath));
            var root = doc.Root;
            if (root is null) continue;
            var baseLoc = ((string?)root.Attribute("BaseLoc") ?? "").Trim('/');
            var dir = PackagePath.Directory(resPath);
            foreach (var font in root.Elements(Ofd + "Fonts").Elements(Ofd + "Font"))
            {
                var ff = font.Element(Ofd + "FontFile")?.Value.Trim();
                var fontName = (string?)font.Attribute("FontName") ?? "(unnamed)";
                if (string.IsNullOrWhiteSpace(ff))
                {
                    missing.Add($"{resPath}: 字型 '{fontName}' 缺少 FontFile。");
                    continue;
                }
                var full = PackagePath.Resolve(dir, string.IsNullOrEmpty(baseLoc) ? ff : $"{baseLoc}/{ff}");
                if (!pkg.Parts.Contains(full, StringComparer.Ordinal))
                    missing.Add($"{resPath}: 字型 '{fontName}' 引用的 '{full}' 不存在。");
            }
        }
        return missing;
    }

    private static List<string> CheckImageWhitelist(OfdPackage pkg)
    {
        var issues = new List<string>();
        foreach (var resPath in pkg.Parts.Where(p => p.EndsWith("Res.xml", StringComparison.Ordinal)))
        {
            var doc = LoadXml(pkg.ReadPart(resPath));
            var root = doc.Root;
            if (root is null) continue;
            var baseLoc = ((string?)root.Attribute("BaseLoc") ?? "").Trim('/');
            var dir = PackagePath.Directory(resPath);
            foreach (var mm in root.Elements(Ofd + "MultiMedias").Elements(Ofd + "MultiMedia"))
            {
                if (!string.Equals((string?)mm.Attribute("Type"), "Image", StringComparison.OrdinalIgnoreCase)) continue;
                var rel = mm.Element(Ofd + "MediaFile")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(rel)) continue;
                var full = PackagePath.Resolve(dir, string.IsNullOrEmpty(baseLoc) ? rel : $"{baseLoc}/{rel}");
                if (!pkg.Parts.Contains(full, StringComparer.Ordinal)) continue;
                var bytes = pkg.ReadPart(full);
                var fmt = DetectImageMagic(bytes);
                if (fmt is not ("BMP" or "JPEG" or "JPEG2000" or "TIFF" or "PNG" or "JBIG2"))
                    issues.Add($"{full}: 检测到不支持的图像格式 '{fmt ?? "UNKNOWN"}'（OFD-H 仅允许 BMP/JPEG/JPEG2000/TIFF/PNG/JBIG2）。");
            }
        }
        return issues;
    }

    private static (List<string> Fails, List<string> Warnings) CheckMediaFormatAndSize(OfdPackage pkg, long thresholdBytes, bool inspectMediaHeaders)
    {
        var fails = new List<string>();
        var warns = new List<string>();
        foreach (var resPath in pkg.Parts.Where(p => p.EndsWith("Res.xml", StringComparison.Ordinal)))
        {
            var doc = LoadXml(pkg.ReadPart(resPath));
            var root = doc.Root;
            if (root is null) continue;
            var baseLoc = ((string?)root.Attribute("BaseLoc") ?? "").Trim('/');
            var dir = PackagePath.Directory(resPath);
            foreach (var mm in root.Elements(Ofd + "MultiMedias").Elements(Ofd + "MultiMedia"))
            {
                var type = (string?)mm.Attribute("Type") ?? "";
                var rel = mm.Element(Ofd + "MediaFile")?.Value.Trim();
                if (string.IsNullOrWhiteSpace(rel)) continue;
                var full = PackagePath.Resolve(dir, string.IsNullOrEmpty(baseLoc) ? rel : $"{baseLoc}/{rel}");
                if (!Enumerable.Contains(pkg.Parts, full, StringComparer.Ordinal)) continue;
                var len = pkg.GetPartLength(full);
                if (len > thresholdBytes)
                    warns.Add($"{full}: 体积 {len} B 超过阈值 {thresholdBytes} B，建议改用外部附件。");

                var isAudio = type.Equals("Audio", StringComparison.OrdinalIgnoreCase);
                var isVideo = type.Equals("Video", StringComparison.OrdinalIgnoreCase);
                if (!isAudio && !isVideo) continue;

                var ext = Path.GetExtension(rel).TrimStart('.').ToUpperInvariant();
                if (inspectMediaHeaders)
                {
                    if (len > MaxDeepMediaInspectionBytes)
                    {
                        warns.Add($"{full}: 体积 {len} B 超过字节级深检预算 {MaxDeepMediaInspectionBytes} B，仅执行扩展名核验。");
                        if (isAudio && ext is not ("MP3" or "WAV" or "FLAC" or "OGG" or "M4A" or "MP4"))
                            fails.Add($"{full}: 音频格式 '{ext}'，OFD-H 要求采用 MP3/WAV/FLAC/OGG/MP4 等通用格式。");
                        if (isVideo && ext != "MP4")
                            fails.Add($"{full}: 视频格式 '{ext}'，OFD-H 要求采用 MP4 等通用格式。");
                        continue;
                    }

                    var mediaBytes = pkg.ReadPart(full, MaxDeepMediaInspectionBytes);
                    var inspection = OfdHMediaInspector.Inspect(mediaBytes, type, rel);
                    if (!inspection.IsValid)
                    {
                        foreach (var issue in inspection.Issues)
                            fails.Add($"{full}: {issue}");
                    }
                }
                else
                {
                    if (isAudio && ext is not ("MP3" or "WAV" or "FLAC" or "OGG" or "M4A" or "MP4"))
                        fails.Add($"{full}: 音频格式 '{ext}'，OFD-H 要求采用 MP3/WAV/FLAC/OGG/MP4 等通用格式。");
                    if (isVideo && ext != "MP4")
                        fails.Add($"{full}: 视频格式 '{ext}'，OFD-H 要求采用 MP4 等通用格式。");
                }
            }
        }
        return (fails, warns);
    }

    private static List<string> CheckRequiredMetadata(XDocument ofdXml)
    {
        var missing = new List<string>();
        var infoEl = ofdXml.Root?.Element(Ofd + "DocBody")?.Element(Ofd + "DocInfo");
        if (infoEl is null) { missing.Add("缺少 DocInfo。"); return missing; }
        if (string.IsNullOrWhiteSpace(infoEl.Element(Ofd + "DocID")?.Value)) missing.Add("缺少 DocID。");
        if (string.IsNullOrWhiteSpace(infoEl.Element(Ofd + "Author")?.Value)) missing.Add("缺少 Author（责任者）。");
        if (string.IsNullOrWhiteSpace(infoEl.Element(Ofd + "CreationDate")?.Value)) missing.Add("缺少 CreationDate（生成时间）。");
        var kws = infoEl.Element(Ofd + "Keywords")?.Elements(Ofd + "Keyword").Select(e => e.Value).Where(v => !string.IsNullOrWhiteSpace(v)).ToArray() ?? [];
        if (kws.Length == 0) missing.Add("缺少 Keywords（内容关键词）。");
        var custom = infoEl.Element(Ofd + "CustomDatas")?.Elements(Ofd + "CustomData")
            .ToDictionary(e => (string?)e.Attribute("Name") ?? "", e => e.Value, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!custom.ContainsKey(OfdHMetadata.KeyPatientId) && !custom.ContainsKey(OfdHMetadata.KeyPatientName))
            missing.Add("缺少患者标识 CustomData（PatientID 或 PatientName）。");
        if (!custom.ContainsKey(OfdHMetadata.KeyRecordType) && string.IsNullOrWhiteSpace(infoEl.Element(Ofd + "DocUsage")?.Value))
            missing.Add("缺少文件类型（CustomData/RecordType 或 DocUsage）。");
        if (!custom.ContainsKey(OfdHMetadata.KeySecurityLevel))
            missing.Add("缺少秘密等级 CustomData（SecurityLevel）。");
        return missing;
    }

    private static List<string> CheckPermissions(XDocument? docXml)
    {
        var issues = new List<string>();
        var perms = docXml?.Root?.Element(Ofd + "Permissions");
        if (perms is null) return issues;
        foreach (var tag in new[] { "Annot", "Export", "Signature" })
        {
            var val = perms.Element(Ofd + tag)?.Value.Trim();
            if (string.Equals(val, "false", StringComparison.OrdinalIgnoreCase))
                issues.Add($"Permissions/{tag}=false 违反 GB/T 48666-2026 §7.3.g。");
        }
        return issues;
    }

    private static (OfdHClauseResult Clause, List<OfdHMachineReadableContext> Contexts) CheckMachineReadable(
        OfdPackage pkg,
        XDocument? docXml,
        OfdHMetadata? docMeta)
    {
        var found = 0;
        var errors = new List<string>();
        var details = new List<string>();
        var contexts = new List<OfdHMachineReadableContext>();

        if (docXml?.Root?.Element(Ofd + "CustomTags") is { } tagsPtr)
        {
            var idxPath = PackagePath.Resolve("Doc_0", tagsPtr.Value.Trim());
            if (pkg.Parts.Contains(idxPath, StringComparer.Ordinal))
            {
                var idxXml = LoadXml(pkg.ReadPart(idxPath));
                var dir = PackagePath.Directory(idxPath);
                foreach (var tag in idxXml.Root?.Elements(Ofd + "CustomTag") ?? [])
                {
                    var loc = tag.Element(Ofd + "FileLoc")?.Value.Trim();
                    if (string.IsNullOrWhiteSpace(loc)) continue;
                    var full = PackagePath.Resolve(dir, loc);
                    if (!pkg.Parts.Contains(full, StringComparer.Ordinal))
                    {
                        errors.Add($"{full}: 标引文件缺失。");
                        continue;
                    }
                    found++;
                    var payload = pkg.ReadPart(full);
                    var tagTypeId = (string?)tag.Attribute("TypeID");
                    contexts.Add(new OfdHMachineReadableContext(full, OfdHMachineReadableFormat.Xml, payload, docMeta?.RecordType, tagTypeId, docMeta));
                    var check = OfdHMachineReadableDocument.CheckUtf8Payload(payload, OfdHMachineReadableFormat.Xml);
                    if (!check.IsValid) errors.Add($"{full}: {check.Error}");
                    else details.Add($"XML 校验通过: {full}");
                }
            }
        }

        if (docXml?.Root?.Element(Ofd + "Attachments") is { } attPtr)
        {
            var idxPath = PackagePath.Resolve("Doc_0", attPtr.Value.Trim());
            if (pkg.Parts.Contains(idxPath, StringComparer.Ordinal))
            {
                var idxXml = LoadXml(pkg.ReadPart(idxPath));
                var dir = PackagePath.Directory(idxPath);
                foreach (var att in idxXml.Root?.Elements(Ofd + "Attachment") ?? [])
                {
                    var fmt = ((string?)att.Attribute("Format") ?? "").ToUpperInvariant();
                    var usage = (string?)att.Attribute("Usage") ?? "";
                    var loc = att.Element(Ofd + "FileLoc")?.Value.Trim();
                    if (string.IsNullOrWhiteSpace(loc) || loc.Contains("://", StringComparison.Ordinal)) continue;
                    if (!usage.Equals("MachineReadable", StringComparison.OrdinalIgnoreCase) && fmt is not ("JSON" or "XML")) continue;
                    if (usage.Equals("HistoryVersion", StringComparison.OrdinalIgnoreCase)) continue;
                    var full = PackagePath.Resolve(dir, loc);
                    if (!pkg.Parts.Contains(full, StringComparer.Ordinal)) continue;
                    found++;
                    var kind = fmt == "JSON" || full.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                        ? OfdHMachineReadableFormat.Json
                        : OfdHMachineReadableFormat.Xml;
                    var payload = pkg.ReadPart(full);
                    contexts.Add(new OfdHMachineReadableContext(full, kind, payload, docMeta?.RecordType, null, docMeta));
                    var check = OfdHMachineReadableDocument.CheckUtf8Payload(payload, kind);
                    if (!check.IsValid) errors.Add($"{full}: {check.Error}");
                    else details.Add($"{kind} 校验通过: {full}");
                }
            }
        }

        if (errors.Count > 0)
            return (new("OFDH_MACHINE_READABLE", "7.5", "机读信息（UTF-8 XML/JSON 及三组必填段）", OfdHClauseStatus.Fail, $"发现 {errors.Count} 处机读信息合规问题。", errors), contexts);
        if (found == 0)
            return (new("OFDH_MACHINE_READABLE", "7.5", "机读信息（UTF-8 XML/JSON 及三组必填段）", OfdHClauseStatus.Warning, "未包含结构化机读信息（CustomTags 或 JSON/XML 附件）。", []), contexts);
        return (new("OFDH_MACHINE_READABLE", "7.5", "机读信息（UTF-8 XML/JSON 及三组必填段）", OfdHClauseStatus.Pass, $"已核验 {found} 份机读信息文件（UTF-8 及 Header/Metadata/Identity 齐全）。", details), contexts);
    }

    private static OfdHClauseResult CheckMedicalSchemas(
        List<OfdHMachineReadableContext> contexts,
        IReadOnlyList<IOfdHMachineReadableValidator> validators)
    {
        if (contexts.Count == 0)
            return new("OFDH_MEDICAL_SCHEMA", "7.5", "医疗文书机读 Schema 校验", OfdHClauseStatus.NotApplicable, "未发现可校验的结构化机读文件。", []);

        var failDetails = new List<string>();
        var warnDetails = new List<string>();
        var passDetails = new List<string>();

        foreach (var ctx in contexts)
        {
            foreach (var validator in validators)
            {
                if (validator is null) continue;
                var result = validator.Validate(ctx);
                var profileLabel = string.IsNullOrWhiteSpace(result.MatchedProfile) ? "(未匹配)" : result.MatchedProfile;
                var blocking = result.Issues.Where(i => !i.IsWarning).ToArray();
                var warnings = result.Issues.Where(i => i.IsWarning).ToArray();

                if (!result.IsValid || blocking.Length > 0)
                {
                    if (blocking.Length == 0)
                        failDetails.Add($"[{result.ValidatorName}] {ctx.PartPath}: Schema 校验未通过。");
                    else
                        foreach (var b in blocking)
                            failDetails.Add($"[{result.ValidatorName}/{b.Code}] {ctx.PartPath} ({b.FieldPath}): {b.Message}");
                }
                else
                {
                    passDetails.Add($"[{result.ValidatorName}] {ctx.PartPath} -> {profileLabel} 通过。");
                }

                foreach (var w in warnings)
                    warnDetails.Add($"[{result.ValidatorName}/{w.Code}] {ctx.PartPath} ({w.FieldPath}): {w.Message}");
            }
        }

        if (failDetails.Count > 0)
            return new("OFDH_MEDICAL_SCHEMA", "7.5", "医疗文书机读 Schema 校验", OfdHClauseStatus.Fail, $"发现 {failDetails.Count} 处医疗文书 Schema 合规问题。", failDetails.Concat(warnDetails).ToArray());
        if (warnDetails.Count > 0)
            return new("OFDH_MEDICAL_SCHEMA", "7.5", "医疗文书机读 Schema 校验", OfdHClauseStatus.Warning, $"Schema 校验通过（含 {warnDetails.Count} 项提示）。", passDetails.Concat(warnDetails).ToArray());
        return new("OFDH_MEDICAL_SCHEMA", "7.5", "医疗文书机读 Schema 校验", OfdHClauseStatus.Pass, $"已完成 {passDetails.Count} 次医疗文书 Schema 规则核验。", passDetails);
    }

    private static OfdHMetadata? TryParseOfdHMetadata(XDocument ofdXml)
    {
        try
        {
            var root = OfdRoot.Parse(ofdXml);
            if (root.Documents.Count == 0) return null;
            return OfdHMetadata.TryParse(root.Documents[0].Info);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException)
        {
            return null;
        }
    }

    private static OfdHClauseResult CheckSignatures(byte[] ofdBytes, XElement? docBody, OfdPackage pkg, OfdTrustVerificationOptions? trust)
    {
        var sigPtr = docBody?.Element(Ofd + "Signatures")?.Value.Trim();
        if (string.IsNullOrWhiteSpace(sigPtr))
            return new("OFDH_SIGNATURE_COMPLIANCE", "6.3/8.c/8.d", "国密数字签名/签章与保护范围", OfdHClauseStatus.Warning, "文档尚未签名；已生效电子病历应至少包含 1 个国密签名或电子签章。", []);

        try
        {
            using var ms = new MemoryStream(ofdBytes, writable: false);
            using var sigPkg = OfdPackage.Open(ms);
            var report = OfdDocumentSigning.Validate(sigPkg, 0, new OfdDocumentValidateOptions(Trust: trust) { AllowCompatibilityVariants = true });
            if (!report.AllValid || report.Signatures.Count == 0)
                return new("OFDH_SIGNATURE_COMPLIANCE", "6.3/8.c/8.d", "国密数字签名/签章与保护范围", OfdHClauseStatus.Fail, "签名校验未通过或签名数量为 0。", report.Signatures.Select(s => $"Sign {s.Id}: valid={s.Valid}, digest={s.AllReferencesMatch}").ToArray());

            // Verify §8.c coverage: non-Annots/non-Signs entries (excluding OFDEntries.xml anti-smuggling manifest) must be covered by at least one valid signature.
            var requiredParts = pkg.Parts
                .Where(p => !p.StartsWith("Doc_0/Signs/", StringComparison.OrdinalIgnoreCase)
                    && !p.StartsWith("Doc_0/Annots/", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(p, OfdEntryManifest.PartName, StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.Ordinal);
            var covered = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sigPath in pkg.Parts.Where(p => p.StartsWith("Doc_0/Signs/", StringComparison.Ordinal) && p.EndsWith("/Signature.xml", StringComparison.Ordinal)))
            {
                var sigXml = LoadXml(pkg.ReadPart(sigPath));
                foreach (var rf in sigXml.Descendants(Ofd + "Reference"))
                {
                    var fileRef = ((string?)rf.Attribute("FileRef"))?.Trim().TrimStart('/');
                    if (!string.IsNullOrEmpty(fileRef)) covered.Add(fileRef);
                }
            }
            var uncovered = requiredParts.Where(p => !covered.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (uncovered.Length > 0)
                return new("OFDH_SIGNATURE_COMPLIANCE", "6.3/8.c/8.d", "国密数字签名/签章与保护范围", OfdHClauseStatus.Fail, $"签名保护范围遗漏 {uncovered.Length} 个非注释/非签名文件。", uncovered);

            return new("OFDH_SIGNATURE_COMPLIANCE", "6.3/8.c/8.d", "国密数字签名/签章与保护范围", OfdHClauseStatus.Pass, $"已验证 {report.Signatures.Count} 个签名，完整覆盖全部非注释/非签名内容。", [$"CertificateTrustStatus={report.CertificateTrustStatus}"]);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or FormatException)
        {
            return new("OFDH_SIGNATURE_COMPLIANCE", "6.3/8.c/8.d", "国密数字签名/签章与保护范围", OfdHClauseStatus.Fail, "签名校验异常: " + ex.Message, []);
        }
    }

    private static OfdHClauseResult CheckDoubleLayerPages(OfdPackage pkg)
    {
        var checkedPages = 0;
        var issues = new List<string>();
        foreach (var pagePath in pkg.Parts.Where(p => p.StartsWith("Doc_0/Pages/", StringComparison.Ordinal) && p.EndsWith("/Content.xml", StringComparison.Ordinal)))
        {
            var xml = LoadXml(pkg.ReadPart(pagePath));
            var layers = xml.Root?.Element(Ofd + "Content")?.Elements(Ofd + "Layer").ToArray() ?? [];
            var hasBgImg = layers.Any(l => string.Equals((string?)l.Attribute("Type"), "Background", StringComparison.OrdinalIgnoreCase) && l.Descendants(Ofd + "ImageObject").Any());
            var bodyTexts = layers
                .Where(l => string.Equals((string?)l.Attribute("Type"), "Body", StringComparison.OrdinalIgnoreCase))
                .SelectMany(l => l.Descendants(Ofd + "TextObject"))
                .ToArray();
            if (!hasBgImg || bodyTexts.Length == 0) continue;
            checkedPages++;
            foreach (var to in bodyTexts)
            {
                var stroke = ((string?)to.Attribute("Stroke") ?? "false").Equals("true", StringComparison.OrdinalIgnoreCase);
                var fill = ((string?)to.Attribute("Fill") ?? "true").Equals("true", StringComparison.OrdinalIgnoreCase);
                if (stroke || fill)
                    issues.Add($"{pagePath}: TextObject ID={to.Attribute("ID")?.Value} 未设置为不可见 (Stroke=false, Fill=false)。");
            }
        }
        if (checkedPages == 0)
            return new("OFDH_DOUBLE_LAYER_CHECK", "3.11/7.3.e", "双层版式 OCR 不可见文本层", OfdHClauseStatus.NotApplicable, "非双层扫描病历页面。", []);
        return issues.Count == 0
            ? new("OFDH_DOUBLE_LAYER_CHECK", "3.11/7.3.e", "双层版式 OCR 不可见文本层", OfdHClauseStatus.Pass, $"已核验 {checkedPages} 页双层版式，背景为影像层且正文 OCR 文本不可见。", [])
            : new("OFDH_DOUBLE_LAYER_CHECK", "3.11/7.3.e", "双层版式 OCR 不可见文本层", OfdHClauseStatus.Fail, $"发现 {issues.Count} 处可见 OCR 文本对象。", issues);
    }

    private static OfdHClauseResult CheckTimestamp(byte[] ofdBytes, XElement? docBody)
    {
        if (docBody?.Element(Ofd + "Signatures") is null)
            return new("OFDH_TIMESTAMP", "6.3", "可信时间戳", OfdHClauseStatus.NotApplicable, "文档尚未签名，无时间戳信息。", []);
        try
        {
            using var sealReader = OfdSealReader.Open(ofdBytes);
            var seals = sealReader.GetSeals(0);
            var withTs = seals.Count(s => s.HasTimestamp);
            if (withTs > 0)
                return new("OFDH_TIMESTAMP", "6.3", "可信时间戳", OfdHClauseStatus.Pass, $"检测到 {withTs}/{seals.Count} 个签章携带可信时间戳。", []);
            return new("OFDH_TIMESTAMP", "6.3", "可信时间戳", OfdHClauseStatus.Warning, "已签名但未携带可信时间戳（标准建议附加 RFC 3161 / GM/T 0033 时间戳）。", []);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or FormatException)
        {
            return new("OFDH_TIMESTAMP", "6.3", "可信时间戳", OfdHClauseStatus.Warning, "时间戳信息读取失败: " + ex.Message, []);
        }
    }

    private static OfdHClauseResult CheckEntryManifest(OfdPackage pkg)
    {
        if (!Enumerable.Contains(pkg.Parts, OfdEntryManifest.PartName, StringComparer.Ordinal))
            return new("OFDH_ENTRY_MANIFEST", "6.2", "防夹带清单 (OFDEntries.xml)", OfdHClauseStatus.NotApplicable, "未启用防夹带清单。", []);
        try
        {
            var manifest = OfdEntryManifest.Parse(LoadXml(pkg.ReadPart(OfdEntryManifest.PartName)));
            var listed = manifest.Files
                .Select(f => f.FileLocation.Replace('\\', '/').TrimStart('/'))
                .ToHashSet(StringComparer.Ordinal);
            var actual = pkg.Parts
                .Where(p => !string.Equals(p, OfdEntryManifest.PartName, StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.Ordinal);
            var missing = listed.Except(actual, StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            var smuggled = actual.Except(listed, StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (missing.Length == 0 && smuggled.Length == 0)
                return new("OFDH_ENTRY_MANIFEST", "6.2", "防夹带清单 (OFDEntries.xml)", OfdHClauseStatus.Pass, $"防夹带清单校验通过（共登记 {listed.Count} 个文件，无夹带或缺失）。", []);
            var details = missing.Select(m => $"清单缺失文件: {m}").Concat(smuggled.Select(s => $"未登记的疑似夹带文件: {s}")).ToArray();
            return new("OFDH_ENTRY_MANIFEST", "6.2", "防夹带清单 (OFDEntries.xml)", OfdHClauseStatus.Fail, $"防夹带清单不匹配（缺失 {missing.Length}，未登记 {smuggled.Length}）。", details);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or System.Xml.XmlException)
        {
            return new("OFDH_ENTRY_MANIFEST", "6.2", "防夹带清单 (OFDEntries.xml)", OfdHClauseStatus.Fail, "OFDEntries.xml 解析失败: " + ex.Message, []);
        }
    }

    private static string? DetectImageMagic(byte[] b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "PNG";
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "JPEG";
        if (b.Length >= 2 && b[0] == 0x42 && b[1] == 0x4D) return "BMP";
        if (b.Length >= 4 && ((b[0] == 0x49 && b[1] == 0x49 && b[2] == 0x2A && b[3] == 0x00)
            || (b[0] == 0x4D && b[1] == 0x4D && b[2] == 0x00 && b[3] == 0x2A))) return "TIFF";
        if (b.Length >= 12 && b[0] == 0x00 && b[1] == 0x00 && b[2] == 0x00 && b[3] == 0x0C
            && b[4] == 0x6A && b[5] == 0x50 && b[6] == 0x20 && b[7] == 0x20) return "JPEG2000";
        if (b.Length >= 8 && b[0] == 0x97 && b[1] == 0x4A && b[2] == 0x42 && b[3] == 0x32) return "JBIG2";
        if (b.Length >= 6 && b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x38) return "GIF";
        return null;
    }

    private static XDocument LoadXml(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes, writable: false);
        return OfdXml.Load(ms, 16 * 1024 * 1024, 64);
    }
}
