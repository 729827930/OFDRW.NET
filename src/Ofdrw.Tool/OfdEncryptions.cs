using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Tool;

/// <summary>Bounded managed OFD Encryptions.xml decryption-entry descriptor structure (GM/T 0099-2020
/// 附录 C.3, 图 C.2 / 表 C.2). Read AND write of the Encryptions/EncryptInfo/Provider/Parameters/Parameter
/// metadata that lists each encryption operation and points at its decryptseed.dat (increment 299) and
/// entriesmap.dat (increment 301). This is ONLY the XML structure layer: it performs NO crypto, NO package
/// orchestration, NO content encryption/decryption and NO path resolution — DecryptSeedLoc/EntriesMapLoc/ID
/// are carried as opaque references. It reuses <see cref="OfdXml"/> for bounded OFD XML IO.
///
/// <para>Faithful to upstream ofdrw-core Encryptions/CT_EncryptInfo/Provider (which overrides the signature
/// Provider's ProviderName attribute to Name) /signatures.sig.Parameters/Parameter, but deliberately stricter
/// and narrower (documented): ID/EncryptScope/DecryptSeedLoc/EntriesMapLoc/Provider.Name are required and
/// non-empty; Provider is required; EncryptDate, when present, must match yyyy-MM-dd'T'HH:mm:ss exactly;
/// ExtendData, when present, must be canonical basic Base64 without whitespace; optional attributes
/// (Relative/Company/Version/ProtocolVer/Parameter.Type) must be non-empty when present; every field has an
/// explicit budget. An empty Encryptions root is allowed (mirrors upstream before addEncryptInfo).</para>
///
/// <para>Canonical write order: Encryptions children EncryptInfo[]; EncryptInfo attributes ID, Relative?;
/// children Provider, EncryptScope, Parameters?, EncryptDate?, DecryptSeedLoc, EntriesMapLoc; Provider
/// attributes Name, Company?, Version?, ProtocolVer? and optional ExtendData child; Parameters children
/// Parameter[]; Parameter attributes Name, Type? and optional trimmed text Value. Serialization is
/// <see cref="OfdXml.Serialize"/> (compact, UTF-8 no BOM, xmlns:ofd, namespace http://www.ofdspec.org/2016).
/// Parse accepts any sibling order and normalizes to this canonical order on write; whitespace-only/empty
/// Parameter text normalizes to an absent Value (upstream getValue uses getTextTrim). Consequently
/// ToXml(Parse(canonical)) == canonical byte-for-byte, while non-canonical input is normalized rather than
/// rejected (except for the strict refusals above). No network; callers supply their own synthetic metadata.</para></summary>
public static class OfdEncryptions
{
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss";

    /// <summary>Parse bounded Encryptions.xml bytes into an immutable <see cref="EncryptionsRecord"/>.
    /// Refuses malformed XML, foreign namespaces, unknown fields/attributes, non-canonical Base64, missing
    /// required fields, a malformed EncryptDate and any budget violation.</summary>
    public static EncryptionsRecord Parse(byte[] xml, EncryptionsLimits? limits = null)
    {
        var l = Resolve(limits);
        ArgumentNullException.ThrowIfNull(xml);
        using var stream = new MemoryStream(xml, writable: false);
        var document = OfdXml.Load(stream, l.MaxXmlCharacters);
        var root = OfdXml.RequireRoot(document, "Encryptions");
        Bounds(root, 1 + l.MaxEncryptInfos * (8 + l.MaxParameters));
        Shape(root, "Encryptions", "", "EncryptInfo");

        var infos = new List<EncryptionsInfo>();
        foreach (var node in root.Elements(OfdXml.Namespace + "EncryptInfo"))
        {
            if (infos.Count >= l.MaxEncryptInfos) throw new InvalidDataException("OFD encryptions EncryptInfo count exceeded.");
            Shape(node, "EncryptInfo", "ID Relative", "Provider EncryptScope Parameters EncryptDate DecryptSeedLoc EntriesMapLoc");
            var id = node.RequireAttribute("ID");
            var relative = (string?)node.Attribute("Relative");
            var provider = ParseProvider(One(node, "Provider", true)!, l);
            var scope = RequiredTrimmed(One(node, "EncryptScope", true)!, "EncryptScope", l);
            IReadOnlyList<EncryptionsParameter>? parameters = null;
            if (One(node, "Parameters", false) is { } parametersElement)
            {
                Shape(parametersElement, "Parameters", "", "Parameter");
                var list = new List<EncryptionsParameter>();
                foreach (var p in parametersElement.Elements(OfdXml.Namespace + "Parameter"))
                {
                    if (list.Count >= l.MaxParameters) throw new InvalidDataException("OFD encryptions Parameter count exceeded.");
                    Shape(p, "Parameter", "Name Type", "", true);
                    var name = p.RequireAttribute("Name");
                    var type = (string?)p.Attribute("Type");
                    var text = p.Value.Trim();
                    var value = text.Length == 0 ? null : text;
                    ValidateParameter(name, type, value, l);
                    list.Add(new EncryptionsParameter(name, type, value));
                }
                parameters = Array.AsReadOnly(list.ToArray());
            }
            string? encryptDate = null;
            if (One(node, "EncryptDate", false) is { } dateElement)
            {
                Shape(dateElement, "EncryptDate", "", "", true);
                encryptDate = ValidateDate(dateElement.Value.Trim(), l);
            }
            var seedLoc = RequiredTrimmed(One(node, "DecryptSeedLoc", true)!, "DecryptSeedLoc", l);
            var mapLoc = RequiredTrimmed(One(node, "EntriesMapLoc", true)!, "EntriesMapLoc", l);
            ValidateInfo(id, relative, scope, seedLoc, mapLoc, l);
            infos.Add(new EncryptionsInfo(id, relative, provider, scope, parameters, encryptDate, seedLoc, mapLoc));
        }
        return new EncryptionsRecord(Array.AsReadOnly(infos.ToArray()));
    }

    /// <summary>Serialize a validated <see cref="EncryptionsRecord"/> to canonical Encryptions.xml bytes
    /// (compact UTF-8 no BOM, xmlns:ofd). The output re-parses to an equal record and is byte-stable.</summary>
    public static byte[] ToXml(EncryptionsRecord record, EncryptionsLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidateRecord(record, l);
        var root = OfdXml.Element("Encryptions");
        foreach (var info in record.EncryptInfos)
        {
            var element = OfdXml.Element("EncryptInfo", new XAttribute("ID", info.Id));
            if (info.Relative != null) element.SetAttributeValue("Relative", info.Relative);
            var provider = OfdXml.Element("Provider", new XAttribute("Name", info.Provider.Name));
            if (info.Provider.Company != null) provider.SetAttributeValue("Company", info.Provider.Company);
            if (info.Provider.Version != null) provider.SetAttributeValue("Version", info.Provider.Version);
            if (info.Provider.ProtocolVer != null) provider.SetAttributeValue("ProtocolVer", info.Provider.ProtocolVer);
            if (info.Provider.ExtendData != null) provider.Add(OfdXml.Element("ExtendData", Convert.ToBase64String(info.Provider.ExtendData)));
            element.Add(provider);
            element.Add(OfdXml.Element("EncryptScope", info.EncryptScope));
            if (info.Parameters != null)
            {
                var parametersElement = OfdXml.Element("Parameters");
                foreach (var parameter in info.Parameters)
                {
                    var pe = OfdXml.Element("Parameter", new XAttribute("Name", parameter.Name));
                    if (parameter.Type != null) pe.SetAttributeValue("Type", parameter.Type);
                    var value = parameter.Value?.Trim();
                    if (!string.IsNullOrEmpty(value)) pe.Value = value;
                    parametersElement.Add(pe);
                }
                element.Add(parametersElement);
            }
            if (info.EncryptDate != null) element.Add(OfdXml.Element("EncryptDate", info.EncryptDate));
            element.Add(OfdXml.Element("DecryptSeedLoc", info.DecryptSeedLoc));
            element.Add(OfdXml.Element("EntriesMapLoc", info.EntriesMapLoc));
            root.Add(element);
        }
        return OfdXml.Serialize(OfdXml.Document(root));
    }

    /// <summary>The largest numeric EncryptInfo ID, or 0 when none parses as an integer (mirrors upstream
    /// Encryptions.maxID, which ignores non-numeric IDs). A pure read-only projection over the record.</summary>
    public static int MaxId(EncryptionsRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var result = 0;
        foreach (var info in record.EncryptInfos)
        {
            if (int.TryParse(info.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > result)
                result = value;
        }
        return result;
    }

    private static EncryptionsProvider ParseProvider(XElement element, EncryptionsLimits l)
    {
        Shape(element, "Provider", "Name Company Version ProtocolVer", "ExtendData");
        var name = element.RequireAttribute("Name");
        var company = (string?)element.Attribute("Company");
        var version = (string?)element.Attribute("Version");
        var protocolVer = (string?)element.Attribute("ProtocolVer");
        byte[]? extendData = null;
        if (One(element, "ExtendData", false) is { } extendElement)
        {
            Shape(extendElement, "ExtendData", "", "", true);
            extendData = DecodeBase64(extendElement, "ExtendData", 1, l.MaxExtendDataBytes);
        }
        ValidateProvider(name, company, version, protocolVer, extendData, l);
        return new EncryptionsProvider(name, company, version, protocolVer, extendData);
    }

    private static EncryptionsLimits Resolve(EncryptionsLimits? limits)
    {
        var l = limits ?? new EncryptionsLimits();
        if (l.MaxEncryptInfos is < 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(limits), "OFD encryptions EncryptInfo budget must be 0..4096.");
        if (l.MaxParameters is < 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(limits), "OFD encryptions Parameter budget must be 0..4096.");
        if (l.MaxExtendDataBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "OFD encryptions ExtendData budget must be 1..64MiB.");
        if (l.MaxTextChars is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(limits), "OFD encryptions text budget must be 1..65536 chars.");
        if (l.MaxXmlCharacters is < 1 or > OfdXml.DefaultMaxCharacters) throw new ArgumentOutOfRangeException(nameof(limits), "OFD encryptions XML budget must be 1..16MiB chars.");
        return l;
    }

    private static string RequiredTrimmed(XElement element, string field, EncryptionsLimits l)
    {
        var text = element.Value.Trim();
        if (text.Length == 0 || text.Length > l.MaxTextChars) throw new InvalidDataException($"OFD encryptions {field} must be 1..MaxTextChars characters.");
        return text;
    }

    private static string ValidateDate(string text, EncryptionsLimits l)
    {
        if (text.Length == 0 || text.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions EncryptDate budget exceeded.");
        if (!DateTime.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date.ToString(DateFormat, CultureInfo.InvariantCulture) != text)
            throw new InvalidDataException("OFD encryptions EncryptDate must match yyyy-MM-dd'T'HH:mm:ss exactly.");
        return text;
    }

    private static void ValidateInfo(string id, string? relative, string scope, string seedLoc, string mapLoc, EncryptionsLimits l)
    {
        if (id.Length == 0 || id.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions ID must be 1..MaxTextChars characters.");
        if (relative != null && (relative.Length == 0 || relative.Length > l.MaxTextChars)) throw new InvalidDataException("OFD encryptions Relative must be 1..MaxTextChars characters when present.");
        if (scope.Length == 0 || scope.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions EncryptScope must be 1..MaxTextChars characters.");
        if (seedLoc.Length == 0 || seedLoc.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions DecryptSeedLoc must be 1..MaxTextChars characters.");
        if (mapLoc.Length == 0 || mapLoc.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions EntriesMapLoc must be 1..MaxTextChars characters.");
    }

    private static void ValidateProvider(string name, string? company, string? version, string? protocolVer, byte[]? extendData, EncryptionsLimits l)
    {
        if (name.Length == 0 || name.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions Provider Name must be 1..MaxTextChars characters.");
        foreach (var optional in new[] { company, version, protocolVer })
            if (optional != null && (optional.Length == 0 || optional.Length > l.MaxTextChars)) throw new InvalidDataException("OFD encryptions Provider optional attribute must be 1..MaxTextChars characters when present.");
        if (extendData != null && (extendData.Length == 0 || extendData.Length > l.MaxExtendDataBytes)) throw new InvalidDataException("OFD encryptions Provider ExtendData must be 1..MaxExtendDataBytes bytes when present.");
    }

    private static void ValidateParameter(string name, string? type, string? value, EncryptionsLimits l)
    {
        if (name.Length == 0 || name.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions Parameter Name must be 1..MaxTextChars characters.");
        if (type != null && (type.Length == 0 || type.Length > l.MaxTextChars)) throw new InvalidDataException("OFD encryptions Parameter Type must be 1..MaxTextChars characters when present.");
        if (value != null && value.Length > l.MaxTextChars) throw new InvalidDataException("OFD encryptions Parameter Value budget exceeded.");
    }

    private static void ValidateRecord(EncryptionsRecord record, EncryptionsLimits l)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.EncryptInfos is null) throw new ArgumentException("OFD encryptions EncryptInfos must not be null (may be empty).", nameof(record));
        if (record.EncryptInfos.Count > l.MaxEncryptInfos) throw new InvalidDataException("OFD encryptions EncryptInfo count exceeded.");
        foreach (var info in record.EncryptInfos)
        {
            if (info is null) throw new ArgumentException("OFD encryptions EncryptInfo must not be null.", nameof(record));
            ValidateInfo(info.Id, info.Relative, info.EncryptScope, info.DecryptSeedLoc, info.EntriesMapLoc, l);
            if (info.Provider is null) throw new ArgumentException("OFD encryptions Provider must not be null.", nameof(record));
            ValidateProvider(info.Provider.Name, info.Provider.Company, info.Provider.Version, info.Provider.ProtocolVer, info.Provider.ExtendData, l);
            if (info.Parameters != null)
            {
                if (info.Parameters.Count > l.MaxParameters) throw new InvalidDataException("OFD encryptions Parameter count exceeded.");
                foreach (var parameter in info.Parameters)
                {
                    if (parameter is null) throw new ArgumentException("OFD encryptions Parameter must not be null.", nameof(record));
                    ValidateParameter(parameter.Name, parameter.Type, parameter.Value, l);
                }
            }
            if (info.EncryptDate != null) ValidateDate(info.EncryptDate, l);
        }
    }

    private static byte[] DecodeBase64(XElement element, string field, int minBytes, int maxBytes)
    {
        var raw = element.Value;
        if (raw.Length == 0 || raw.Any(c => !(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/' or '=')))
            throw new InvalidDataException($"OFD encryptions {field} requires bounded basic Base64 without whitespace.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(raw); }
        catch (FormatException e) { throw new InvalidDataException($"OFD encryptions {field} Base64 is invalid.", e); }
        if (bytes.Length < minBytes || bytes.Length > maxBytes) throw new InvalidDataException($"OFD encryptions {field} size outside {minBytes}..{maxBytes} bytes.");
        if (Convert.ToBase64String(bytes) != raw) throw new InvalidDataException($"OFD encryptions {field} Base64 must be canonical.");
        return bytes;
    }

    private static void Bounds(XElement root, int maxNodes)
    {
        var nodes = 0;
        foreach (var element in root.DescendantsAndSelf())
        {
            if (++nodes > maxNodes) throw new InvalidDataException("OFD encryptions node budget exceeded.");
            foreach (var attribute in element.Attributes()) XmlConvert.VerifyXmlChars(attribute.Value);
            foreach (var text in element.Nodes().OfType<XText>()) XmlConvert.VerifyXmlChars(text.Value);
        }
    }

    private static XElement? One(XElement parent, string name, bool required)
    {
        var all = parent.Elements(OfdXml.Namespace + name).Take(2).ToArray();
        if (all.Length > 1 || (required && all.Length == 0)) throw new InvalidDataException("Missing/duplicate OFD encryptions field: " + name);
        return all.FirstOrDefault();
    }

    private static void Shape(XElement element, string name, string attrs, string children, bool text = false)
    {
        if (element.Name != OfdXml.Namespace + name
            || element.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || !attrs.Split(' ').Contains(a.Name.LocalName)))
            || element.Elements().Any(e => e.Name.Namespace != OfdXml.Namespace || !children.Split(' ').Contains(e.Name.LocalName)))
            throw new NotSupportedException("Unsupported OFD encryptions field/attribute: " + name);
        if (!text && element.Nodes().OfType<XText>().Any(t => t.Value.Any(c => c is not (' ' or '\t' or '\r' or '\n'))))
            throw new InvalidDataException("Unexpected OFD encryptions mixed text in " + name + ".");
    }
}

/// <summary>Input budgets for the bounded OFD Encryptions.xml structure; each over-limit input is explicitly
/// refused. Text budgets are UTF-16 chars; ExtendData budget is bytes; MaxXmlCharacters bounds the whole
/// document. MaxEncryptInfos/MaxParameters may be 0 (an empty Encryptions root / an empty Parameters).</summary>
public sealed record EncryptionsLimits(
    int MaxEncryptInfos = 256,
    int MaxParameters = 256,
    int MaxExtendDataBytes = 1024 * 1024,
    int MaxTextChars = 4096,
    long MaxXmlCharacters = 4 * 1024 * 1024);

/// <summary>One Parameters/Parameter entry (GM/T 0099-2020 表 C.2, signatures.sig.Parameter): a required Name,
/// an optional Type attribute and an optional Value (whitespace-only/empty text normalizes to null). Opaque
/// extension metadata; never interpreted here.</summary>
public sealed record EncryptionsParameter(string Name, string? Type, string? Value);

/// <summary>The required EncryptInfo/Provider component metadata (GM/T 0099-2020 表 C.2): required Name (the
/// crypto Provider overrides the signature ProviderName attribute), optional Company/Version/ProtocolVer and
/// an optional opaque canonical-Base64 ExtendData blob. No certificate or key material is parsed.</summary>
public sealed record EncryptionsProvider(string Name, string? Company, string? Version, string? ProtocolVer, byte[]? ExtendData);

/// <summary>One Encryptions/EncryptInfo encryption-operation record (GM/T 0099-2020 图 C.2): required non-empty
/// Id, optional Relative (previous operation Id for multi-encryption chaining), required Provider, required
/// EncryptScope, optional Parameters (null = absent element), optional EncryptDate (yyyy-MM-dd'T'HH:mm:ss),
/// and required opaque DecryptSeedLoc/EntriesMapLoc container paths.</summary>
public sealed record EncryptionsInfo(string Id, string? Relative, EncryptionsProvider Provider, string EncryptScope, IReadOnlyList<EncryptionsParameter>? Parameters, string? EncryptDate, string DecryptSeedLoc, string EntriesMapLoc);

/// <summary>An immutable Encryptions.xml decryption-entry record: a present (possibly empty) list of
/// EncryptInfo operations. The root file sits beside OFD.xml at the package root.</summary>
public sealed record EncryptionsRecord(IReadOnlyList<EncryptionsInfo> EncryptInfos);