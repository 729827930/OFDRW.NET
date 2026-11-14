using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdDecryptSeedTests
{
    internal static readonly (string, Action)[] Cases = [
        ("OFD decryptseed password seed parse/build KAT", PasswordSeedKat),
        ("OFD decryptseed certificate seed parse/build KAT", CertSeedKat),
        ("OFD decryptseed round-trips and byte-stability", RoundTrips),
        ("OFD decryptseed bridge FromFekUsers composes 298", BridgeFromFek),
        ("OFD decryptseed bridge ToFekUsers defaults IV and case", BridgeToFek),
        ("OFD decryptseed carrier fields preserved", CarrierFields),
        ("OFD decryptseed normalizes non-canonical input", Normalization),
        ("OFD decryptseed malformed input refusals", Refusals),
        ("OFD decryptseed budgets refuse oversized input", Budgets),
        ("OFD decryptseed samples and reports are deterministic", Samples)
    ];

    // Synthetic carrier payloads reuse the increment-298 FEK known-answer constants. The EncryptedWK/IV/
    // UserCert bytes are opaque carriers here (no crypto in the structure layer); the bridge tests unwrap
    // them through OfdFekProtection to prove the XML preserves the 298 carriers end-to-end. userCert is a
    // synthetic opaque placeholder, NOT a real certificate.
    const string PwPassword = "ofd-fek-password";
    const string PwFek = "000102030405060708090a0b0c0d0e0f";
    const string PwIv = "101112131415161718191a1b1c1d1e1f";
    const string PwWk = "23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167";
    const string CertPriv = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0";
    const string CertFek = "0f0e0d0c0b0a09080706050403020100";
    const string CertIv = "1f1e1d1c1b1a19181716151413121110";
    const string CertWk = "3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb02210084b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c0420465b75dddd985c2e8948c7b46fdc9bca78126179f3eabd0bfb5ac032570710680410bd0b46c748314a04f1121ecb2f9af717";
    const string CertBlob = "3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274";
    const string Xmlns = "http://www.ofdspec.org/2016";
    const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException or System.Xml.XmlException) { return; } throw new Exception("Expected bounded OFD decryptseed refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static string B64(string hex) => Convert.ToBase64String(Hex(hex));
    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
    static string Text(byte[] xml) => Encoding.UTF8.GetString(xml);
    static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    // Independently hand-written canonical decryptseed.dat text (documented OfdXml serialization convention:
    // double-quote declaration, ofd prefix, root attributes ID/EncryptCaseId then xmlns:ofd, UserInfo[] then
    // ExtendParams, UserInfo children IVValue?/EncryptedWK/UserCert?, compact, self-closing empty elements).
    static string Canonical(string id, string caseId, string userInfos, string extendParams) =>
        Declaration + "<ofd:DecyptSeed ID=\"" + id + "\" EncryptCaseId=\"" + caseId + "\" xmlns:ofd=\"" + Xmlns + "\">" + userInfos + extendParams + "</ofd:DecyptSeed>";

    static OfdFekUserInfo PwCarrier() => new("1.1.1", Hex(PwIv), Hex(PwWk), "alice", "Owner", null);
    static OfdFekUserInfo CertCarrier() => new("1.1.2", Hex(CertIv), Hex(CertWk), "bob", null, Hex(CertBlob));

    static void PasswordSeedKat()
    {
        var record = OfdDecryptSeed.FromFekUsers("1", new[] { PwCarrier() });
        Eq("1", record.Id);
        Eq("1.1.1", record.EncryptCaseId);
        Eq(1, record.UserInfos.Count);
        Eq(0, record.ExtendParams.Count);
        var expected = Canonical("1", "1.1.1",
            "<ofd:UserInfo UserName=\"alice\" UserType=\"Owner\"><ofd:IVValue>" + B64(PwIv) + "</ofd:IVValue><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo>",
            "<ofd:ExtendParams />");
        var xml = OfdDecryptSeed.ToXml(record);
        Eq(expected, Text(xml));
        var parsed = OfdDecryptSeed.Parse(xml);
        Eq("1", parsed.Id);
        Eq("1.1.1", parsed.EncryptCaseId);
        Eq("alice", parsed.UserInfos[0].UserName);
        Eq("Owner", parsed.UserInfos[0].UserType);
        Eq(PwIv, ToHex(parsed.UserInfos[0].Iv!));
        Eq(PwWk, ToHex(parsed.UserInfos[0].EncryptedWk));
        Eq(true, parsed.UserInfos[0].UserCert is null);
        Eq(expected, Text(OfdDecryptSeed.ToXml(parsed)));
        // The carried WK still unwraps through the 298 primitive to the KAT FEK/IV.
        var back = OfdFekProtection.PasswordUnwrap(PwPassword, OfdDecryptSeed.ToFekUsers(parsed)[0]);
        Eq(PwFek, ToHex(back.Fek));
        Eq(PwIv, ToHex(back.Iv));
    }

    static void CertSeedKat()
    {
        var parameters = new[] { new DecryptSeedParameter("algorithm", "SM4-CBC"), new DecryptSeedParameter("empty", null) };
        var record = OfdDecryptSeed.FromFekUsers("2", new[] { CertCarrier() }, parameters);
        Eq("1.1.2", record.EncryptCaseId);
        Eq(2, record.ExtendParams.Count);
        var expected = Canonical("2", "1.1.2",
            "<ofd:UserInfo UserName=\"bob\"><ofd:IVValue>" + B64(CertIv) + "</ofd:IVValue><ofd:EncryptedWK>" + B64(CertWk) + "</ofd:EncryptedWK><ofd:UserCert>" + B64(CertBlob) + "</ofd:UserCert></ofd:UserInfo>",
            "<ofd:ExtendParams><ofd:Parameter Name=\"algorithm\">SM4-CBC</ofd:Parameter><ofd:Parameter Name=\"empty\" /></ofd:ExtendParams>");
        var xml = OfdDecryptSeed.ToXml(record);
        Eq(expected, Text(xml));
        var parsed = OfdDecryptSeed.Parse(xml);
        Eq("bob", parsed.UserInfos[0].UserName);
        Eq(true, parsed.UserInfos[0].UserType is null);
        Eq(CertBlob, ToHex(parsed.UserInfos[0].UserCert!));
        Eq(123, parsed.UserInfos[0].EncryptedWk.Length);
        Eq("algorithm", parsed.ExtendParams[0].Name);
        Eq("SM4-CBC", parsed.ExtendParams[0].Value);
        Eq("empty", parsed.ExtendParams[1].Name);
        Eq(true, parsed.ExtendParams[1].Value is null);
        Eq(expected, Text(OfdDecryptSeed.ToXml(parsed)));
        var back = OfdFekProtection.CertUnwrap(Hex(CertPriv), OfdDecryptSeed.ToFekUsers(parsed)[0]);
        Eq(CertFek, ToHex(back.Fek));
        Eq(CertIv, ToHex(back.Iv));
    }

    static void RoundTrips()
    {
        var records = new[]
        {
            new DecryptSeedRecord("1", "1.1.1", new[] { new DecryptSeedUserInfo("alice", "Owner", null, Hex(PwWk), Hex(PwIv)) }, Array.Empty<DecryptSeedParameter>()),
            new DecryptSeedRecord("9", "1.1.1", new[] { new DecryptSeedUserInfo(null, null, null, Hex(PwWk), null) }, new[] { new DecryptSeedParameter("k", "v") }),
            new DecryptSeedRecord("2", "1.1.2", new[] { new DecryptSeedUserInfo("bob", "User", Hex(CertBlob), Hex(CertWk), Hex(CertIv)) }, Array.Empty<DecryptSeedParameter>()),
            new DecryptSeedRecord("3", "1.1.1", new[]
            {
                new DecryptSeedUserInfo("u1", "Owner", null, Hex(PwWk), Hex(PwIv)),
                new DecryptSeedUserInfo("u2", "User", null, Hex(PwWk), Hex(PwIv))
            }, new[] { new DecryptSeedParameter("a", "1"), new DecryptSeedParameter("b", null) })
        };
        foreach (var record in records)
        {
            var xml = OfdDecryptSeed.ToXml(record);
            var parsed = OfdDecryptSeed.Parse(xml);
            Eq(record.Id, parsed.Id);
            Eq(record.EncryptCaseId, parsed.EncryptCaseId);
            Eq(record.UserInfos.Count, parsed.UserInfos.Count);
            Eq(record.ExtendParams.Count, parsed.ExtendParams.Count);
            for (var i = 0; i < record.UserInfos.Count; i++)
            {
                Eq(record.UserInfos[i].UserName, parsed.UserInfos[i].UserName);
                Eq(record.UserInfos[i].UserType, parsed.UserInfos[i].UserType);
                Eq(record.UserInfos[i].Iv is null, parsed.UserInfos[i].Iv is null);
                Eq(record.UserInfos[i].UserCert is null, parsed.UserInfos[i].UserCert is null);
                Eq(ToHex(record.UserInfos[i].EncryptedWk), ToHex(parsed.UserInfos[i].EncryptedWk));
            }
            // Byte-stability: re-serializing the parsed record reproduces the same canonical bytes.
            Eq(Sha(xml), Sha(OfdDecryptSeed.ToXml(parsed)));
        }
    }

    static void BridgeFromFek()
    {
        var pw = OfdDecryptSeed.FromFekUsers("1", new[] { PwCarrier() });
        Eq("1.1.1", pw.EncryptCaseId);
        Eq("alice", pw.UserInfos[0].UserName);
        var cert = OfdDecryptSeed.FromFekUsers("2", new[] { CertCarrier() });
        Eq("1.1.2", cert.EncryptCaseId);
        Eq(CertBlob, ToHex(cert.UserInfos[0].UserCert!));
        // Multiple carriers sharing one case id are all carried.
        var multi = OfdDecryptSeed.FromFekUsers("5", new[] { PwCarrier(), new OfdFekUserInfo("1.1.1", Hex(PwIv), Hex(PwWk), "carol", "User", null) });
        Eq(2, multi.UserInfos.Count);
        Eq("carol", multi.UserInfos[1].UserName);
        // Mixed case ids are refused.
        Refuse(() => OfdDecryptSeed.FromFekUsers("6", new[] { PwCarrier(), CertCarrier() }));
        Refuse(() => OfdDecryptSeed.FromFekUsers("7", Array.Empty<OfdFekUserInfo>()));
        Refuse(() => OfdDecryptSeed.FromFekUsers("8", new OfdFekUserInfo[] { null! }));
        // A carrier with an unsupported case id is refused.
        Refuse(() => OfdDecryptSeed.FromFekUsers("9", new[] { new OfdFekUserInfo("1.1.3", Hex(PwIv), Hex(PwWk), "x") }));
    }

    static void BridgeToFek()
    {
        // Absent IVValue defaults to 16 zero bytes; the seed case id is re-attached to every carrier.
        var record = new DecryptSeedRecord("4", "1.1.1", new[] { new DecryptSeedUserInfo("alice", null, null, Hex(PwWk), null) }, Array.Empty<DecryptSeedParameter>());
        var carriers = OfdDecryptSeed.ToFekUsers(record);
        Eq(1, carriers.Length);
        Eq("1.1.1", carriers[0].EncryptCaseId);
        Eq(16, carriers[0].Iv.Length);
        Eq(new string('0', 32), ToHex(carriers[0].Iv));
        Eq(PwWk, ToHex(carriers[0].EncryptedWk));
        Eq("alice", carriers[0].UserName);
        // A present IV is preserved verbatim; the defaulted-zero IV carrier bridges back to a seed that
        // carries an explicit 16-zero IVValue (absent IV normalizes to zeros through the FEK carrier).
        var withIv = OfdDecryptSeed.FromFekUsers("4", carriers);
        var zerosRecord = new DecryptSeedRecord("4", "1.1.1", new[] { new DecryptSeedUserInfo("alice", null, null, Hex(PwWk), new byte[16]) }, Array.Empty<DecryptSeedParameter>());
        Eq(Sha(OfdDecryptSeed.ToXml(zerosRecord)), Sha(OfdDecryptSeed.ToXml(withIv)));
        Eq("1.1.1", withIv.EncryptCaseId);
    }

    static void CarrierFields()
    {
        var record = new DecryptSeedRecord("7", "1.1.2",
            new[] { new DecryptSeedUserInfo("bob", "User", Hex(CertBlob), Hex(CertWk), Hex(CertIv)) },
            new[] { new DecryptSeedParameter("名字", "值-éñ"), new DecryptSeedParameter("flag", null) });
        var parsed = OfdDecryptSeed.Parse(OfdDecryptSeed.ToXml(record));
        Eq("bob", parsed.UserInfos[0].UserName);
        Eq("User", parsed.UserInfos[0].UserType);
        Eq(CertIv, ToHex(parsed.UserInfos[0].Iv!));
        Eq(CertBlob, ToHex(parsed.UserInfos[0].UserCert!));
        Eq("名字", parsed.ExtendParams[0].Name);
        Eq("值-éñ", parsed.ExtendParams[0].Value);
        Eq("flag", parsed.ExtendParams[1].Name);
        Eq(true, parsed.ExtendParams[1].Value is null);
    }

    static void Normalization()
    {
        var canonical = Canonical("1", "1.1.1",
            "<ofd:UserInfo UserName=\"alice\" UserType=\"Owner\"><ofd:IVValue>" + B64(PwIv) + "</ofd:IVValue><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo>",
            "<ofd:ExtendParams><ofd:Parameter Name=\"algorithm\">SM4-CBC</ofd:Parameter></ofd:ExtendParams>");
        // Reordered attributes/children, a foreign prefix, single-quote declaration and a padded Parameter
        // value must parse and normalize to the same canonical bytes.
        var reordered = "<?xml version='1.0' encoding='utf-8'?><ns0:DecyptSeed xmlns:ns0=\"" + Xmlns + "\" EncryptCaseId=\"1.1.1\" ID=\"1\">"
            + "<ns0:ExtendParams><ns0:Parameter Name=\"algorithm\">  SM4-CBC  </ns0:Parameter></ns0:ExtendParams>"
            + "<ns0:UserInfo UserType=\"Owner\" UserName=\"alice\"><ns0:EncryptedWK>" + B64(PwWk) + "</ns0:EncryptedWK><ns0:IVValue>" + B64(PwIv) + "</ns0:IVValue></ns0:UserInfo></ns0:DecyptSeed>";
        var parsed = OfdDecryptSeed.Parse(Utf8(reordered));
        Eq("1", parsed.Id);
        Eq("SM4-CBC", parsed.ExtendParams[0].Value);
        Eq(canonical, Text(OfdDecryptSeed.ToXml(parsed)));
        // Pretty-printed whitespace between elements is tolerated and normalized away.
        var pretty = Declaration + "\n<ofd:DecyptSeed ID=\"1\" EncryptCaseId=\"1.1.1\" xmlns:ofd=\"" + Xmlns + "\">\n  <ofd:UserInfo UserName=\"alice\" UserType=\"Owner\">\n    <ofd:IVValue>" + B64(PwIv) + "</ofd:IVValue>\n    <ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK>\n  </ofd:UserInfo>\n  <ofd:ExtendParams>\n    <ofd:Parameter Name=\"algorithm\">SM4-CBC</ofd:Parameter>\n  </ofd:ExtendParams>\n</ofd:DecyptSeed>";
        Eq(canonical, Text(OfdDecryptSeed.ToXml(OfdDecryptSeed.Parse(Utf8(pretty)))));
    }

    static void Refusals()
    {
        var good = Canonical("1", "1.1.1",
            "<ofd:UserInfo UserName=\"alice\"><ofd:IVValue>" + B64(PwIv) + "</ofd:IVValue><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo>",
            "<ofd:ExtendParams />");
        string Wrap(string inner, string attrs = "ID=\"1\" EncryptCaseId=\"1.1.1\"") =>
            Declaration + "<ofd:DecyptSeed " + attrs + " xmlns:ofd=\"" + Xmlns + "\">" + inner + "</ofd:DecyptSeed>";
        var user = "<ofd:UserInfo UserName=\"alice\"><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo>";
        Refuse(() => OfdDecryptSeed.Parse(Utf8("not xml")));
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Declaration + "<ofd:Wrong xmlns:ofd=\"" + Xmlns + "\" />")));
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(user + "<ofd:ExtendParams />", "EncryptCaseId=\"1.1.1\""))));   // missing ID
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(user + "<ofd:ExtendParams />", "ID=\"1\""))));                  // missing EncryptCaseId
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(user + "<ofd:ExtendParams />", "ID=\"\" EncryptCaseId=\"1.1.1\"")))); // empty ID
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(user + "<ofd:ExtendParams />", "ID=\"1\" EncryptCaseId=\"1.1.3\"")))); // unsupported case
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:ExtendParams />"))));                                     // no UserInfo
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(user))));                                                       // missing ExtendParams
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo UserName=\"a\" /><ofd:ExtendParams />"))));      // missing EncryptedWK
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo><ofd:ExtendParams />")))); // duplicate WK
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(user + "<ofd:ExtendParams /><ofd:ExtendParams />"))));          // duplicate ExtendParams
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo UserName=\"a\" EncryptedWK=\"x\"><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo><ofd:ExtendParams />")))); // unknown attribute
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(user + "<ofd:ExtendParams /><ofd:Bogus />"))));                 // unknown child
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo UserName=\"a\">stray<ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo><ofd:ExtendParams />")))); // mixed text
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo UserName=\"a\" UserType=\"Admin\"><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo><ofd:ExtendParams />")))); // bad UserType
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo><ofd:IVValue>" + Convert.ToBase64String(new byte[15]) + "</ofd:IVValue><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo><ofd:ExtendParams />")))); // IV not 16
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo><ofd:EncryptedWK> " + B64(PwWk) + "</ofd:EncryptedWK></ofd:UserInfo><ofd:ExtendParams />")))); // Base64 whitespace
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo><ofd:EncryptedWK>####</ofd:EncryptedWK></ofd:UserInfo><ofd:ExtendParams />")))); // Base64 charset
        // Certificate case requires UserCert; password case forbids it.
        var certUser = "<ofd:UserInfo UserName=\"bob\"><ofd:EncryptedWK>" + B64(CertWk) + "</ofd:EncryptedWK></ofd:UserInfo>";
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap(certUser + "<ofd:ExtendParams />", "ID=\"2\" EncryptCaseId=\"1.1.2\"")))); // 1.1.2 missing UserCert
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Wrap("<ofd:UserInfo UserName=\"alice\"><ofd:EncryptedWK>" + B64(PwWk) + "</ofd:EncryptedWK><ofd:UserCert>" + B64(CertBlob) + "</ofd:UserCert></ofd:UserInfo><ofd:ExtendParams />")))); // 1.1.1 with UserCert
        Refuse(() => OfdDecryptSeed.Parse(Utf8(Declaration + "<!DOCTYPE x [<!ENTITY a SYSTEM \"file:///never-read\">]><ofd:DecyptSeed xmlns:ofd=\"" + Xmlns + "\" ID=\"1\" EncryptCaseId=\"1.1.1\">&a;</ofd:DecyptSeed>"))); // DTD prohibited
        // ToXml-side record validation.
        Refuse(() => OfdDecryptSeed.ToXml(new DecryptSeedRecord("", "1.1.1", new[] { new DecryptSeedUserInfo("a", null, null, Hex(PwWk), Hex(PwIv)) }, Array.Empty<DecryptSeedParameter>())));
        Refuse(() => OfdDecryptSeed.ToXml(new DecryptSeedRecord("1", "1.1.2", new[] { new DecryptSeedUserInfo("b", null, null, Hex(CertWk), Hex(CertIv)) }, Array.Empty<DecryptSeedParameter>()))); // cert without UserCert
        Refuse(() => OfdDecryptSeed.ToXml(new DecryptSeedRecord("1", "1.1.1", Array.Empty<DecryptSeedUserInfo>(), Array.Empty<DecryptSeedParameter>())));
        Refuse(() => OfdDecryptSeed.ToXml(null!));
        Eq(good, Text(OfdDecryptSeed.ToXml(OfdDecryptSeed.Parse(Utf8(good)))));
    }

    static void Budgets()
    {
        var user = new DecryptSeedUserInfo("alice", "Owner", null, Hex(PwWk), Hex(PwIv));
        var certUser = new DecryptSeedUserInfo("bob", null, Hex(CertBlob), Hex(CertWk), Hex(CertIv));
        var one = new DecryptSeedRecord("1", "1.1.1", new[] { user }, Array.Empty<DecryptSeedParameter>());
        var two = new DecryptSeedRecord("1", "1.1.1", new[] { user, user }, Array.Empty<DecryptSeedParameter>());
        var param = new DecryptSeedRecord("1", "1.1.1", new[] { user }, new[] { new DecryptSeedParameter("k", "v") });
        Refuse(() => OfdDecryptSeed.ToXml(two, new DecryptSeedLimits(MaxUserInfos: 1)));
        Eq(1, OfdDecryptSeed.Parse(OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxUserInfos: 1))).UserInfos.Count);
        Refuse(() => OfdDecryptSeed.ToXml(param, new DecryptSeedLimits(MaxParameters: 0)));
        Eq(0, OfdDecryptSeed.Parse(OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxParameters: 0))).ExtendParams.Count);
        Refuse(() => OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxEncryptedWkBytes: 16)));
        Refuse(() => OfdDecryptSeed.ToXml(new DecryptSeedRecord("2", "1.1.2", new[] { certUser }, Array.Empty<DecryptSeedParameter>()), new DecryptSeedLimits(MaxCertificateBytes: 16)));
        Refuse(() => OfdDecryptSeed.ToXml(new DecryptSeedRecord("12345", "1.1.1", new[] { user }, Array.Empty<DecryptSeedParameter>()), new DecryptSeedLimits(MaxTextChars: 4)));
        Refuse(() => OfdDecryptSeed.Parse(OfdDecryptSeed.ToXml(one), new DecryptSeedLimits(MaxXmlCharacters: 16)));
        // Invalid limit ranges refuse explicitly.
        Refuse(() => OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxUserInfos: 0)));
        Refuse(() => OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxParameters: -1)));
        Refuse(() => OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxEncryptedWkBytes: 0)));
        Refuse(() => OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxCertificateBytes: 0)));
        Refuse(() => OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxTextChars: 0)));
        Refuse(() => OfdDecryptSeed.ToXml(one, new DecryptSeedLimits(MaxXmlCharacters: 0)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ofd-decrypt-seed"); Directory.CreateDirectory(folder);
        var pwRecord = OfdDecryptSeed.FromFekUsers("1", new[] { PwCarrier() });
        var certRecord = OfdDecryptSeed.FromFekUsers("2", new[] { CertCarrier() }, new[] { new DecryptSeedParameter("algorithm", "SM4-CBC"), new DecryptSeedParameter("empty", null) });
        var pwXml = OfdDecryptSeed.ToXml(pwRecord);
        var certXml = OfdDecryptSeed.ToXml(certRecord);
        File.WriteAllBytes(Path.Combine(folder, "password-seed.dat"), pwXml);
        File.WriteAllBytes(Path.Combine(folder, "cert-seed.dat"), certXml);
        var pwBack = OfdFekProtection.PasswordUnwrap(PwPassword, OfdDecryptSeed.ToFekUsers(OfdDecryptSeed.Parse(pwXml))[0]);
        var certBack = OfdFekProtection.CertUnwrap(Hex(CertPriv), OfdDecryptSeed.ToFekUsers(OfdDecryptSeed.Parse(certXml))[0]);
        var model = new
        {
            Kind = "OfdDecryptSeedKnownAnswer",
            Standard = "GM/T 0099-2020 附录 C.2 (decryptseed.dat 密钥描述文件)",
            Password = new
            {
                Id = "1", EncryptCaseId = "1.1.1", UserName = "alice", UserType = "Owner",
                Iv = PwIv, EncryptedWk = PwWk, EncryptedWkBytes = Hex(PwWk).Length, UserCert = (string?)null,
                ExtendParams = Array.Empty<object>(), Xml = Text(pwXml), XmlBytes = pwXml.Length, XmlSha256 = Sha(pwXml),
                UnwrappedFek = ToHex(pwBack.Fek), UnwrappedIv = ToHex(pwBack.Iv)
            },
            Certificate = new
            {
                Id = "2", EncryptCaseId = "1.1.2", UserName = "bob", UserType = (string?)null,
                Iv = CertIv, EncryptedWk = CertWk, EncryptedWkBytes = Hex(CertWk).Length, UserCert = CertBlob, UserCertBytes = Hex(CertBlob).Length,
                ExtendParams = new object[] { new { Name = "algorithm", Value = "SM4-CBC" }, new { Name = "empty", Value = (string?)null } },
                Xml = Text(certXml), XmlBytes = certXml.Length, XmlSha256 = Sha(certXml),
                UnwrappedFek = ToHex(certBack.Fek), UnwrappedIv = ToHex(certBack.Iv)
            },
            CryptographicStatus = "STRUCTURE_ONLY"
        };
        File.WriteAllText(Path.Combine(folder, "ofd-decrypt-seed-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }
}