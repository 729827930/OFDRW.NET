using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Tool;

namespace Ofdrw.Medical;

/// <summary>Built-in clinical document schema profiles for GB/T 48666-2026 §7.5 machine-readable payloads.</summary>
public enum OfdHMedicalRecordProfile
{
    /// <summary>Automatically detect the clinical profile from <c>RecordType</c> metadata or payload <c>Identity/RecordType</c>.</summary>
    Auto = 0,
    /// <summary>Medical orders (医嘱单 / 长期医嘱单 / 临时医嘱单).</summary>
    MedicalOrders = 1,
    /// <summary>Progress notes (病程记录).</summary>
    ProgressNote = 2,
    /// <summary>Admission record (入院记录).</summary>
    AdmissionRecord = 3,
    /// <summary>Discharge summary (出院小结).</summary>
    DischargeSummary = 4
}

/// <summary>Context passed to pluggable <see cref="IOfdHMachineReadableValidator"/> implementations.</summary>
/// <param name="PartPath">Package-relative part path of the machine-readable XML or JSON payload.</param>
/// <param name="Format">Declared or detected payload format.</param>
/// <param name="RawBytes">Raw UTF-8 bytes of the payload.</param>
/// <param name="RecordType">Optional record type resolved from document metadata or payload identity.</param>
/// <param name="TagTypeId">Optional <c>CustomTag/@TypeID</c> value when stored as a custom tag.</param>
/// <param name="DocumentMetadata">Parsed document-level <see cref="OfdHMetadata"/> when available.</param>
public sealed record OfdHMachineReadableContext(
    string PartPath,
    OfdHMachineReadableFormat Format,
    ReadOnlyMemory<byte> RawBytes,
    string? RecordType,
    string? TagTypeId,
    OfdHMetadata? DocumentMetadata);

/// <summary>Single diagnostic finding emitted by a machine-readable schema validator.</summary>
/// <param name="Code">Stable rule/issue code.</param>
/// <param name="FieldPath">Field or section path associated with the issue.</param>
/// <param name="Message">Human-readable issue explanation.</param>
/// <param name="IsWarning">When <c>true</c>, treated as a non-blocking warning rather than a compliance failure.</param>
public sealed record OfdHSchemaIssue(
    string Code,
    string FieldPath,
    string Message,
    bool IsWarning = false);

/// <summary>Outcome returned by an <see cref="IOfdHMachineReadableValidator"/> execution.</summary>
/// <param name="ValidatorName">Validator display name.</param>
/// <param name="MatchedProfile">Clinical profile name matched for this payload, if any.</param>
/// <param name="IsValid">True when no blocking (non-warning) issues were found.</param>
/// <param name="Issues">All diagnostic issues emitted during validation.</param>
public sealed record OfdHSchemaValidationResult(
    string ValidatorName,
    string? MatchedProfile,
    bool IsValid,
    IReadOnlyList<OfdHSchemaIssue> Issues);

/// <summary>Pluggable contract for validating hospital, provincial, WS/T 500, CDA, or FHIR machine-readable medical record schemas.</summary>
public interface IOfdHMachineReadableValidator
{
    /// <summary>Stable validator name shown in compliance reports.</summary>
    string Name { get; }

    /// <summary>Validates a single machine-readable XML or JSON payload against domain rules.</summary>
    /// <param name="context">Payload bytes and document metadata context.</param>
    /// <returns>Validation result containing any warnings or blocking issues.</returns>
    OfdHSchemaValidationResult Validate(OfdHMachineReadableContext context);
}

/// <summary>Options controlling <see cref="OfdHValidator.Validate(byte[], OfdHValidationOptions)"/>.</summary>
public sealed record OfdHValidationOptions
{
    /// <summary>Optional certificate trust anchor options used when verifying signatures and timestamps.</summary>
    public OfdTrustVerificationOptions? Trust { get; init; }

    /// <summary>Embedded media size threshold in bytes above which a warning recommends external attachments (§7.4.c).</summary>
    public long MediaThresholdBytes { get; init; } = OfdHAttachmentSpec.DefaultEmbeddedSizeLimitBytes;

    /// <summary>When <c>true</c> (default), performs byte-level container and codec header inspection for audio/video assets (§7.2.e/f).</summary>
    public bool InspectMediaHeaders { get; init; } = true;

    /// <summary>Optional pluggable schema validators executed on discovered XML/JSON machine-readable payloads (§7.5).</summary>
    public IReadOnlyList<IOfdHMachineReadableValidator>? SchemaValidators { get; init; }

    /// <summary>Creates options pre-configured with the built-in hospital document schema validator and optional WS/T 500 validator.</summary>
    /// <param name="trust">Optional trust verification options.</param>
    /// <param name="profile">Built-in clinical profile selection (defaults to auto-detection).</param>
    /// <param name="includeWst500">When <c>true</c>, also attaches <see cref="OfdHWst500SchemaValidator"/>.</param>
    /// <param name="extraValidators">Additional custom validators to run alongside the built-in ones.</param>
    /// <returns>Configured <see cref="OfdHValidationOptions"/> instance.</returns>
    public static OfdHValidationOptions WithBuiltInMedicalSchemas(
        OfdTrustVerificationOptions? trust = null,
        OfdHMedicalRecordProfile profile = OfdHMedicalRecordProfile.Auto,
        bool includeWst500 = false,
        params IOfdHMachineReadableValidator[] extraValidators)
    {
        var list = new List<IOfdHMachineReadableValidator> { new OfdHBuiltInMedicalSchemaValidator(profile) };
        if (includeWst500) list.Add(new OfdHWst500SchemaValidator());
        if (extraValidators is { Length: > 0 }) list.AddRange(extraValidators);
        return new OfdHValidationOptions
        {
            Trust = trust,
            SchemaValidators = Array.AsReadOnly(list.ToArray())
        };
    }
}

/// <summary>
/// Built-in schema validator covering 4 common hospital clinical document profiles:
/// 医嘱单 (<see cref="OfdHMedicalRecordProfile.MedicalOrders"/>),
/// 病程记录 (<see cref="OfdHMedicalRecordProfile.ProgressNote"/>),
/// 入院记录 (<see cref="OfdHMedicalRecordProfile.AdmissionRecord"/>), and
/// 出院小结 (<see cref="OfdHMedicalRecordProfile.DischargeSummary"/>).
/// </summary>
public sealed class OfdHBuiltInMedicalSchemaValidator : IOfdHMachineReadableValidator
{
    private readonly OfdHMedicalRecordProfile profile;
    private readonly bool requireMatchedProfile;

    /// <summary>Initializes a new built-in hospital document schema validator.</summary>
    /// <param name="profile">Target profile or <see cref="OfdHMedicalRecordProfile.Auto"/> to detect from metadata/payload.</param>
    /// <param name="requireMatchedProfile">When <c>true</c>, fails if auto-detection cannot match one of the 4 built-in profiles.</param>
    public OfdHBuiltInMedicalSchemaValidator(
        OfdHMedicalRecordProfile profile = OfdHMedicalRecordProfile.Auto,
        bool requireMatchedProfile = false)
    {
        this.profile = profile;
        this.requireMatchedProfile = requireMatchedProfile;
    }

    /// <inheritdoc />
    public string Name => "BuiltInMedicalSchema";

    /// <inheritdoc />
    public OfdHSchemaValidationResult Validate(OfdHMachineReadableContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var issues = new List<OfdHSchemaIssue>();

        if (!OfdHSchemaFieldReader.TryLoad(context, out var reader, out var loadError))
        {
            issues.Add(new OfdHSchemaIssue("SCHEMA_PARSE_ERROR", context.PartPath, loadError ?? "机读文件解析失败。"));
            return new OfdHSchemaValidationResult(Name, null, false, issues);
        }

        using (reader)
        {
            var effectiveRecordType = context.RecordType
                ?? reader.FindFirstValue(["RecordType", "文件类型"])
                ?? context.DocumentMetadata?.RecordType;

            var matched = profile == OfdHMedicalRecordProfile.Auto
                ? DetectProfile(effectiveRecordType)
                : profile;

            if (matched is null)
            {
                issues.Add(new OfdHSchemaIssue(
                    "SCHEMA_PROFILE_UNMATCHED",
                    "Identity/RecordType",
                    $"未能根据文书类型 '{effectiveRecordType ?? "(空)"}' 匹配内置医疗文书模板。",
                    IsWarning: !requireMatchedProfile));
                return new OfdHSchemaValidationResult(Name, null, !requireMatchedProfile, issues);
            }

            switch (matched.Value)
            {
                case OfdHMedicalRecordProfile.MedicalOrders:
                    RequireField(reader, issues, "ORDER_ITEM", "Content/Order", ["Order", "Orders", "OrderItem", "医嘱", "Name", "OrderName", "OrderContent", "医嘱内容", "项目名称"], "医嘱单缺少医嘱项目/内容字段。");
                    RequireField(reader, issues, "ORDER_EXEC_DETAIL", "Content/Dose|Frequency|Time", ["Dose", "Dosage", "Frequency", "StartTime", "Time", "剂量", "频次", "时间", "用法"], "医嘱单缺少剂量、频次、用法或时间等执行要素。");
                    break;

                case OfdHMedicalRecordProfile.ProgressNote:
                    RequireField(reader, issues, "PROGRESS_TIME", "Content/RecordTime", ["RecordTime", "NoteTime", "Date", "记录时间"], "病程记录缺少记录时间字段。");
                    RequireField(reader, issues, "PROGRESS_NOTE", "Content/ClinicalNote", ["ClinicalNote", "Course", "Assessment", "Note", "病情记录", "病程内容"], "病程记录缺少病情记录/病程内容字段。");
                    RequireField(reader, issues, "PROGRESS_PHYSICIAN", "Content/Physician", ["Physician", "Doctor", "Recorder", "Author", "记录医师", "医师"], "病程记录缺少记录医师字段。");
                    break;

                case OfdHMedicalRecordProfile.AdmissionRecord:
                    RequireField(reader, issues, "ADMISSION_COMPLAINT", "Content/ChiefComplaint", ["ChiefComplaint", "主诉"], "入院记录缺少主诉字段。");
                    RequireField(reader, issues, "ADMISSION_ILLNESS", "Content/PresentIllness", ["PresentIllness", "HistoryOfPresentIllness", "现病史"], "入院记录缺少现病史字段。");
                    RequireField(reader, issues, "ADMISSION_DIAGNOSIS", "Content/PreliminaryDiagnosis", ["PreliminaryDiagnosis", "Diagnosis", "初步诊断", "诊断"], "入院记录缺少初步诊断字段。");
                    break;

                case OfdHMedicalRecordProfile.DischargeSummary:
                    RequireField(reader, issues, "DISCHARGE_ADMISSION", "Content/AdmissionDate|AdmissionDiagnosis", ["AdmissionDate", "AdmissionDiagnosis", "入院日期", "入院诊断"], "出院小结缺少入院日期或入院诊断字段。");
                    RequireField(reader, issues, "DISCHARGE_DIAGNOSIS", "Content/DischargeDiagnosis", ["DischargeDiagnosis", "出院诊断"], "出院小结缺少出院诊断字段。");
                    RequireField(reader, issues, "DISCHARGE_COURSE", "Content/TreatmentSummary", ["TreatmentSummary", "HospitalCourse", "诊疗经过"], "出院小结缺少诊疗经过字段。");
                    RequireField(reader, issues, "DISCHARGE_ORDERS", "Content/DischargeOrders", ["DischargeOrders", "DischargeAdvice", "出院医嘱"], "出院小结缺少出院医嘱字段。");
                    break;
            }

            var isValid = issues.All(i => i.IsWarning);
            return new OfdHSchemaValidationResult(Name, matched.Value.ToString(), isValid, Array.AsReadOnly(issues.ToArray()));
        }
    }

    private static OfdHMedicalRecordProfile? DetectProfile(string? recordType)
    {
        if (string.IsNullOrWhiteSpace(recordType)) return null;
        if (recordType.Contains("医嘱", StringComparison.OrdinalIgnoreCase) || recordType.Contains("Order", StringComparison.OrdinalIgnoreCase))
            return OfdHMedicalRecordProfile.MedicalOrders;
        if (recordType.Contains("病程", StringComparison.OrdinalIgnoreCase) || recordType.Contains("Progress", StringComparison.OrdinalIgnoreCase))
            return OfdHMedicalRecordProfile.ProgressNote;
        if (recordType.Contains("入院", StringComparison.OrdinalIgnoreCase) || recordType.Contains("Admission", StringComparison.OrdinalIgnoreCase))
            return OfdHMedicalRecordProfile.AdmissionRecord;
        if (recordType.Contains("出院", StringComparison.OrdinalIgnoreCase) || recordType.Contains("Discharge", StringComparison.OrdinalIgnoreCase))
            return OfdHMedicalRecordProfile.DischargeSummary;
        return null;
    }

    private static void RequireField(
        OfdHSchemaFieldReader reader,
        List<OfdHSchemaIssue> issues,
        string code,
        string fieldPath,
        string[] aliases,
        string message)
    {
        if (!reader.HasNonEmptyField(aliases, searchContentOnly: true))
            issues.Add(new OfdHSchemaIssue(code, fieldPath, message));
    }
}

/// <summary>
/// WS/T 500 clinical dataset convention validator with an optional custom rule callback hook
/// for hospital-specific or provincial electronic medical record standards.
/// </summary>
public sealed class OfdHWst500SchemaValidator : IOfdHMachineReadableValidator
{
    private readonly bool requireDatasetCode;
    private readonly Func<OfdHMachineReadableContext, IEnumerable<OfdHSchemaIssue>>? customRuleEvaluator;

    /// <summary>Initializes a new WS/T 500 schema validator.</summary>
    /// <param name="requireDatasetCode">When <c>true</c>, fails if no <c>DatasetCode</c> (<c>HDSD00.*</c>) is declared.</param>
    /// <param name="customRuleEvaluator">Optional hospital/provincial rule extension callback.</param>
    public OfdHWst500SchemaValidator(
        bool requireDatasetCode = false,
        Func<OfdHMachineReadableContext, IEnumerable<OfdHSchemaIssue>>? customRuleEvaluator = null)
    {
        this.requireDatasetCode = requireDatasetCode;
        this.customRuleEvaluator = customRuleEvaluator;
    }

    /// <inheritdoc />
    public string Name => "WST500";

    /// <inheritdoc />
    public OfdHSchemaValidationResult Validate(OfdHMachineReadableContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var issues = new List<OfdHSchemaIssue>();

        if (!OfdHSchemaFieldReader.TryLoad(context, out var reader, out var loadError))
        {
            issues.Add(new OfdHSchemaIssue("WST500_PARSE_ERROR", context.PartPath, loadError ?? "机读文件解析失败。"));
            return new OfdHSchemaValidationResult(Name, null, false, issues);
        }

        string? datasetCode;
        using (reader)
        {
            datasetCode = reader.FindFirstValue(["DatasetCode", "DataSetCode", "数据集编码"]);
            if (string.IsNullOrWhiteSpace(datasetCode))
            {
                if (requireDatasetCode)
                    issues.Add(new OfdHSchemaIssue("WST500_DATASET_MISSING", "DatasetCode", "WS/T 500 校验要求提供数据集编码（如 HDSD00.11/13/14/16）。"));
                else
                    issues.Add(new OfdHSchemaIssue("WST500_DATASET_MISSING", "DatasetCode", "未声明 WS/T 500 数据集编码（HDSD00.*）。", IsWarning: true));
            }
            else if (!datasetCode.Trim().StartsWith("HDSD00.", StringComparison.OrdinalIgnoreCase)
                     || datasetCode.Trim().Length < 9)
            {
                issues.Add(new OfdHSchemaIssue("WST500_DATASET_FORMAT", "DatasetCode", $"WS/T 500 数据集编码 '{datasetCode}' 格式无效（应以 HDSD00. 开头，如 HDSD00.13）。"));
            }

            var orgCode = context.DocumentMetadata?.OrganizationCode ?? reader.FindFirstValue(["OrganizationCode", "医疗机构代码"]);
            if (string.IsNullOrWhiteSpace(orgCode))
                issues.Add(new OfdHSchemaIssue("WST500_ORG_MISSING", "OrganizationCode", "建议提供医疗机构组织机构代码（OrganizationCode）。", IsWarning: true));

            var patientId = context.DocumentMetadata?.PatientId ?? reader.FindFirstValue(["PatientID", "PatientId", "患者标识"]);
            if (string.IsNullOrWhiteSpace(patientId))
                issues.Add(new OfdHSchemaIssue("WST500_PATIENT_MISSING", "PatientID", "建议提供患者唯一标识（PatientID）。", IsWarning: true));
        }

        if (customRuleEvaluator is not null)
        {
            var customIssues = customRuleEvaluator(context);
            if (customIssues is not null)
                issues.AddRange(customIssues);
        }

        var isValid = issues.All(i => i.IsWarning);
        return new OfdHSchemaValidationResult(Name, datasetCode, isValid, Array.AsReadOnly(issues.ToArray()));
    }
}

/// <summary>Bounded helper that inspects XML or JSON machine-readable payloads for case-insensitive field aliases.</summary>
internal sealed class OfdHSchemaFieldReader : IDisposable
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private readonly XElement? xmlRoot;
    private readonly XElement? xmlContent;
    private readonly JsonDocument? jsonDoc;
    private readonly JsonElement? jsonContent;

    private OfdHSchemaFieldReader(XElement? xmlRoot, XElement? xmlContent, JsonDocument? jsonDoc, JsonElement? jsonContent)
    {
        this.xmlRoot = xmlRoot;
        this.xmlContent = xmlContent;
        this.jsonDoc = jsonDoc;
        this.jsonContent = jsonContent;
    }

    public static bool TryLoad(OfdHMachineReadableContext context, out OfdHSchemaFieldReader reader, out string? error)
    {
        reader = new OfdHSchemaFieldReader(null, null, null, null);
        if (context.RawBytes.IsEmpty)
        {
            error = "机读文件为空。";
            return false;
        }

        string text;
        try { text = StrictUtf8.GetString(context.RawBytes.Span); }
        catch (DecoderFallbackException)
        {
            error = "机读文件不是有效 UTF-8 编码。";
            return false;
        }
        if (text.StartsWith('\uFEFF')) text = text[1..];

        if (context.Format == OfdHMachineReadableFormat.Json)
        {
            try
            {
                var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    doc.Dispose();
                    error = "JSON 机读文件根节点必须为对象。";
                    return false;
                }
                JsonElement? content = null;
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Name.Equals("Content", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Object)
                    {
                        content = prop.Value;
                        break;
                    }
                }
                reader = new OfdHSchemaFieldReader(null, null, doc, content);
                error = null;
                return true;
            }
            catch (JsonException ex)
            {
                error = "JSON 解析失败: " + ex.Message;
                return false;
            }
        }

        try
        {
            using var ms = new MemoryStream(context.RawBytes.ToArray(), writable: false);
            var xml = OfdXml.Load(ms, 2 * 1024 * 1024, 32);
            var root = xml.Root;
            if (root is null)
            {
                error = "XML 机读文件缺少根节点。";
                return false;
            }
            var content = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("Content", StringComparison.OrdinalIgnoreCase));
            reader = new OfdHSchemaFieldReader(root, content, null, null);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException)
        {
            error = "XML 解析失败: " + ex.Message;
            return false;
        }
    }

    public bool HasNonEmptyField(string[] aliases, bool searchContentOnly)
    {
        if (xmlRoot is not null)
        {
            var scope = searchContentOnly && xmlContent is not null ? xmlContent : xmlRoot;
            return FindXmlElement(scope, aliases) is not null;
        }
        if (jsonDoc is not null)
        {
            var scope = searchContentOnly && jsonContent is { } jc ? jc : jsonDoc.RootElement;
            return FindJsonValue(scope, aliases, depth: 0) is not null;
        }
        return false;
    }

    public string? FindFirstValue(string[] aliases)
    {
        if (xmlRoot is not null)
        {
            var el = FindXmlElement(xmlRoot, aliases);
            if (el is null) return null;
            return el.HasElements ? el.Name.LocalName : el.Value.Trim();
        }
        if (jsonDoc is not null)
            return FindJsonValue(jsonDoc.RootElement, aliases, depth: 0);
        return null;
    }

    private static XElement? FindXmlElement(XElement scope, string[] aliases)
    {
        foreach (var el in scope.DescendantsAndSelf())
        {
            if (aliases.Any(a => el.Name.LocalName.Equals(a, StringComparison.OrdinalIgnoreCase)))
            {
                if (el.HasElements || !string.IsNullOrWhiteSpace(el.Value))
                    return el;
            }
        }
        return null;
    }

    private static string? FindJsonValue(JsonElement element, string[] aliases, int depth)
    {
        if (depth > 16) return null;
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (aliases.Any(a => prop.Name.Equals(a, StringComparison.OrdinalIgnoreCase)))
                {
                    var val = prop.Value;
                    if (val.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(val.GetString()))
                        return val.GetString()!.Trim();
                    if (val.ValueKind == JsonValueKind.Number)
                        return val.GetRawText();
                    if (val.ValueKind == JsonValueKind.Object && val.EnumerateObject().Any())
                        return prop.Name;
                    if (val.ValueKind == JsonValueKind.Array && val.GetArrayLength() > 0)
                        return prop.Name;
                }
            }
            foreach (var prop in element.EnumerateObject())
            {
                if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    var found = FindJsonValue(prop.Value, aliases, depth + 1);
                    if (found is not null) return found;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var i = 0;
            foreach (var item in element.EnumerateArray())
            {
                if (++i > 64) break;
                var found = FindJsonValue(item, aliases, depth + 1);
                if (found is not null) return found;
            }
        }
        return null;
    }

    public void Dispose() => jsonDoc?.Dispose();
}
