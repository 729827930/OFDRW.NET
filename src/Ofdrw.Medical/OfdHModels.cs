using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Tool;

namespace Ofdrw.Medical;

/// <summary>Supported machine-readable payload formats per GB/T 48666-2026 §7.5.a.</summary>
public enum OfdHMachineReadableFormat { Xml, Json }

/// <summary>Per-clause validation status returned by <see cref="OfdHValidator"/>.</summary>
public enum OfdHClauseStatus { Pass, Fail, Warning, NotApplicable, Unknown }

/// <summary>
/// Required and recommended medical record metadata per GB/T 48666-2026 §7.3.a and §7.3.b.
/// </summary>
public sealed record OfdHMetadata(
    string PatientId,
    string Author,
    DateOnly CreationDate,
    IReadOnlyList<string> Keywords,
    string RecordType,
    string SecurityLevel = "普通",
    string? DocId = null)
{
    public const string KeyPatientId = "PatientID";
    public const string KeyPatientName = "PatientName";
    public const string KeyVisitId = "VisitID";
    public const string KeyOrganizationCode = "OrganizationCode";
    public const string KeyOrganizationName = "OrganizationName";
    public const string KeyDepartment = "Department";
    public const string KeyRecordType = "RecordType";
    public const string KeySecurityLevel = "SecurityLevel";

    public string? PatientName { get; init; }
    public string? VisitId { get; init; }
    public string? OrganizationCode { get; init; }
    public string? OrganizationName { get; init; }
    public string? Department { get; init; }
    public string? Title { get; init; }
    public string? Subject { get; init; }
    public string? Abstract { get; init; }
    public string? Creator { get; init; }
    public string? CreatorVersion { get; init; }
    public DateOnly? ModificationDate { get; init; }
    public IReadOnlyDictionary<string, string>? ExtraCustomData { get; init; }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(PatientId)) throw new ArgumentException("PatientId is required per GB/T 48666-2026 §7.3.a.", nameof(PatientId));
        if (string.IsNullOrWhiteSpace(Author)) throw new ArgumentException("Author is required per GB/T 48666-2026 §7.3.a.", nameof(Author));
        if (Keywords is null || Keywords.Count == 0 || Keywords.All(string.IsNullOrWhiteSpace))
            throw new ArgumentException("At least one non-empty keyword is required per GB/T 48666-2026 §7.3.a.", nameof(Keywords));
        if (string.IsNullOrWhiteSpace(RecordType)) throw new ArgumentException("RecordType is required per GB/T 48666-2026 §7.3.b.", nameof(RecordType));
        if (string.IsNullOrWhiteSpace(SecurityLevel)) throw new ArgumentException("SecurityLevel is required per GB/T 48666-2026 §7.3.b.", nameof(SecurityLevel));
    }

    public DocumentInfo ToDocumentInfo(string? fallbackDocId = null)
    {
        Validate();
        var effectiveDocId = !string.IsNullOrWhiteSpace(DocId) ? DocId!
            : !string.IsNullOrWhiteSpace(fallbackDocId) ? fallbackDocId!
            : Guid.NewGuid().ToString("N");
        var custom = new List<DocumentCustomData>
        {
            new(KeyPatientId, PatientId.Trim()),
            new(KeyRecordType, RecordType.Trim()),
            new(KeySecurityLevel, SecurityLevel.Trim())
        };
        if (!string.IsNullOrWhiteSpace(PatientName)) custom.Add(new(KeyPatientName, PatientName.Trim()));
        if (!string.IsNullOrWhiteSpace(VisitId)) custom.Add(new(KeyVisitId, VisitId.Trim()));
        if (!string.IsNullOrWhiteSpace(OrganizationCode)) custom.Add(new(KeyOrganizationCode, OrganizationCode.Trim()));
        if (!string.IsNullOrWhiteSpace(OrganizationName)) custom.Add(new(KeyOrganizationName, OrganizationName.Trim()));
        if (!string.IsNullOrWhiteSpace(Department)) custom.Add(new(KeyDepartment, Department.Trim()));
        if (ExtraCustomData is not null)
        {
            foreach (var (k, v) in ExtraCustomData)
            {
                if (!string.IsNullOrWhiteSpace(k) && v is not null)
                    custom.Add(new(k.Trim(), v));
            }
        }
        return new DocumentInfo(
            DocId: effectiveDocId,
            Title: Title ?? RecordType,
            Author: Author.Trim(),
            Creator: Creator ?? "OFDRW.NET",
            CreatorVersion: CreatorVersion ?? "0.2.0",
            CreationDate: CreationDate,
            ModificationDate: ModificationDate ?? CreationDate)
        {
            Subject = Subject,
            Abstract = Abstract,
            DocUsage = RecordType.Trim(),
            Keywords = Keywords.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).ToArray(),
            CustomData = custom
        };
    }

    public static OfdHMetadata? TryParse(DocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var patientId = info.GetCustomDataValue(KeyPatientId);
        var recordType = info.GetCustomDataValue(KeyRecordType) ?? info.DocUsage;
        var securityLevel = info.GetCustomDataValue(KeySecurityLevel);
        if (string.IsNullOrWhiteSpace(patientId) || string.IsNullOrWhiteSpace(info.Author)
            || info.CreationDate is null || string.IsNullOrWhiteSpace(recordType)
            || string.IsNullOrWhiteSpace(securityLevel))
        {
            return null;
        }
        var known = new HashSet<string>(StringComparer.Ordinal)
        {
            KeyPatientId, KeyPatientName, KeyVisitId, KeyOrganizationCode,
            KeyOrganizationName, KeyDepartment, KeyRecordType, KeySecurityLevel
        };
        Dictionary<string, string>? extra = null;
        if (info.CustomData is not null)
        {
            foreach (var entry in info.CustomData)
            {
                if (known.Contains(entry.Name)) continue;
                extra ??= new Dictionary<string, string>(StringComparer.Ordinal);
                extra[entry.Name] = entry.Value;
            }
        }
        return new OfdHMetadata(
            patientId,
            info.Author,
            info.CreationDate.Value,
            info.Keywords ?? [],
            recordType,
            securityLevel,
            info.DocId)
        {
            PatientName = info.GetCustomDataValue(KeyPatientName),
            VisitId = info.GetCustomDataValue(KeyVisitId),
            OrganizationCode = info.GetCustomDataValue(KeyOrganizationCode),
            OrganizationName = info.GetCustomDataValue(KeyOrganizationName),
            Department = info.GetCustomDataValue(KeyDepartment),
            Title = info.Title,
            Subject = info.Subject,
            Abstract = info.Abstract,
            Creator = info.Creator,
            CreatorVersion = info.CreatorVersion,
            ModificationDate = info.ModificationDate,
            ExtraCustomData = extra
        };
    }
}

/// <summary>GB/T 48666-2026 §7.5.c.1 required machine-readable file header section.</summary>
public sealed record OfdHMachineReadableHeader(string Version, DateTimeOffset CreatedAt, DateTimeOffset ModifiedAt);

/// <summary>GB/T 48666-2026 §7.5.c.2 required machine-readable metadata section.</summary>
public sealed record OfdHMachineReadableMetadata(string DocumentProperty, string Creator, IReadOnlyList<string> Keywords);

/// <summary>GB/T 48666-2026 §7.5.c.3 required machine-readable identity section.</summary>
public sealed record OfdHMachineReadableIdentity(string RecordType, string SecurityLevel, string UniqueId);

/// <summary>Validation outcome for a machine-readable XML or JSON payload (§7.5).</summary>
public sealed record OfdHMachineReadableValidation(bool IsValid, string? Error, bool HasHeader, bool HasMetadata, bool HasIdentity);

/// <summary>Structured UTF-8 XML or JSON machine-readable medical record data (§7.3.c &amp; §7.5).</summary>
public sealed record OfdHMachineReadableDocument(
    OfdHMachineReadableFormat Format,
    OfdHMachineReadableHeader Header,
    OfdHMachineReadableMetadata Metadata,
    OfdHMachineReadableIdentity Identity,
    string? PayloadContent = null,
    string TagTypeId = "EMR",
    string? NameSpace = null,
    bool StoreAsCustomTag = true)
{
    private static readonly UTF8Encoding StrictUtf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public byte[] SerializeUtf8()
    {
        if (string.IsNullOrWhiteSpace(Header.Version)) throw new ArgumentException("Header.Version is required (§7.5.c.1).");
        if (string.IsNullOrWhiteSpace(Metadata.DocumentProperty)) throw new ArgumentException("Metadata.DocumentProperty is required (§7.5.c.2).");
        if (string.IsNullOrWhiteSpace(Metadata.Creator)) throw new ArgumentException("Metadata.Creator is required (§7.5.c.2).");
        if (Metadata.Keywords is null || Metadata.Keywords.Count == 0) throw new ArgumentException("Metadata.Keywords is required (§7.5.c.2).");
        if (string.IsNullOrWhiteSpace(Identity.RecordType)) throw new ArgumentException("Identity.RecordType is required (§7.5.c.3).");
        if (string.IsNullOrWhiteSpace(Identity.SecurityLevel)) throw new ArgumentException("Identity.SecurityLevel is required (§7.5.c.3).");
        if (string.IsNullOrWhiteSpace(Identity.UniqueId)) throw new ArgumentException("Identity.UniqueId is required (§7.5.c.3).");

        if (Format == OfdHMachineReadableFormat.Json)
        {
            object? contentNode = null;
            if (!string.IsNullOrWhiteSpace(PayloadContent))
            {
                try
                {
                    using var parsed = JsonDocument.Parse(PayloadContent);
                    contentNode = parsed.RootElement.Clone();
                }
                catch (JsonException)
                {
                    contentNode = PayloadContent;
                }
            }
            var obj = new
            {
                Header = new
                {
                    Version = Header.Version,
                    CreatedAt = Header.CreatedAt.ToString("O"),
                    ModifiedAt = Header.ModifiedAt.ToString("O")
                },
                Metadata = new
                {
                    DocumentProperty = Metadata.DocumentProperty,
                    Creator = Metadata.Creator,
                    Keywords = Metadata.Keywords
                },
                Identity = new
                {
                    RecordType = Identity.RecordType,
                    SecurityLevel = Identity.SecurityLevel,
                    UniqueId = Identity.UniqueId
                },
                Content = contentNode
            };
            return StrictUtf8NoBom.GetBytes(JsonSerializer.Serialize(obj, JsonOptions));
        }

        XNamespace ns = string.IsNullOrWhiteSpace(NameSpace) ? XNamespace.None : XNamespace.Get(NameSpace.Trim());
        var root = new XElement(ns + "MedicalRecordData",
            new XElement(ns + "Header",
                new XElement(ns + "Version", Header.Version),
                new XElement(ns + "CreatedAt", Header.CreatedAt.ToString("O")),
                new XElement(ns + "ModifiedAt", Header.ModifiedAt.ToString("O"))),
            new XElement(ns + "Metadata",
                new XElement(ns + "DocumentProperty", Metadata.DocumentProperty),
                new XElement(ns + "Creator", Metadata.Creator),
                new XElement(ns + "Keywords", Metadata.Keywords.Select(k => new XElement(ns + "Keyword", k)))),
            new XElement(ns + "Identity",
                new XElement(ns + "RecordType", Identity.RecordType),
                new XElement(ns + "SecurityLevel", Identity.SecurityLevel),
                new XElement(ns + "UniqueId", Identity.UniqueId)));
        if (!string.IsNullOrWhiteSpace(PayloadContent))
        {
            var contentEl = new XElement(ns + "Content");
            try
            {
                contentEl.Add(XElement.Parse(PayloadContent));
            }
            catch (XmlException)
            {
                contentEl.Value = PayloadContent;
            }
            root.Add(contentEl);
        }
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, new XmlWriterSettings { Encoding = StrictUtf8NoBom, Indent = true }))
            doc.Save(writer);
        return ms.ToArray();
    }

    public static OfdHMachineReadableValidation CheckUtf8Payload(ReadOnlySpan<byte> bytes, OfdHMachineReadableFormat format)
    {
        if (bytes.Length == 0) return new(false, "Payload is empty.", false, false, false);
        string text;
        try { text = StrictUtf8NoBom.GetString(bytes); }
        catch (DecoderFallbackException) { return new(false, "Payload is not valid UTF-8 (§7.5.b).", false, false, false); }
        if (text.StartsWith('\uFEFF')) text = text[1..];

        if (format == OfdHMachineReadableFormat.Json)
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return new(false, "JSON machine-readable payload root must be an object.", false, false, false);
                var root = doc.RootElement;
                var hasHeader = HasJsonFields(root, "Header", ["Version", "CreatedAt", "ModifiedAt"]);
                var hasMetadata = HasJsonFields(root, "Metadata", ["DocumentProperty", "Creator", "Keywords"]);
                var hasIdentity = HasJsonFields(root, "Identity", ["RecordType", "SecurityLevel", "UniqueId"]);
                var ok = hasHeader && hasMetadata && hasIdentity;
                return new(ok, ok ? null : "JSON payload missing required §7.5.c sections (Header/Metadata/Identity).", hasHeader, hasMetadata, hasIdentity);
            }
            catch (JsonException ex)
            {
                return new(false, "Malformed JSON payload: " + ex.Message, false, false, false);
            }
        }
        try
        {
            using var ms = new MemoryStream(bytes.ToArray(), writable: false);
            var xml = OfdXml.Load(ms, 2 * 1024 * 1024, 32);
            var root = xml.Root;
            if (root is null) return new(false, "XML machine-readable payload has no root element.", false, false, false);
            var hasHeader = HasXmlFields(root, "Header", ["Version", "CreatedAt", "ModifiedAt"]);
            var hasMetadata = HasXmlFields(root, "Metadata", ["DocumentProperty", "Creator", "Keywords"]);
            var hasIdentity = HasXmlFields(root, "Identity", ["RecordType", "SecurityLevel", "UniqueId"]);
            var ok = hasHeader && hasMetadata && hasIdentity;
            return new(ok, ok ? null : "XML payload missing required §7.5.c sections (Header/Metadata/Identity).", hasHeader, hasMetadata, hasIdentity);
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException)
        {
            return new(false, "Malformed XML payload: " + ex.Message, false, false, false);
        }
    }

    private static bool HasJsonFields(JsonElement root, string sectionName, string[] requiredFields)
    {
        if (!TryGetPropertyIgnoreCase(root, sectionName, out var section) || section.ValueKind != JsonValueKind.Object)
            return false;
        foreach (var field in requiredFields)
        {
            if (!TryGetPropertyIgnoreCase(section, field, out var val)) return false;
            if (val.ValueKind == JsonValueKind.Null) return false;
            if (val.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(val.GetString())) return false;
            if (val.ValueKind == JsonValueKind.Array && val.GetArrayLength() == 0) return false;
        }
        return true;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static bool HasXmlFields(XElement root, string sectionName, string[] requiredFields)
    {
        var section = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(sectionName, StringComparison.OrdinalIgnoreCase));
        if (section is null) return false;
        foreach (var field in requiredFields)
        {
            var el = section.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(field, StringComparison.OrdinalIgnoreCase));
            if (el is null) return false;
            if (!el.HasElements && string.IsNullOrWhiteSpace(el.Value)) return false;
        }
        return true;
    }
}

/// <summary>Internal or external attachment specification per GB/T 48666-2026 §7.4.</summary>
public sealed record OfdHAttachmentSpec(
    string Id,
    string Name,
    string Format,
    byte[]? Content = null,
    string? ExternalUri = null,
    string? Usage = null)
{
    public const long DefaultEmbeddedSizeLimitBytes = 512L * 1024 * 1024;
}

/// <summary>Options for packaging a document as GB/T 48666-2026 compliant OFD-H.</summary>
public sealed record OfdHPackageOptions(OfdHMetadata Metadata)
{
    public OfdHMachineReadableDocument? MachineReadable { get; init; }
    public IReadOnlyList<OfdHAttachmentSpec>? Attachments { get; init; }
    public OfdSignContainerOptions? SignContainer { get; init; }
    public string? SignatureDateTime { get; init; }
    public IReadOnlyList<OfdStampAnnotSpec>? StampAnnots { get; init; }
    public bool Linearize { get; init; } = true;
    public bool NormalizeResourcePlacement { get; init; } = true;
    public bool SplitSinglePageResources { get; init; } = true;
    public bool ConvertUnsupportedImagesToPng { get; init; } = true;
    public bool AutoSubsetFonts { get; init; } = true;
    public bool EnablePostSignAnnotations { get; init; } = false;
    public Func<byte[], byte[]>? TimestampTokenProvider { get; init; }
    public IReadOnlyList<OfdHMediaLinkSpec>? MediaLinks { get; init; }
    public bool IncludeEntryManifest { get; init; } = false;
    public long EmbeddedMediaThresholdBytes { get; init; } = OfdHAttachmentSpec.DefaultEmbeddedSizeLimitBytes;
}

/// <summary>Post-sign or pre-sign annotation record per GB/T 48666-2026 §3.12 / §5.3.3 / §6.3.f.</summary>
public sealed record OfdHAnnotationRecord(
    int PageNumber,
    Box Boundary,
    string Creator,
    string Content,
    DateOnly? LastModDate = null,
    string SubType = "Text",
    string? Id = null);

/// <summary>Decoded annotation entry returned when listing or searching OFD-H annotations.</summary>
public sealed record OfdHAnnotationHit(
    int PageNumber,
    string Id,
    string Creator,
    string? LastModDate,
    string Content,
    Box? Boundary);

/// <summary>Options for patient-level OFD-H document combination and exchange de-identification (§3.10 / §5.3.2).</summary>
public sealed record OfdHCombineOptions(OfdHMetadata Metadata)
{
    public bool StripMachineReadable { get; init; } = false;
    public bool DeIdentifyMetadata { get; init; } = false;
    public string? AnonymizedPatientId { get; init; }
    public OfdSignContainerOptions? ReSignContainer { get; init; }
    public IReadOnlyList<OfdStampAnnotSpec>? StampAnnots { get; init; }
    public string? SignatureDateTime { get; init; }
    public bool Linearize { get; init; } = true;
    public bool EnablePostSignAnnotations { get; init; } = false;
    public Func<byte[], byte[]>? TimestampTokenProvider { get; init; }
}

/// <summary>Clickable internal multimedia/page jump or external attachment URI link per GB/T 48666-2026 §7.3.f.</summary>
public sealed record OfdHMediaLinkSpec(
    int PageNumber,
    Box Boundary,
    string? ExternalUri = null,
    int? TargetPageNumber = null,
    string? AttachmentId = null,
    string? Title = null);

/// <summary>Mandatory clinical traceability metadata retained when converting DICOM images per §7.2.d.</summary>
public sealed record OfdHDicomImageInfo(
    string PatientId,
    DateTimeOffset StudyTime,
    string BodyPart,
    string? Modality = null,
    string? StudyInstanceUid = null)
{
    public IReadOnlyDictionary<string, string> ToCustomData()
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DicomPatientID"] = PatientId,
            ["DicomStudyTime"] = StudyTime.ToString("O"),
            ["DicomBodyPart"] = BodyPart
        };
        if (!string.IsNullOrWhiteSpace(Modality)) dict["DicomModality"] = Modality;
        if (!string.IsNullOrWhiteSpace(StudyInstanceUid)) dict["DicomStudyUID"] = StudyInstanceUid;
        return dict;
    }
}

/// <summary>Metadata revision entry stored as <c>Doc_0/DocInfo_N.xml</c> per GB/T 48666-2026 Table 1 / §7.1.c.</summary>
public sealed record OfdHDocInfoRevision(
    string Id,
    OfdHMetadata Metadata,
    string? Reason = null,
    DateTimeOffset? RevisedAt = null);

/// <summary>Single OCR word box placed on the invisible Body layer of a double-layer scanned EMR (§3.11 &amp; §7.3.e).</summary>
public sealed record OfdHOcrWord(string Text, double XMm, double YMm, double WidthMm, double HeightMm, double FontSizeMm = 3.5);

/// <summary>Page descriptor for constructing a double-layer scanned EMR OFD-H (§3.11 &amp; §7.3.e).</summary>
public sealed record OfdHDoubleLayerPage(
    byte[] ScanImageBytes,
    string ImageFormat,
    double WidthMm,
    double HeightMm,
    IReadOnlyList<OfdHOcrWord> OcrWords);

/// <summary>Summary metadata read back from an OFD-H document.</summary>
public sealed record OfdHDocumentInfo(
    string DocType,
    string Version,
    int PageCount,
    OfdHMetadata? Metadata,
    IReadOnlyList<string> CustomTagPaths,
    IReadOnlyList<string> AttachmentNames,
    int SignatureCount,
    bool IsEncrypted,
    bool IsLinearized);

/// <summary>Result of a single GB/T 48666-2026 clause check.</summary>
public sealed record OfdHClauseResult(
    string RuleId,
    string Clause,
    string Title,
    OfdHClauseStatus Status,
    string Summary,
    IReadOnlyList<string> Details);

/// <summary>Full GB/T 48666-2026 compliance evaluation report.</summary>
public sealed record OfdHValidationReport(
    bool AllRequiredPassed,
    bool EvaluationCompleted,
    string Standard,
    string? DetectedDocType,
    string? DetectedVersion,
    IReadOnlyList<OfdHClauseResult> Clauses,
    ArchivePreflightReport? BaseArchiveReport);
