using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdEntriesMapTests
{
    internal static readonly (string, Action)[] Cases = [
        ("OFD entriesmap single-entry mapping KAT", SingleKat),
        ("OFD entriesmap multi-entry mapping KAT", MultiKat),
        ("OFD entriesmap round-trips and byte-stability", RoundTrips),
        ("OFD entriesmap entry fields required/optional", EntryFields),
        ("OFD entriesmap ID is required, opaque and verbatim", IdBehavior),
        ("OFD entriesmap attribute values verbatim and XML-escaped", VerbatimAndEscaping),
        ("OFD entriesmap normalizes non-canonical input", Normalization),
        ("OFD entriesmap malformed input refusals", Refusals),
        ("OFD entriesmap budgets refuse oversized input", Budgets),
        ("OFD entriesmap samples and reports are deterministic", Samples)
    ];

    // Synthetic mapping metadata only. ID/Path/EPath/DecryptSeedLoc are opaque ST_Loc container references:
    // ID matches the Encryptions.xml EncryptInfo ID (increment 300), DecryptSeedLoc points at decryptseed.dat
    // (increment 299). No path is resolved, no crypto is performed, no real key/certificate/document is read.
    const string Xmlns = "http://www.ofdspec.org/2016";
    const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException or System.Xml.XmlException) { return; } throw new Exception("Expected bounded OFD entriesmap refusal"); }
    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
    static string Text(byte[] xml) => Encoding.UTF8.GetString(xml);
    static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    // Independently hand-written canonical entriesmap.dat text (documented OfdXml serialization convention:
    // double-quote declaration, ofd prefix, root attribute ID then xmlns:ofd, EncryptEntry[] children; each
    // EncryptEntry attributes Path, EPath, DecryptSeedLoc? and no children/text (self-closing); compact, no
    // trailing newline). Attribute values are carried verbatim (never trimmed).
    static string Canonical(string id, string entries) =>
        Declaration + "<ofd:EncryptEntries ID=\"" + id + "\" xmlns:ofd=\"" + Xmlns + "\">" + entries + "</ofd:EncryptEntries>";

    static string EntryXml(string path, string ePath, string? seed) =>
        "<ofd:EncryptEntry Path=\"" + path + "\" EPath=\"" + ePath + "\"" + (seed is null ? "" : " DecryptSeedLoc=\"" + seed + "\"") + " />";

    static EntriesMapEntry E1() => new("/Doc_0/Res/image.png", "/Doc_0/Res/image.png.enc", null);
    static EntriesMapEntry E2() => new("/Doc_0/Pages/Page_0/Content.xml", "/Doc_0/Pages/Page_0/Content.xml.enc", "decryptseed-2.dat");
    static EntriesMapEntry E3() => new("/文档_0/资源/图片.png", "/文档_0/资源/图片.png.enc", null);

    static void SingleKat()
    {
        var record = new EntriesMapRecord("1", new[] { E1() });
        Eq("1", record.Id);
        Eq(1, record.Entries.Count);
        var expected = Canonical("1", EntryXml("/Doc_0/Res/image.png", "/Doc_0/Res/image.png.enc", null));
        var xml = OfdEntriesMap.ToXml(record);
        Eq(expected, Text(xml));
        var parsed = OfdEntriesMap.Parse(xml);
        Eq("1", parsed.Id);
        Eq(1, parsed.Entries.Count);
        Eq("/Doc_0/Res/image.png", parsed.Entries[0].Path);
        Eq("/Doc_0/Res/image.png.enc", parsed.Entries[0].EPath);
        Eq(true, parsed.Entries[0].DecryptSeedLoc is null);
        Eq(expected, Text(OfdEntriesMap.ToXml(parsed)));
    }

    static void MultiKat()
    {
        var record = new EntriesMapRecord("1", new[] { E1(), E2(), E3() });
        Eq(3, record.Entries.Count);
        var expected = Canonical("1",
            EntryXml("/Doc_0/Res/image.png", "/Doc_0/Res/image.png.enc", null)
            + EntryXml("/Doc_0/Pages/Page_0/Content.xml", "/Doc_0/Pages/Page_0/Content.xml.enc", "decryptseed-2.dat")
            + EntryXml("/文档_0/资源/图片.png", "/文档_0/资源/图片.png.enc", null));
        var xml = OfdEntriesMap.ToXml(record);
        Eq(expected, Text(xml));
        var parsed = OfdEntriesMap.Parse(xml);
        Eq(3, parsed.Entries.Count);
        Eq(true, parsed.Entries[0].DecryptSeedLoc is null);
        Eq("decryptseed-2.dat", parsed.Entries[1].DecryptSeedLoc);
        Eq("/文档_0/资源/图片.png", parsed.Entries[2].Path);
        Eq("/文档_0/资源/图片.png.enc", parsed.Entries[2].EPath);
        Eq(true, parsed.Entries[2].DecryptSeedLoc is null);
        Eq(expected, Text(OfdEntriesMap.ToXml(parsed)));
    }

    static void RoundTrips()
    {
        var records = new[]
        {
            new EntriesMapRecord("1", Array.Empty<EntriesMapEntry>()),
            new EntriesMapRecord("1", new[] { new EntriesMapEntry("a.png", "a.png.enc", null) }),
            new EntriesMapRecord("1", new[] { E1(), E2(), E3() }),
            new EntriesMapRecord("op-9", new[] { new EntriesMapEntry("/x", "/x.enc", "seed.dat"), new EntriesMapEntry("/y", "/y.enc", null) })
        };
        // An empty EncryptEntries root (zero entries) serializes self-closing and round-trips.
        Eq(Declaration + "<ofd:EncryptEntries ID=\"1\" xmlns:ofd=\"" + Xmlns + "\" />", Text(OfdEntriesMap.ToXml(records[0])));
        Eq(0, records[0].Entries.Count);
        foreach (var record in records)
        {
            var xml = OfdEntriesMap.ToXml(record);
            var parsed = OfdEntriesMap.Parse(xml);
            Eq(record.Id, parsed.Id);
            Eq(record.Entries.Count, parsed.Entries.Count);
            for (var i = 0; i < record.Entries.Count; i++)
            {
                var a = record.Entries[i]; var b = parsed.Entries[i];
                Eq(a.Path, b.Path); Eq(a.EPath, b.EPath); Eq(a.DecryptSeedLoc, b.DecryptSeedLoc);
            }
            Eq(Sha(xml), Sha(OfdEntriesMap.ToXml(parsed)));
        }
    }

    static void EntryFields()
    {
        // Path/EPath required and non-empty; DecryptSeedLoc optional (absent -> common key data from EncryptInfo).
        var minimal = new EntriesMapRecord("1", new[] { new EntriesMapEntry("p", "e", null) });
        var mp = OfdEntriesMap.Parse(OfdEntriesMap.ToXml(minimal)).Entries[0];
        Eq("p", mp.Path); Eq("e", mp.EPath); Eq(true, mp.DecryptSeedLoc is null);
        Eq(true, !Text(OfdEntriesMap.ToXml(minimal)).Contains("DecryptSeedLoc"));
        var seeded = new EntriesMapRecord("1", new[] { new EntriesMapEntry("p", "e", "seed.dat") });
        var sp = OfdEntriesMap.Parse(OfdEntriesMap.ToXml(seeded)).Entries[0];
        Eq("seed.dat", sp.DecryptSeedLoc);
        Eq(true, Text(OfdEntriesMap.ToXml(seeded)).Contains("DecryptSeedLoc=\"seed.dat\""));
        // Required-field refusals on both write and parse paths.
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("1", new[] { new EntriesMapEntry("", "e", null) })));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("1", new[] { new EntriesMapEntry("p", "", null) })));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("1", new[] { new EntriesMapEntry("p", "e", "") })));
    }

    static void IdBehavior()
    {
        // ID is an opaque encryption-operation reference (matches EncryptInfo ID); non-numeric and padded
        // values are preserved verbatim — there is no numeric maxID projection on EncryptEntries.
        var opaque = new EntriesMapRecord("op-abc", new[] { E1() });
        Eq("op-abc", OfdEntriesMap.Parse(OfdEntriesMap.ToXml(opaque)).Id);
        var padded = new EntriesMapRecord("  7  ", Array.Empty<EntriesMapEntry>());
        Eq("  7  ", OfdEntriesMap.Parse(OfdEntriesMap.ToXml(padded)).Id);
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("", Array.Empty<EntriesMapEntry>())));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord(null!, Array.Empty<EntriesMapEntry>())));
    }

    static void VerbatimAndEscaping()
    {
        // Unlike the descriptor layer (300), attribute values are NEVER trimmed: surrounding whitespace and
        // XML-special characters survive verbatim through write -> parse -> write, with proper escaping.
        const string spaced = "  /Doc_0/Res/a.png  ";
        var spacedRecord = new EntriesMapRecord("1", new[] { new EntriesMapEntry(spaced, "e.enc", null) });
        var spacedXml = OfdEntriesMap.ToXml(spacedRecord);
        Eq(spaced, OfdEntriesMap.Parse(spacedXml).Entries[0].Path);
        Eq(true, Text(spacedXml).Contains("Path=\"  /Doc_0/Res/a.png  \""));
        Eq(Sha(spacedXml), Sha(OfdEntriesMap.ToXml(OfdEntriesMap.Parse(spacedXml))));

        const string special = "/a&b<c>\"d'e";
        var specialRecord = new EntriesMapRecord("1", new[] { new EntriesMapEntry(special, "e.enc", null) });
        var specialXml = OfdEntriesMap.ToXml(specialRecord);
        Eq(special, OfdEntriesMap.Parse(specialXml).Entries[0].Path);
        Eq(true, Text(specialXml).Contains("&amp;"));
        Eq(true, Text(specialXml).Contains("&lt;"));
        Eq(true, Text(specialXml).Contains("&quot;"));
        Eq(Sha(specialXml), Sha(OfdEntriesMap.ToXml(OfdEntriesMap.Parse(specialXml))));
    }

    static void Normalization()
    {
        var canonical = Canonical("1", EntryXml("/Doc_0/Res/image.png", "/Doc_0/Res/image.png.enc", null));
        // Reordered attributes, a foreign prefix and a single-quote declaration normalize to canonical bytes.
        var reordered = "<?xml version='1.0' encoding='utf-8'?><ns0:EncryptEntries xmlns:ns0=\"" + Xmlns + "\" ID=\"1\">"
            + "<ns0:EncryptEntry EPath=\"/Doc_0/Res/image.png.enc\" Path=\"/Doc_0/Res/image.png\" /></ns0:EncryptEntries>";
        Eq(canonical, Text(OfdEntriesMap.ToXml(OfdEntriesMap.Parse(Utf8(reordered)))));
        // Pretty-printed whitespace between elements is tolerated and normalized away.
        var pretty = Declaration + "\n<ofd:EncryptEntries ID=\"1\" xmlns:ofd=\"" + Xmlns + "\">\n  <ofd:EncryptEntry Path=\"/Doc_0/Res/image.png\" EPath=\"/Doc_0/Res/image.png.enc\" />\n</ofd:EncryptEntries>";
        Eq(canonical, Text(OfdEntriesMap.ToXml(OfdEntriesMap.Parse(Utf8(pretty)))));
        // A padded attribute value is preserved verbatim (NOT trimmed), unlike inter-element whitespace.
        var padded = Canonical("1", "<ofd:EncryptEntry Path=\"  p  \" EPath=\"e\" />");
        Eq(padded, Text(OfdEntriesMap.ToXml(OfdEntriesMap.Parse(Utf8(padded)))));
    }

    static void Refusals()
    {
        string Wrap(string id, string inner) => Declaration + "<ofd:EncryptEntries ID=\"" + id + "\" xmlns:ofd=\"" + Xmlns + "\">" + inner + "</ofd:EncryptEntries>";
        const string entry = "<ofd:EncryptEntry Path=\"p\" EPath=\"e\" />";
        var good = Wrap("1", entry);

        Refuse(() => OfdEntriesMap.Parse(Utf8("not xml")));
        Refuse(() => OfdEntriesMap.Parse(Utf8(Declaration + "<ofd:Wrong xmlns:ofd=\"" + Xmlns + "\" />")));
        Refuse(() => OfdEntriesMap.Parse(Utf8(Declaration + "<ofd:EncryptEntries ID=\"1\" xmlns:ofd=\"http://example.com/other\">" + entry + "</ofd:EncryptEntries>"))); // foreign namespace
        Refuse(() => OfdEntriesMap.Parse(Utf8(Declaration + "<ofd:EncryptEntries xmlns:ofd=\"" + Xmlns + "\">" + entry + "</ofd:EncryptEntries>"))); // missing ID
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("", entry))));                                                    // empty ID
        Refuse(() => OfdEntriesMap.Parse(Utf8(Declaration + "<ofd:EncryptEntries ID=\"1\" Bogus=\"x\" xmlns:ofd=\"" + Xmlns + "\">" + entry + "</ofd:EncryptEntries>"))); // root unknown attribute
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", entry + "<ofd:Bogus />"))));                                 // root unknown child
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "stray" + entry))));                                         // root mixed text
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry EPath=\"e\" />"))));                      // entry missing Path
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry Path=\"p\" />"))));                       // entry missing EPath
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry Path=\"\" EPath=\"e\" />"))));            // entry empty Path
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry Path=\"p\" EPath=\"\" />"))));            // entry empty EPath
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry Path=\"p\" EPath=\"e\" DecryptSeedLoc=\"\" />")))); // empty DecryptSeedLoc
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry Path=\"p\" EPath=\"e\" Bogus=\"x\" />")))); // entry unknown attribute
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry Path=\"p\" EPath=\"e\"><ofd:Child /></ofd:EncryptEntry>")))); // entry child element
        Refuse(() => OfdEntriesMap.Parse(Utf8(Wrap("1", "<ofd:EncryptEntry Path=\"p\" EPath=\"e\">text</ofd:EncryptEntry>")))); // entry mixed text
        Refuse(() => OfdEntriesMap.Parse(Utf8(Declaration + "<!DOCTYPE x [<!ENTITY a SYSTEM \"file:///never-read\">]><ofd:EncryptEntries ID=\"1\" xmlns:ofd=\"" + Xmlns + "\">&a;</ofd:EncryptEntries>"))); // DTD prohibited
        // ToXml-side record validation.
        Refuse(() => OfdEntriesMap.ToXml(null!));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("1", null!)));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("1", new EntriesMapEntry[] { null! })));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("1", new[] { new EntriesMapEntry(null!, "e", null) })));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("1", new[] { new EntriesMapEntry("p", null!, null) })));
        Eq(good, Text(OfdEntriesMap.ToXml(OfdEntriesMap.Parse(Utf8(good)))));
    }

    static void Budgets()
    {
        var one = new EntriesMapRecord("1", new[] { E1() });
        var two = new EntriesMapRecord("1", new[] { E1(), E2() });
        Refuse(() => OfdEntriesMap.ToXml(two, new EntriesMapLimits(MaxEntries: 1)));
        Eq(2, OfdEntriesMap.Parse(OfdEntriesMap.ToXml(two, new EntriesMapLimits(MaxEntries: 2))).Entries.Count);
        Refuse(() => OfdEntriesMap.ToXml(one, new EntriesMapLimits(MaxEntries: 0)));
        Eq(0, OfdEntriesMap.Parse(OfdEntriesMap.ToXml(new EntriesMapRecord("1", Array.Empty<EntriesMapEntry>()), new EntriesMapLimits(MaxEntries: 0))).Entries.Count);
        Refuse(() => OfdEntriesMap.ToXml(one, new EntriesMapLimits(MaxTextChars: 4)));
        Refuse(() => OfdEntriesMap.ToXml(new EntriesMapRecord("12345", Array.Empty<EntriesMapEntry>()), new EntriesMapLimits(MaxTextChars: 4)));
        Refuse(() => OfdEntriesMap.Parse(OfdEntriesMap.ToXml(one), new EntriesMapLimits(MaxXmlCharacters: 16)));
        // Invalid limit ranges refuse explicitly.
        Refuse(() => OfdEntriesMap.ToXml(one, new EntriesMapLimits(MaxEntries: -1)));
        Refuse(() => OfdEntriesMap.ToXml(one, new EntriesMapLimits(MaxTextChars: 0)));
        Refuse(() => OfdEntriesMap.ToXml(one, new EntriesMapLimits(MaxXmlCharacters: 0)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ofd-entries-map"); Directory.CreateDirectory(folder);
        var single = new EntriesMapRecord("1", new[] { E1() });
        var multi = new EntriesMapRecord("1", new[] { E1(), E2(), E3() });
        var singleXml = OfdEntriesMap.ToXml(single);
        var multiXml = OfdEntriesMap.ToXml(multi);
        File.WriteAllBytes(Path.Combine(folder, "single-entries-map.xml"), singleXml);
        File.WriteAllBytes(Path.Combine(folder, "multi-entries-map.xml"), multiXml);
        var model = new
        {
            Kind = "OfdEntriesMapKnownAnswer",
            Standard = "GM/T 0099-2020 附录 C 图 C.3 (entriesmap.dat 明密文映射表文件)",
            Single = new { Id = "1", EntryCount = 1, Xml = Text(singleXml), XmlBytes = singleXml.Length, XmlSha256 = Sha(singleXml) },
            Multi = new { Id = "1", EntryCount = 3, Xml = Text(multiXml), XmlBytes = multiXml.Length, XmlSha256 = Sha(multiXml) },
            CryptographicStatus = "STRUCTURE_ONLY"
        };
        File.WriteAllText(Path.Combine(folder, "ofd-entries-map-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }
}