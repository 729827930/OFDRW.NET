using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Tool;

/// <summary>Bounded managed OFD decryptseed.dat key-description XML structure (GM/T 0099-2020 附录 C.2,
/// 图 C.1). Read AND write of the DecyptSeed/UserInfo/ExtendParams/Parameter carrier that lists the
/// per-user wrapped file-encryption keys. This is ONLY the XML structure layer: it performs NO crypto,
/// NO package orchestration, NO entriesmap.dat / EncryptInfo / Encryptions handling and NO content
/// decryption (those are later increments). It composes the delivered <see cref="OfdFekProtection"/>
/// (increment 298) via a minimal carrier bridge, and reuses <see cref="OfdXml"/> for bounded OFD XML IO.
///
/// <para>Faithful to upstream ofdrw-core DecyptSeed/UserInfo/ExtendParams/Parameter, but deliberately
/// stricter and narrower (documented): EncryptCaseId is REQUIRED and restricted to the two GM cases
/// 1.1.1 (password) / 1.1.2 (certificate) — upstream OFDEncryptor computes but never writes it (a known
/// upstream omission); ID must be non-empty; EncryptedWK is required; IVValue, when present, must be
/// exactly 16 bytes; UserCert is required for 1.1.2 and refused for 1.1.1; UserType, when present, must
/// be Owner or User; ExtendParams is required (may be empty); all Base64 must be canonical basic Base64
/// without whitespace; every field has an explicit budget.</para>
///
/// <para>Canonical write order: DecyptSeed attributes ID, EncryptCaseId; children UserInfo[] then
/// ExtendParams; UserInfo attributes UserName, UserType (only when present); children IVValue?,
/// EncryptedWK, UserCert? (mirrors the upstream setter call order); Parameter attribute Name and optional
/// text Value. Serialization is <see cref="OfdXml.Serialize"/> (compact, UTF-8 no BOM, xmlns:ofd,
/// namespace http://www.ofdspec.org/2016). Parse accepts any sibling order and normalizes to this
/// canonical order on write; a Parameter's whitespace-only/empty text normalizes to an absent Value
/// (upstream getValue uses getTextTrim). Consequently ToXml(Parse(canonical)) == canonical byte-for-byte,
/// while non-canonical input is normalized rather than rejected (except for the strict refusals above).
/// No network; callers supply their own synthetic carriers — nothing here reads real keys or certificates.</para></summary>
public static class OfdDecryptSeed
{
    /// <summary>GM/T 0099-2020 A.1 password protection case (SM4-CBC content, SM3-KDF password FEK wrap).</summary>
    public const string PasswordCaseId = OfdFekProtection.PasswordCaseId;

    /// <summary>GM/T 0099-2020 A.1 certificate protection case (SM4-CBC content, SM2 FEK wrap).</summary>
    public const string CertCaseId = OfdFekProtection.CertCaseId;

    /// <summary>Parse bounded decryptseed.dat XML bytes into an immutable <see cref="DecryptSeedRecord"/>.
    /// Refuses malformed XML, foreign namespaces, unknown fields/attributes, non-canonical Base64, missing
    /// required fields, case-inconsistent UserCert/IV and any budget violation.</summary>
    public static DecryptSeedRecord Parse(byte[] xml, DecryptSeedLimits? limits = null)
        => ParseCore(xml, limits, inferMissingCaseId: false);

    /// <summary>Compatibility parser for Java <c>ofdrw-crypto</c> packages that omit <c>EncryptCaseId</c>,
    /// inferring <c>1.1.2</c> when any <c>UserInfo</c> includes <c>UserCert</c> and <c>1.1.1</c> otherwise.</summary>
    internal static DecryptSeedRecord ParseCompat(byte[] xml, DecryptSeedLimits? limits = null, bool allowMixed = false)
        => ParseCore(xml, limits, inferMissingCaseId: true, allowMixed: allowMixed);

    private static DecryptSeedRecord ParseCore(byte[] xml, DecryptSeedLimits? limits, bool inferMissingCaseId, bool allowMixed = false)
    {
        var l = Resolve(limits);
        ArgumentNullException.ThrowIfNull(xml);
        using var stream = new MemoryStream(xml, writable: false);
        var document = OfdXml.Load(stream, l.MaxXmlCharacters);
        var root = OfdXml.RequireRoot(document, "DecyptSeed");
        Bounds(root, 4 * l.MaxUserInfos + l.MaxParameters + 8);
        Shape(root, "DecyptSeed", "ID EncryptCaseId", "UserInfo ExtendParams");
        var id = root.RequireAttribute("ID");
        var caseId = (string?)root.Attribute("EncryptCaseId");
        if (caseId is null)
        {
            if (!inferMissingCaseId) throw new InvalidDataException("Missing required attribute 'EncryptCaseId'.");
            var anyCert = root.Elements(OfdXml.Namespace + "UserInfo")
                .Any(u => One(u, "UserCert", false) is not null);
            caseId = anyCert ? CertCaseId : PasswordCaseId;
        }
        ValidateIdCase(id, caseId, l);

        var users = new List<DecryptSeedUserInfo>();
        foreach (var node in root.Elements(OfdXml.Namespace + "UserInfo"))
        {
            if (users.Count >= l.MaxUserInfos) throw new InvalidDataException("OFD decryptseed UserInfo count exceeded.");
            Shape(node, "UserInfo", "UserName UserType", "IVValue EncryptedWK UserCert");
            var userName = (string?)node.Attribute("UserName");
            var userType = (string?)node.Attribute("UserType");
            var wkElement = One(node, "EncryptedWK", true)!;
            Shape(wkElement, "EncryptedWK", "", "", true);
            var encryptedWk = DecodeBase64(wkElement, "EncryptedWK", 1, l.MaxEncryptedWkBytes);
            byte[]? iv = null;
            if (One(node, "IVValue", false) is { } ivElement)
            {
                Shape(ivElement, "IVValue", "", "", true);
                iv = DecodeBase64(ivElement, "IVValue", OfdFekProtection.IvSize, OfdFekProtection.IvSize);
            }
            byte[]? userCert = null;
            if (One(node, "UserCert", false) is { } certElement)
            {
                Shape(certElement, "UserCert", "", "", true);
                userCert = DecodeBase64(certElement, "UserCert", 1, l.MaxCertificateBytes);
            }
            ValidateUserInfo(userName, userType, userCert, encryptedWk, iv, caseId, l, allowMixed);
            users.Add(new DecryptSeedUserInfo(userName, userType, userCert, encryptedWk, iv));
        }
        if (users.Count == 0) throw new InvalidDataException("OFD decryptseed requires at least one UserInfo.");

        var extend = One(root, "ExtendParams", true)!;
        Shape(extend, "ExtendParams", "", "Parameter");
        var parameters = new List<DecryptSeedParameter>();
        foreach (var node in extend.Elements(OfdXml.Namespace + "Parameter"))
        {
            if (parameters.Count >= l.MaxParameters) throw new InvalidDataException("OFD decryptseed Parameter count exceeded.");
            Shape(node, "Parameter", "Name", "", true);
            var name = node.RequireAttribute("Name");
            var text = node.Value.Trim();
            var value = text.Length == 0 ? null : text;
            ValidateParameter(name, value, l);
            parameters.Add(new DecryptSeedParameter(name, value));
        }
        return new DecryptSeedRecord(id, caseId, Array.AsReadOnly(users.ToArray()), Array.AsReadOnly(parameters.ToArray()));
    }

    /// <summary>Serialize a validated <see cref="DecryptSeedRecord"/> to canonical decryptseed.dat XML bytes
    /// (compact UTF-8 no BOM, xmlns:ofd). The output re-parses to an equal record and is byte-stable.</summary>
    public static byte[] ToXml(DecryptSeedRecord record, DecryptSeedLimits? limits = null)
        => ToXmlCore(record, limits, allowMixed: false);

    internal static byte[] ToXmlCompat(DecryptSeedRecord record, DecryptSeedLimits? limits = null, bool allowMixed = false)
        => ToXmlCore(record, limits, allowMixed: allowMixed);

    private static byte[] ToXmlCore(DecryptSeedRecord record, DecryptSeedLimits? limits, bool allowMixed)
    {
        var l = Resolve(limits);
        ValidateRecord(record, l, allowMixed);
        var root = OfdXml.Element("DecyptSeed", new XAttribute("ID", record.Id), new XAttribute("EncryptCaseId", record.EncryptCaseId));
        foreach (var user in record.UserInfos)
        {
            var element = OfdXml.Element("UserInfo");
            if (user.UserName != null) element.SetAttributeValue("UserName", user.UserName);
            if (user.UserType != null) element.SetAttributeValue("UserType", user.UserType);
            if (user.Iv != null) element.Add(OfdXml.Element("IVValue", Convert.ToBase64String(user.Iv)));
            element.Add(OfdXml.Element("EncryptedWK", Convert.ToBase64String(user.EncryptedWk)));
            if (user.UserCert != null) element.Add(OfdXml.Element("UserCert", Convert.ToBase64String(user.UserCert)));
            root.Add(element);
        }
        var extend = OfdXml.Element("ExtendParams");
        foreach (var parameter in record.ExtendParams)
        {
            var element = OfdXml.Element("Parameter", new XAttribute("Name", parameter.Name));
            var value = parameter.Value?.Trim();
            if (!string.IsNullOrEmpty(value)) element.Value = value;
            extend.Add(element);
        }
        root.Add(extend);
        return OfdXml.Serialize(OfdXml.Document(root));
    }

    /// <summary>Bridge from increment 298 FEK carriers: assemble a seed record from one or more
    /// <see cref="OfdFekUserInfo"/> that MUST all share one EncryptCaseId (1.1.1 or 1.1.2). The IV/UserCert
    /// already validated by the FEK primitive are carried verbatim. <paramref name="extendParams"/> defaults
    /// to an empty (but present) ExtendParams. No crypto is performed.</summary>
    public static DecryptSeedRecord FromFekUsers(string id, IReadOnlyList<OfdFekUserInfo> users, IReadOnlyList<DecryptSeedParameter>? extendParams = null, DecryptSeedLimits? limits = null)
    {
        var l = Resolve(limits);
        if (users is null || users.Count == 0) throw new ArgumentException("OFD decryptseed bridge requires at least one FEK UserInfo.", nameof(users));
        if (users.Count > l.MaxUserInfos) throw new InvalidDataException("OFD decryptseed UserInfo count exceeded.");
        var caseId = users[0]?.EncryptCaseId ?? throw new ArgumentException("OFD FEK UserInfo must not be null.", nameof(users));
        var infos = new List<DecryptSeedUserInfo>(users.Count);
        foreach (var user in users)
        {
            if (user is null) throw new ArgumentException("OFD FEK UserInfo must not be null.", nameof(users));
            if (user.EncryptCaseId != caseId) throw new ArgumentException("All OFD FEK UserInfo must share one EncryptCaseId.", nameof(users));
            infos.Add(new DecryptSeedUserInfo(user.UserName, user.UserType, user.UserCert, user.EncryptedWk, user.Iv));
        }
        var record = new DecryptSeedRecord(id, caseId, Array.AsReadOnly(infos.ToArray()), Array.AsReadOnly((extendParams ?? Array.Empty<DecryptSeedParameter>()).ToArray()));
        ValidateRecord(record, l);
        return record;
    }

    /// <summary>Bridge back to increment 298 FEK carriers: re-attach the seed EncryptCaseId to each UserInfo
    /// and default an absent IVValue to 16 zero bytes (mirrors upstream UserInfo.getIVValue). The returned
    /// carriers are directly usable with <see cref="OfdFekProtection.PasswordUnwrap"/> /
    /// <see cref="OfdFekProtection.CertUnwrap"/>. No crypto is performed.</summary>
    public static OfdFekUserInfo[] ToFekUsers(DecryptSeedRecord record, DecryptSeedLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidateRecord(record, l);
        var result = new OfdFekUserInfo[record.UserInfos.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var user = record.UserInfos[i];
            result[i] = new OfdFekUserInfo(record.EncryptCaseId, user.Iv ?? new byte[OfdFekProtection.IvSize], user.EncryptedWk, user.UserName, user.UserType, user.UserCert);
        }
        return result;
    }

    private static DecryptSeedLimits Resolve(DecryptSeedLimits? limits)
    {
        var l = limits ?? new DecryptSeedLimits();
        if (l.MaxUserInfos is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(limits), "OFD decryptseed UserInfo budget must be 1..4096.");
        if (l.MaxParameters is < 0 or > 4096) throw new ArgumentOutOfRangeException(nameof(limits), "OFD decryptseed Parameter budget must be 0..4096.");
        if (l.MaxEncryptedWkBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "OFD decryptseed EncryptedWK budget must be 1..64MiB.");
        if (l.MaxCertificateBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "OFD decryptseed UserCert budget must be 1..64MiB.");
        if (l.MaxTextChars is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(limits), "OFD decryptseed text budget must be 1..65536 chars.");
        if (l.MaxXmlCharacters is < 1 or > OfdXml.DefaultMaxCharacters) throw new ArgumentOutOfRangeException(nameof(limits), "OFD decryptseed XML budget must be 1..16MiB chars.");
        return l;
    }

    private static void ValidateIdCase(string id, string caseId, DecryptSeedLimits l)
    {
        if (id.Length == 0 || id.Length > l.MaxTextChars) throw new InvalidDataException("OFD decryptseed ID must be 1..MaxTextChars characters.");
        if (caseId is not (PasswordCaseId or CertCaseId)) throw new NotSupportedException("OFD decryptseed EncryptCaseId must be 1.1.1 (password) or 1.1.2 (certificate).");
    }

    private static void ValidateUserInfo(string? userName, string? userType, byte[]? userCert, byte[] encryptedWk, byte[]? iv, string caseId, DecryptSeedLimits l, bool allowMixed = false)
    {
        if (userName != null && (userName.Length == 0 || userName.Length > l.MaxTextChars)) throw new InvalidDataException("OFD decryptseed UserName must be 1..MaxTextChars characters when present.");
        if (userType != null && userType is not ("Owner" or "User")) throw new NotSupportedException("OFD decryptseed UserType must be Owner or User when present.");
        if (encryptedWk is null || encryptedWk.Length == 0 || encryptedWk.Length > l.MaxEncryptedWkBytes) throw new InvalidDataException("OFD decryptseed EncryptedWK must be 1..MaxEncryptedWkBytes bytes.");
        if (iv != null && iv.Length != OfdFekProtection.IvSize) throw new InvalidDataException("OFD decryptseed IVValue must be exactly 16 bytes when present.");
        if (allowMixed)
        {
            if (userCert != null && userCert.Length > l.MaxCertificateBytes)
                throw new InvalidDataException("OFD decryptseed UserCert budget exceeded.");
            return;
        }
        if (caseId == CertCaseId)
        {
            if (userCert is null || userCert.Length == 0) throw new InvalidDataException("OFD decryptseed certificate case 1.1.2 requires a non-empty UserCert.");
            if (userCert.Length > l.MaxCertificateBytes) throw new InvalidDataException("OFD decryptseed UserCert budget exceeded.");
        }
        else if (userCert != null)
        {
            throw new NotSupportedException("OFD decryptseed password case 1.1.1 must not carry UserCert.");
        }
    }

    private static void ValidateParameter(string name, string? value, DecryptSeedLimits l)
    {
        if (name.Length == 0 || name.Length > l.MaxTextChars) throw new InvalidDataException("OFD decryptseed Parameter Name must be 1..MaxTextChars characters.");
        if (value != null && value.Length > l.MaxTextChars) throw new InvalidDataException("OFD decryptseed Parameter Value budget exceeded.");
    }

    private static void ValidateRecord(DecryptSeedRecord record, DecryptSeedLimits l, bool allowMixed = false)
    {
        ArgumentNullException.ThrowIfNull(record);
        ValidateIdCase(record.Id, record.EncryptCaseId, l);
        if (record.UserInfos is null || record.UserInfos.Count == 0) throw new ArgumentException("OFD decryptseed requires at least one UserInfo.", nameof(record));
        if (record.UserInfos.Count > l.MaxUserInfos) throw new InvalidDataException("OFD decryptseed UserInfo count exceeded.");
        foreach (var user in record.UserInfos)
        {
            if (user is null) throw new ArgumentException("OFD decryptseed UserInfo must not be null.", nameof(record));
            ValidateUserInfo(user.UserName, user.UserType, user.UserCert, user.EncryptedWk, user.Iv, record.EncryptCaseId, l, allowMixed);
        }
        if (record.ExtendParams is null) throw new ArgumentException("OFD decryptseed ExtendParams must not be null (may be empty).", nameof(record));
        if (record.ExtendParams.Count > l.MaxParameters) throw new InvalidDataException("OFD decryptseed Parameter count exceeded.");
        foreach (var parameter in record.ExtendParams)
        {
            if (parameter is null) throw new ArgumentException("OFD decryptseed Parameter must not be null.", nameof(record));
            ValidateParameter(parameter.Name, parameter.Value, l);
        }
    }

    private static byte[] DecodeBase64(XElement element, string field, int minBytes, int maxBytes)
    {
        var raw = element.Value;
        if (raw.Length == 0 || raw.Any(c => !(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/' or '=')))
            throw new InvalidDataException($"OFD decryptseed {field} requires bounded basic Base64 without whitespace.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(raw); }
        catch (FormatException e) { throw new InvalidDataException($"OFD decryptseed {field} Base64 is invalid.", e); }
        if (bytes.Length < minBytes || bytes.Length > maxBytes) throw new InvalidDataException($"OFD decryptseed {field} size outside {minBytes}..{maxBytes} bytes.");
        if (Convert.ToBase64String(bytes) != raw) throw new InvalidDataException($"OFD decryptseed {field} Base64 must be canonical.");
        return bytes;
    }

    private static void Bounds(XElement root, int maxNodes)
    {
        var nodes = 0;
        foreach (var element in root.DescendantsAndSelf())
        {
            if (++nodes > maxNodes) throw new InvalidDataException("OFD decryptseed node budget exceeded.");
            foreach (var attribute in element.Attributes()) XmlConvert.VerifyXmlChars(attribute.Value);
            foreach (var text in element.Nodes().OfType<XText>()) XmlConvert.VerifyXmlChars(text.Value);
        }
    }

    private static XElement? One(XElement parent, string name, bool required)
    {
        var all = parent.Elements(OfdXml.Namespace + name).Take(2).ToArray();
        if (all.Length > 1 || (required && all.Length == 0)) throw new InvalidDataException("Missing/duplicate OFD decryptseed field: " + name);
        return all.FirstOrDefault();
    }

    private static void Shape(XElement element, string name, string attrs, string children, bool text = false)
    {
        if (element.Name != OfdXml.Namespace + name
            || element.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || !attrs.Split(' ').Contains(a.Name.LocalName)))
            || element.Elements().Any(e => e.Name.Namespace != OfdXml.Namespace || !children.Split(' ').Contains(e.Name.LocalName)))
            throw new NotSupportedException("Unsupported OFD decryptseed field/attribute: " + name);
        if (!text && element.Nodes().OfType<XText>().Any(t => t.Value.Any(c => c is not (' ' or '\t' or '\r' or '\n'))))
            throw new InvalidDataException("Unexpected OFD decryptseed mixed text in " + name + ".");
    }
}

/// <summary>Input budgets for the bounded OFD decryptseed.dat structure; each over-limit input is explicitly
/// refused. Text budgets are UTF-16 chars; EncryptedWK/UserCert budgets are bytes; MaxXmlCharacters bounds
/// the whole document. MaxParameters may be 0 (an empty but present ExtendParams).</summary>
public sealed record DecryptSeedLimits(
    int MaxUserInfos = 256,
    int MaxParameters = 256,
    int MaxEncryptedWkBytes = 1024 * 1024,
    int MaxCertificateBytes = 1024 * 1024,
    int MaxTextChars = 4096,
    long MaxXmlCharacters = 4 * 1024 * 1024);

/// <summary>One ExtendParams/Parameter entry (GM/T 0099-2020 图 C.1): a required Name and an optional Value
/// (whitespace-only/empty text normalizes to null). Opaque extension metadata; never interpreted here.</summary>
public sealed record DecryptSeedParameter(string Name, string? Value);

/// <summary>One DecyptSeed/UserInfo carrier: optional UserName/UserType attributes, the required EncryptedWK,
/// an optional 16-byte IVValue and an optional opaque UserCert DER blob (required for case 1.1.2, absent for
/// 1.1.1). Byte arrays are carried verbatim (caller-owned); no crypto, parsing or key extraction is done.</summary>
public sealed record DecryptSeedUserInfo(string? UserName, string? UserType, byte[]? UserCert, byte[] EncryptedWk, byte[]? Iv);

/// <summary>An immutable decryptseed.dat key-description record: required non-empty Id, required GM
/// EncryptCaseId (1.1.1/1.1.2), one or more UserInfos and a present (possibly empty) ExtendParams list.</summary>
public sealed record DecryptSeedRecord(string Id, string EncryptCaseId, IReadOnlyList<DecryptSeedUserInfo> UserInfos, IReadOnlyList<DecryptSeedParameter> ExtendParams);