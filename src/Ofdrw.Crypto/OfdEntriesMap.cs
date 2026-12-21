using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Tool;

/// <summary>Bounded managed OFD entriesmap.dat plaintext/ciphertext mapping-table structure (GM/T 0099-2020
/// 附录 C, 图 C.3). Read AND write of the EncryptEntries/EncryptEntry metadata that maps each pre-encryption
/// package path to its post-encryption ciphertext path, keyed by the encryption-operation ID that matches the
/// Encryptions.xml EncryptInfo ID (increment 300). This is ONLY the XML structure layer: it performs NO crypto,
/// NO package orchestration, NO content encryption/decryption and NO path resolution — ID/Path/EPath/DecryptSeedLoc
/// are carried as opaque ST_Loc container references. It reuses <see cref="OfdXml"/> for bounded OFD XML IO.
///
/// <para>Faithful to upstream ofdrw-core org.ofdrw.core.crypto.encryt EncryptEntries/EncryptEntry, but deliberately
/// stricter and narrower (documented): the root ID and each EncryptEntry Path/EPath are required and non-empty;
/// DecryptSeedLoc, when present, must be non-empty (absent means the entry uses the common key data declared by the
/// parent EncryptInfo); EncryptEntry is attribute-only (no child elements, no text); every field has an explicit
/// budget. An empty EncryptEntries root (zero entries) is allowed, mirroring upstream before addEncryptEntry.
/// Attribute values are carried verbatim (never trimmed), so opaque container paths round-trip byte-for-byte.</para>
///
/// <para>Canonical write order: EncryptEntries attribute ID then xmlns:ofd, children EncryptEntry[]; each
/// EncryptEntry attributes Path, EPath, DecryptSeedLoc? and no children/text (self-closing). Serialization is
/// <see cref="OfdXml.Serialize"/> (compact, UTF-8 no BOM, namespace http://www.ofdspec.org/2016). Parse accepts any
/// attribute/sibling order and normalizes to this canonical order on write. Consequently ToXml(Parse(canonical)) ==
/// canonical byte-for-byte, while non-canonical input is normalized rather than rejected (except for the strict
/// refusals above). No network; callers supply their own synthetic metadata.</para></summary>
public static class OfdEntriesMap
{
    /// <summary>Parse bounded entriesmap.dat bytes into an immutable <see cref="EntriesMapRecord"/>.
    /// Refuses malformed XML, foreign namespaces, unknown fields/attributes, missing required fields,
    /// EncryptEntry child elements/text and any budget violation.</summary>
    public static EntriesMapRecord Parse(byte[] xml, EntriesMapLimits? limits = null)
    {
        var l = Resolve(limits);
        ArgumentNullException.ThrowIfNull(xml);
        using var stream = new MemoryStream(xml, writable: false);
        var document = OfdXml.Load(stream, l.MaxXmlCharacters);
        var root = OfdXml.RequireRoot(document, "EncryptEntries");
        Bounds(root, 1 + l.MaxEntries);
        Shape(root, "EncryptEntries", "ID", "EncryptEntry");

        var id = root.RequireAttribute("ID");
        ValidateId(id, l);
        var entries = new List<EntriesMapEntry>();
        foreach (var node in root.Elements(OfdXml.Namespace + "EncryptEntry"))
        {
            if (entries.Count >= l.MaxEntries) throw new InvalidDataException("OFD entriesmap EncryptEntry count exceeded.");
            Shape(node, "EncryptEntry", "Path EPath DecryptSeedLoc", "");
            var path = node.RequireAttribute("Path");
            var ePath = node.RequireAttribute("EPath");
            var decryptSeedLoc = (string?)node.Attribute("DecryptSeedLoc");
            ValidateEntry(path, ePath, decryptSeedLoc, l);
            entries.Add(new EntriesMapEntry(path, ePath, decryptSeedLoc));
        }
        return new EntriesMapRecord(id, Array.AsReadOnly(entries.ToArray()));
    }

    /// <summary>Serialize a validated <see cref="EntriesMapRecord"/> to canonical entriesmap.dat bytes
    /// (compact UTF-8 no BOM, xmlns:ofd). The output re-parses to an equal record and is byte-stable.</summary>
    public static byte[] ToXml(EntriesMapRecord record, EntriesMapLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidateRecord(record, l);
        var root = OfdXml.Element("EncryptEntries", new XAttribute("ID", record.Id));
        foreach (var entry in record.Entries)
        {
            var element = OfdXml.Element("EncryptEntry", new XAttribute("Path", entry.Path), new XAttribute("EPath", entry.EPath));
            if (entry.DecryptSeedLoc != null) element.SetAttributeValue("DecryptSeedLoc", entry.DecryptSeedLoc);
            root.Add(element);
        }
        return OfdXml.Serialize(OfdXml.Document(root));
    }

    private static EntriesMapLimits Resolve(EntriesMapLimits? limits)
    {
        var l = limits ?? new EntriesMapLimits();
        if (l.MaxEntries is < 0 or > 65536) throw new ArgumentOutOfRangeException(nameof(limits), "OFD entriesmap EncryptEntry budget must be 0..65536.");
        if (l.MaxTextChars is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(limits), "OFD entriesmap text budget must be 1..65536 chars.");
        if (l.MaxXmlCharacters is < 1 or > OfdXml.DefaultMaxCharacters) throw new ArgumentOutOfRangeException(nameof(limits), "OFD entriesmap XML budget must be 1..16MiB chars.");
        return l;
    }

    private static void ValidateId(string? id, EntriesMapLimits l)
    {
        if (id is null) throw new ArgumentException("OFD entriesmap ID must not be null.");
        if (id.Length == 0 || id.Length > l.MaxTextChars) throw new InvalidDataException("OFD entriesmap ID must be 1..MaxTextChars characters.");
    }

    private static void ValidateEntry(string? path, string? ePath, string? decryptSeedLoc, EntriesMapLimits l)
    {
        if (path is null) throw new ArgumentException("OFD entriesmap EncryptEntry Path must not be null.");
        if (ePath is null) throw new ArgumentException("OFD entriesmap EncryptEntry EPath must not be null.");
        if (path.Length == 0 || path.Length > l.MaxTextChars) throw new InvalidDataException("OFD entriesmap Path must be 1..MaxTextChars characters.");
        if (ePath.Length == 0 || ePath.Length > l.MaxTextChars) throw new InvalidDataException("OFD entriesmap EPath must be 1..MaxTextChars characters.");
        if (decryptSeedLoc != null && (decryptSeedLoc.Length == 0 || decryptSeedLoc.Length > l.MaxTextChars)) throw new InvalidDataException("OFD entriesmap DecryptSeedLoc must be 1..MaxTextChars characters when present.");
    }

    private static void ValidateRecord(EntriesMapRecord record, EntriesMapLimits l)
    {
        ArgumentNullException.ThrowIfNull(record);
        ValidateId(record.Id, l);
        if (record.Entries is null) throw new ArgumentException("OFD entriesmap Entries must not be null (may be empty).", nameof(record));
        if (record.Entries.Count > l.MaxEntries) throw new InvalidDataException("OFD entriesmap EncryptEntry count exceeded.");
        foreach (var entry in record.Entries)
        {
            if (entry is null) throw new ArgumentException("OFD entriesmap EncryptEntry must not be null.", nameof(record));
            ValidateEntry(entry.Path, entry.EPath, entry.DecryptSeedLoc, l);
        }
    }

    private static void Bounds(XElement root, int maxNodes)
    {
        var nodes = 0;
        foreach (var element in root.DescendantsAndSelf())
        {
            if (++nodes > maxNodes) throw new InvalidDataException("OFD entriesmap node budget exceeded.");
            foreach (var attribute in element.Attributes()) XmlConvert.VerifyXmlChars(attribute.Value);
            foreach (var text in element.Nodes().OfType<XText>()) XmlConvert.VerifyXmlChars(text.Value);
        }
    }

    private static void Shape(XElement element, string name, string attrs, string children, bool text = false)
    {
        if (element.Name != OfdXml.Namespace + name
            || element.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || !attrs.Split(' ').Contains(a.Name.LocalName)))
            || element.Elements().Any(e => e.Name.Namespace != OfdXml.Namespace || !children.Split(' ').Contains(e.Name.LocalName)))
            throw new NotSupportedException("Unsupported OFD entriesmap field/attribute: " + name);
        if (!text && element.Nodes().OfType<XText>().Any(t => t.Value.Any(c => c is not (' ' or '\t' or '\r' or '\n'))))
            throw new InvalidDataException("Unexpected OFD entriesmap mixed text in " + name + ".");
    }
}

/// <summary>Input budgets for the bounded OFD entriesmap.dat structure; each over-limit input is explicitly
/// refused. Text budgets are UTF-16 chars; MaxXmlCharacters bounds the whole document. MaxEntries may be 0
/// (an empty EncryptEntries root).</summary>
public sealed record EntriesMapLimits(
    int MaxEntries = 4096,
    int MaxTextChars = 4096,
    long MaxXmlCharacters = 4 * 1024 * 1024);

/// <summary>One EncryptEntries/EncryptEntry plaintext/ciphertext mapping (GM/T 0099-2020 图 C.3): a required
/// opaque Path (pre-encryption package absolute path), a required opaque EPath (post-encryption ciphertext
/// absolute path) and an optional opaque DecryptSeedLoc (this entry's own key-data file path; absent means the
/// common key data declared by the parent EncryptInfo is used). Attribute-only; never interpreted here.</summary>
public sealed record EntriesMapEntry(string Path, string EPath, string? DecryptSeedLoc);

/// <summary>An immutable entriesmap.dat record: the required encryption-operation Id (matching the Encryptions.xml
/// EncryptInfo Id) and a present (possibly empty) list of EncryptEntry mappings. The root file is referenced by the
/// EncryptInfo EntriesMapLoc and sits inside the package.</summary>
public sealed record EntriesMapRecord(string Id, IReadOnlyList<EntriesMapEntry> Entries);