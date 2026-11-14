using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdEncryptionsTests
{
    internal static readonly (string, Action)[] Cases = [
        ("OFD encryptions single-operation descriptor KAT", SingleKat),
        ("OFD encryptions chained multi-operation descriptor KAT", ChainedKat),
        ("OFD encryptions round-trips and byte-stability", RoundTrips),
        ("OFD encryptions MaxId mirrors upstream maxID", MaxIdBehavior),
        ("OFD encryptions provider fields preserved", ProviderFields),
        ("OFD encryptions parameters absent/empty/valued", ParametersFields),
        ("OFD encryptions normalizes non-canonical input", Normalization),
        ("OFD encryptions malformed input refusals", Refusals),
        ("OFD encryptions budgets refuse oversized input", Budgets),
        ("OFD encryptions samples and reports are deterministic", Samples)
    ];

    // Synthetic descriptor metadata only. DecryptSeedLoc/EntriesMapLoc/ID are opaque container references
    // (to increment-299 decryptseed.dat / increment-301 entriesmap.dat); no path is resolved, no crypto is
    // performed, no real key/certificate/document is read. ExtendData is a synthetic opaque Base64 blob.
    const string Xmlns = "http://www.ofdspec.org/2016";
    const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
    const string ExtendHex = "0102030405";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException or System.Xml.XmlException) { return; } throw new Exception("Expected bounded OFD encryptions refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static string B64(string hex) => Convert.ToBase64String(Hex(hex));
    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
    static string Text(byte[] xml) => Encoding.UTF8.GetString(xml);
    static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    // Independently hand-written canonical Encryptions.xml text (documented OfdXml serialization convention:
    // double-quote declaration, ofd prefix, root xmlns:ofd, EncryptInfo[] children; EncryptInfo attributes
    // ID/Relative? then children Provider/EncryptScope/Parameters?/EncryptDate?/DecryptSeedLoc/EntriesMapLoc;
    // Provider attributes Name/Company?/Version?/ProtocolVer? then optional ExtendData; compact, self-closing
    // empty elements, no trailing newline).
    static string Canonical(string encryptInfos) =>
        Declaration + "<ofd:Encryptions xmlns:ofd=\"" + Xmlns + "\">" + encryptInfos + "</ofd:Encryptions>";

    const string SingleInfo =
        "<ofd:EncryptInfo ID=\"1\"><ofd:Provider Name=\"ofdrw-crypto\" Company=\"ofdrw.org\" Version=\"2.5.0\" />"
        + "<ofd:EncryptScope>All</ofd:EncryptScope><ofd:EncryptDate>2021-07-13T18:10:12</ofd:EncryptDate>"
        + "<ofd:DecryptSeedLoc>decryptseed.dat</ofd:DecryptSeedLoc><ofd:EntriesMapLoc>entriesmap.dat</ofd:EntriesMapLoc></ofd:EncryptInfo>";

    static string ChainedInfo() =>
        SingleInfo
        + "<ofd:EncryptInfo ID=\"2\" Relative=\"1\"><ofd:Provider Name=\"合成-加密器\" Company=\"示例公司\" Version=\"1.0\" ProtocolVer=\"2.0\">"
        + "<ofd:ExtendData>" + B64(ExtendHex) + "</ofd:ExtendData></ofd:Provider><ofd:EncryptScope>All</ofd:EncryptScope>"
        + "<ofd:Parameters><ofd:Parameter Name=\"algorithm\" Type=\"string\">SM4-CBC</ofd:Parameter><ofd:Parameter Name=\"名字\">值-éñ</ofd:Parameter><ofd:Parameter Name=\"empty\" /></ofd:Parameters>"
        + "<ofd:EncryptDate>2022-01-02T03:04:05</ofd:EncryptDate><ofd:DecryptSeedLoc>decryptseed-2.dat</ofd:DecryptSeedLoc><ofd:EntriesMapLoc>entriesmap-2.dat</ofd:EntriesMapLoc></ofd:EncryptInfo>";

    static EncryptionsProvider Provider1() => new("ofdrw-crypto", "ofdrw.org", "2.5.0", null, null);
    static EncryptionsInfo Info1() => new("1", null, Provider1(), "All", null, "2021-07-13T18:10:12", "decryptseed.dat", "entriesmap.dat");
    static EncryptionsInfo Info2() => new("2", "1",
        new EncryptionsProvider("合成-加密器", "示例公司", "1.0", "2.0", Hex(ExtendHex)), "All",
        new[] { new EncryptionsParameter("algorithm", "string", "SM4-CBC"), new EncryptionsParameter("名字", null, "值-éñ"), new EncryptionsParameter("empty", null, null) },
        "2022-01-02T03:04:05", "decryptseed-2.dat", "entriesmap-2.dat");

    static void SingleKat()
    {
        var record = new EncryptionsRecord(new[] { Info1() });
        Eq(1, record.EncryptInfos.Count);
        Eq(1, OfdEncryptions.MaxId(record));
        var expected = Canonical(SingleInfo);
        var xml = OfdEncryptions.ToXml(record);
        Eq(expected, Text(xml));
        var parsed = OfdEncryptions.Parse(xml);
        Eq(1, parsed.EncryptInfos.Count);
        var info = parsed.EncryptInfos[0];
        Eq("1", info.Id);
        Eq(true, info.Relative is null);
        Eq("ofdrw-crypto", info.Provider.Name);
        Eq("ofdrw.org", info.Provider.Company);
        Eq("2.5.0", info.Provider.Version);
        Eq(true, info.Provider.ProtocolVer is null);
        Eq(true, info.Provider.ExtendData is null);
        Eq("All", info.EncryptScope);
        Eq(true, info.Parameters is null);
        Eq("2021-07-13T18:10:12", info.EncryptDate);
        Eq("decryptseed.dat", info.DecryptSeedLoc);
        Eq("entriesmap.dat", info.EntriesMapLoc);
        Eq(expected, Text(OfdEncryptions.ToXml(parsed)));
    }

    static void ChainedKat()
    {
        var record = new EncryptionsRecord(new[] { Info1(), Info2() });
        Eq(2, OfdEncryptions.MaxId(record));
        var expected = Canonical(ChainedInfo());
        var xml = OfdEncryptions.ToXml(record);
        Eq(expected, Text(xml));
        var parsed = OfdEncryptions.Parse(xml);
        Eq(2, parsed.EncryptInfos.Count);
        var second = parsed.EncryptInfos[1];
        Eq("2", second.Id);
        Eq("1", second.Relative);
        Eq("合成-加密器", second.Provider.Name);
        Eq("示例公司", second.Provider.Company);
        Eq("2.0", second.Provider.ProtocolVer);
        Eq(ExtendHex, ToHex(second.Provider.ExtendData!));
        Eq(3, second.Parameters!.Count);
        Eq("algorithm", second.Parameters[0].Name);
        Eq("string", second.Parameters[0].Type);
        Eq("SM4-CBC", second.Parameters[0].Value);
        Eq("名字", second.Parameters[1].Name);
        Eq("值-éñ", second.Parameters[1].Value);
        Eq("empty", second.Parameters[2].Name);
        Eq(true, second.Parameters[2].Value is null);
        Eq("2022-01-02T03:04:05", second.EncryptDate);
        Eq(expected, Text(OfdEncryptions.ToXml(parsed)));
    }

    static void RoundTrips()
    {
        var records = new[]
        {
            new EncryptionsRecord(Array.Empty<EncryptionsInfo>()),
            new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, null), "All", null, null, "s.dat", "m.dat") }),
            new EncryptionsRecord(new[] { Info1(), Info2() }),
            new EncryptionsRecord(new[] { new EncryptionsInfo("9", "3", new EncryptionsProvider("p", "c", "v", "pv", Hex(ExtendHex)), "Part", Array.Empty<EncryptionsParameter>(), "2020-12-31T23:59:59", "a.dat", "b.dat") })
        };
        // An empty Encryptions root serializes self-closing and round-trips.
        Eq(Declaration + "<ofd:Encryptions xmlns:ofd=\"" + Xmlns + "\" />", Text(OfdEncryptions.ToXml(records[0])));
        Eq(0, OfdEncryptions.MaxId(records[0]));
        foreach (var record in records)
        {
            var xml = OfdEncryptions.ToXml(record);
            var parsed = OfdEncryptions.Parse(xml);
            Eq(record.EncryptInfos.Count, parsed.EncryptInfos.Count);
            for (var i = 0; i < record.EncryptInfos.Count; i++)
            {
                var a = record.EncryptInfos[i]; var b = parsed.EncryptInfos[i];
                Eq(a.Id, b.Id); Eq(a.Relative, b.Relative); Eq(a.EncryptScope, b.EncryptScope);
                Eq(a.EncryptDate, b.EncryptDate); Eq(a.DecryptSeedLoc, b.DecryptSeedLoc); Eq(a.EntriesMapLoc, b.EntriesMapLoc);
                Eq(a.Provider.Name, b.Provider.Name); Eq(a.Provider.Company, b.Provider.Company);
                Eq(a.Provider.Version, b.Provider.Version); Eq(a.Provider.ProtocolVer, b.Provider.ProtocolVer);
                Eq(a.Provider.ExtendData is null, b.Provider.ExtendData is null);
                Eq(a.Parameters is null, b.Parameters is null);
                if (a.Parameters != null) Eq(a.Parameters.Count, b.Parameters!.Count);
            }
            Eq(Sha(xml), Sha(OfdEncryptions.ToXml(parsed)));
        }
    }

    static void MaxIdBehavior()
    {
        static EncryptionsRecord Ids(params string[] ids) => new(ids.Select(id => new EncryptionsInfo(id, null, new EncryptionsProvider("p", null, null, null, null), "All", null, null, "s.dat", "m.dat")).ToArray());
        Eq(3, OfdEncryptions.MaxId(Ids("3", "1", "2")));
        Eq(5, OfdEncryptions.MaxId(Ids("abc", "5", "x")));
        Eq(0, OfdEncryptions.MaxId(Ids("x", "y")));
        Eq(0, OfdEncryptions.MaxId(new EncryptionsRecord(Array.Empty<EncryptionsInfo>())));
        Eq(7, OfdEncryptions.MaxId(Ids("7", "-2")));                       // negatives never exceed the 0 floor
        Eq(4, OfdEncryptions.MaxId(Ids("999999999999999999999", "4")));    // overflow ignored like NumberFormatException
        Refuse(() => OfdEncryptions.MaxId(null!));
    }

    static void ProviderFields()
    {
        var record = new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("名字-éñ", "公司", "9.9", "2.0", Hex("aabbcc")), "All", null, null, "s.dat", "m.dat") });
        var parsed = OfdEncryptions.Parse(OfdEncryptions.ToXml(record));
        var p = parsed.EncryptInfos[0].Provider;
        Eq("名字-éñ", p.Name); Eq("公司", p.Company); Eq("9.9", p.Version); Eq("2.0", p.ProtocolVer);
        Eq("aabbcc", ToHex(p.ExtendData!));
        Eq(3, p.ExtendData!.Length);
        // Name is required and non-empty; optional attributes are absent when null.
        Refuse(() => OfdEncryptions.ToXml(new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("", null, null, null, null), "All", null, null, "s.dat", "m.dat") })));
        var minimal = OfdEncryptions.Parse(OfdEncryptions.ToXml(new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, null), "All", null, null, "s.dat", "m.dat") })));
        Eq(true, minimal.EncryptInfos[0].Provider.Company is null);
        Eq(true, minimal.EncryptInfos[0].Provider.ExtendData is null);
    }

    static void ParametersFields()
    {
        // null Parameters -> absent element; empty list -> present self-closing Parameters.
        var absent = new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, null), "All", null, null, "s.dat", "m.dat") });
        Eq(true, OfdEncryptions.Parse(OfdEncryptions.ToXml(absent)).EncryptInfos[0].Parameters is null);
        Eq(true, !Text(OfdEncryptions.ToXml(absent)).Contains("Parameters"));
        var empty = new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, null), "All", Array.Empty<EncryptionsParameter>(), null, "s.dat", "m.dat") });
        var emptyParsed = OfdEncryptions.Parse(OfdEncryptions.ToXml(empty));
        Eq(0, emptyParsed.EncryptInfos[0].Parameters!.Count);
        Eq(true, Text(OfdEncryptions.ToXml(empty)).Contains("<ofd:Parameters />"));
        // Valued/Type/UTF-8 parameters and padded-value Trim normalization.
        var valued = new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, null), "All",
            new[] { new EncryptionsParameter("k", "string", "  v  "), new EncryptionsParameter("名字", null, "值-éñ") }, null, "s.dat", "m.dat") });
        var vp = OfdEncryptions.Parse(OfdEncryptions.ToXml(valued)).EncryptInfos[0].Parameters!;
        Eq("v", vp[0].Value); Eq("string", vp[0].Type); Eq("名字", vp[1].Name); Eq("值-éñ", vp[1].Value); Eq(true, vp[1].Type is null);
    }

    static void Normalization()
    {
        var canonical = Canonical(SingleInfo);
        // Reordered attributes/children, a foreign prefix, single-quote declaration and a padded EncryptScope
        // must parse and normalize to the same canonical bytes.
        var reordered = "<?xml version='1.0' encoding='utf-8'?><ns0:Encryptions xmlns:ns0=\"" + Xmlns + "\">"
            + "<ns0:EncryptInfo ID=\"1\"><ns0:EntriesMapLoc>entriesmap.dat</ns0:EntriesMapLoc><ns0:DecryptSeedLoc>decryptseed.dat</ns0:DecryptSeedLoc>"
            + "<ns0:EncryptDate>2021-07-13T18:10:12</ns0:EncryptDate><ns0:EncryptScope>  All  </ns0:EncryptScope>"
            + "<ns0:Provider Version=\"2.5.0\" Company=\"ofdrw.org\" Name=\"ofdrw-crypto\" /></ns0:EncryptInfo></ns0:Encryptions>";
        var parsed = OfdEncryptions.Parse(Utf8(reordered));
        Eq("All", parsed.EncryptInfos[0].EncryptScope);
        Eq(canonical, Text(OfdEncryptions.ToXml(parsed)));
        // Pretty-printed whitespace between elements is tolerated and normalized away.
        var pretty = Declaration + "\n<ofd:Encryptions xmlns:ofd=\"" + Xmlns + "\">\n  <ofd:EncryptInfo ID=\"1\">\n    <ofd:Provider Name=\"ofdrw-crypto\" Company=\"ofdrw.org\" Version=\"2.5.0\" />\n    <ofd:EncryptScope>All</ofd:EncryptScope>\n    <ofd:EncryptDate>2021-07-13T18:10:12</ofd:EncryptDate>\n    <ofd:DecryptSeedLoc>decryptseed.dat</ofd:DecryptSeedLoc>\n    <ofd:EntriesMapLoc>entriesmap.dat</ofd:EntriesMapLoc>\n  </ofd:EncryptInfo>\n</ofd:Encryptions>";
        Eq(canonical, Text(OfdEncryptions.ToXml(OfdEncryptions.Parse(Utf8(pretty)))));
        // A padded Parameter value normalizes to its trimmed form.
        var padded = Canonical("<ofd:EncryptInfo ID=\"1\"><ofd:Provider Name=\"p\" /><ofd:EncryptScope>All</ofd:EncryptScope><ofd:Parameters><ofd:Parameter Name=\"k\">  v  </ofd:Parameter></ofd:Parameters><ofd:DecryptSeedLoc>s.dat</ofd:DecryptSeedLoc><ofd:EntriesMapLoc>m.dat</ofd:EntriesMapLoc></ofd:EncryptInfo>");
        var trimmed = Canonical("<ofd:EncryptInfo ID=\"1\"><ofd:Provider Name=\"p\" /><ofd:EncryptScope>All</ofd:EncryptScope><ofd:Parameters><ofd:Parameter Name=\"k\">v</ofd:Parameter></ofd:Parameters><ofd:DecryptSeedLoc>s.dat</ofd:DecryptSeedLoc><ofd:EntriesMapLoc>m.dat</ofd:EntriesMapLoc></ofd:EncryptInfo>");
        Eq(trimmed, Text(OfdEncryptions.ToXml(OfdEncryptions.Parse(Utf8(padded)))));
    }

    static void Refusals()
    {
        string Wrap(string inner) => Declaration + "<ofd:Encryptions xmlns:ofd=\"" + Xmlns + "\">" + inner + "</ofd:Encryptions>";
        const string provider = "<ofd:Provider Name=\"p\" />";
        const string scope = "<ofd:EncryptScope>All</ofd:EncryptScope>";
        const string seed = "<ofd:DecryptSeedLoc>s.dat</ofd:DecryptSeedLoc>";
        const string map = "<ofd:EntriesMapLoc>m.dat</ofd:EntriesMapLoc>";
        string Info(string inner, string attrs = "ID=\"1\"") => "<ofd:EncryptInfo " + attrs + ">" + inner + "</ofd:EncryptInfo>";
        var good = Wrap(Info(provider + scope + seed + map));

        Refuse(() => OfdEncryptions.Parse(Utf8("not xml")));
        Refuse(() => OfdEncryptions.Parse(Utf8(Declaration + "<ofd:Wrong xmlns:ofd=\"" + Xmlns + "\" />")));
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + seed + map, "")))));                 // missing ID
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + seed + map, "ID=\"\"")))));          // empty ID
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(scope + seed + map)))));                               // missing Provider
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + seed + map)))));                            // missing EncryptScope
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + map)))));                           // missing DecryptSeedLoc
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + seed)))));                          // missing EntriesMapLoc
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + "<ofd:EncryptScope>  </ofd:EncryptScope>" + seed + map))))); // empty scope
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + provider + scope + seed + map)))));         // duplicate Provider
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + scope + seed + map)))));            // duplicate EncryptScope
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + seed + map, "ID=\"1\" Bogus=\"x\""))))); // unknown attribute
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + seed + map) + "<ofd:Bogus />"))));  // unknown child
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap("<ofd:EncryptInfo ID=\"1\">stray" + provider + scope + seed + map + "</ofd:EncryptInfo>")))); // mixed text
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info("<ofd:Provider />" + scope + seed + map)))));          // Provider missing Name
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info("<ofd:Provider Name=\"\" />" + scope + seed + map))))); // Provider empty Name
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info("<ofd:Provider Name=\"p\" Bogus=\"x\" />" + scope + seed + map))))); // Provider unknown attribute
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info("<ofd:Provider Name=\"p\"><ofd:ExtendData> " + B64(ExtendHex) + "</ofd:ExtendData></ofd:Provider>" + scope + seed + map))))); // ExtendData Base64 whitespace
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info("<ofd:Provider Name=\"p\"><ofd:ExtendData>####</ofd:ExtendData></ofd:Provider>" + scope + seed + map))))); // ExtendData Base64 charset
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + "<ofd:EncryptDate>2021-07-13T18:10:12Z</ofd:EncryptDate>" + seed + map))))); // EncryptDate timezone
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + "<ofd:EncryptDate>2021-7-13T18:10:12</ofd:EncryptDate>" + seed + map))))); // EncryptDate single-digit month
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + "<ofd:Parameters><ofd:Parameter /></ofd:Parameters>" + seed + map))))); // Parameter missing Name
        Refuse(() => OfdEncryptions.Parse(Utf8(Wrap(Info(provider + scope + "<ofd:Parameters /><ofd:Parameters />" + seed + map))))); // duplicate Parameters
        Refuse(() => OfdEncryptions.Parse(Utf8(Declaration + "<!DOCTYPE x [<!ENTITY a SYSTEM \"file:///never-read\">]><ofd:Encryptions xmlns:ofd=\"" + Xmlns + "\">&a;</ofd:Encryptions>"))); // DTD prohibited
        // ToXml-side record validation.
        Refuse(() => OfdEncryptions.ToXml(null!));
        Refuse(() => OfdEncryptions.ToXml(new EncryptionsRecord(new EncryptionsInfo[] { null! })));
        Refuse(() => OfdEncryptions.ToXml(new EncryptionsRecord(new[] { new EncryptionsInfo("", null, new EncryptionsProvider("p", null, null, null, null), "All", null, null, "s.dat", "m.dat") })));
        Refuse(() => OfdEncryptions.ToXml(new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, null!, "All", null, null, "s.dat", "m.dat") })));
        Refuse(() => OfdEncryptions.ToXml(new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, null), "All", null, "2021-07-13", "s.dat", "m.dat") })));
        Refuse(() => OfdEncryptions.ToXml(new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, Array.Empty<byte>()), "All", null, null, "s.dat", "m.dat") })));
        Eq(good, Text(OfdEncryptions.ToXml(OfdEncryptions.Parse(Utf8(good)))));
    }

    static void Budgets()
    {
        var one = new EncryptionsRecord(new[] { Info1() });
        var two = new EncryptionsRecord(new[] { Info1(), Info2() });
        var withParam = new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, null), "All", new[] { new EncryptionsParameter("k", null, "v") }, null, "s.dat", "m.dat") });
        var withExtend = new EncryptionsRecord(new[] { new EncryptionsInfo("1", null, new EncryptionsProvider("p", null, null, null, Hex(ExtendHex)), "All", null, null, "s.dat", "m.dat") });
        Refuse(() => OfdEncryptions.ToXml(two, new EncryptionsLimits(MaxEncryptInfos: 1)));
        Eq(2, OfdEncryptions.Parse(OfdEncryptions.ToXml(two, new EncryptionsLimits(MaxEncryptInfos: 2))).EncryptInfos.Count);
        Refuse(() => OfdEncryptions.ToXml(one, new EncryptionsLimits(MaxEncryptInfos: 0)));
        Eq(0, OfdEncryptions.Parse(OfdEncryptions.ToXml(new EncryptionsRecord(Array.Empty<EncryptionsInfo>()), new EncryptionsLimits(MaxEncryptInfos: 0))).EncryptInfos.Count);
        Refuse(() => OfdEncryptions.ToXml(withParam, new EncryptionsLimits(MaxParameters: 0)));
        Refuse(() => OfdEncryptions.ToXml(withExtend, new EncryptionsLimits(MaxExtendDataBytes: 4)));
        Refuse(() => OfdEncryptions.ToXml(new EncryptionsRecord(new[] { new EncryptionsInfo("12345", null, new EncryptionsProvider("p", null, null, null, null), "All", null, null, "s.dat", "m.dat") }), new EncryptionsLimits(MaxTextChars: 4)));
        Refuse(() => OfdEncryptions.Parse(OfdEncryptions.ToXml(one), new EncryptionsLimits(MaxXmlCharacters: 16)));
        // Invalid limit ranges refuse explicitly.
        Refuse(() => OfdEncryptions.ToXml(one, new EncryptionsLimits(MaxEncryptInfos: -1)));
        Refuse(() => OfdEncryptions.ToXml(one, new EncryptionsLimits(MaxParameters: -1)));
        Refuse(() => OfdEncryptions.ToXml(one, new EncryptionsLimits(MaxExtendDataBytes: 0)));
        Refuse(() => OfdEncryptions.ToXml(one, new EncryptionsLimits(MaxTextChars: 0)));
        Refuse(() => OfdEncryptions.ToXml(one, new EncryptionsLimits(MaxXmlCharacters: 0)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ofd-encryptions"); Directory.CreateDirectory(folder);
        var single = new EncryptionsRecord(new[] { Info1() });
        var chained = new EncryptionsRecord(new[] { Info1(), Info2() });
        var singleXml = OfdEncryptions.ToXml(single);
        var chainedXml = OfdEncryptions.ToXml(chained);
        File.WriteAllBytes(Path.Combine(folder, "single-encryptions.xml"), singleXml);
        File.WriteAllBytes(Path.Combine(folder, "chained-encryptions.xml"), chainedXml);
        var model = new
        {
            Kind = "OfdEncryptionsKnownAnswer",
            Standard = "GM/T 0099-2020 附录 C.3 (Encryptions.xml 解密入口文件)",
            Single = new { EncryptInfoCount = 1, MaxId = OfdEncryptions.MaxId(single), Xml = Text(singleXml), XmlBytes = singleXml.Length, XmlSha256 = Sha(singleXml) },
            Chained = new { EncryptInfoCount = 2, MaxId = OfdEncryptions.MaxId(chained), Xml = Text(chainedXml), XmlBytes = chainedXml.Length, XmlSha256 = Sha(chainedXml) },
            CryptographicStatus = "STRUCTURE_ONLY"
        };
        File.WriteAllText(Path.Combine(folder, "ofd-encryptions-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }
}