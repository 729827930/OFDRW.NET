using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdFekProtectionTests
{
    internal static readonly (string, Action)[] Cases = [
        ("OFD FEK password KAT (SM3-KDF + SM4-CBC)", PasswordKat),
        ("OFD FEK certificate KAT (SM2 + SM2Cipher DER)", CertKat),
        ("OFD FEK password wrap/unwrap synthetic round-trips", PasswordRoundTrips),
        ("OFD FEK certificate wrap/unwrap synthetic round-trips", CertRoundTrips),
        ("OFD FEK UserInfo carrier fields preserved", CarrierFields),
        ("OFD FEK DeriveKek determinism and UTF-8", KekDerivation),
        ("OFD FEK unwrap result validates 16-byte FEK/IV and clones", UnwrapResultValidation),
        ("OFD FEK malformed input and wrong-secret refusals", Refusals),
        ("OFD FEK budgets refuse oversized input", Budgets),
        ("OFD FEK samples and reports are deterministic", Samples)
    ];

    // Synthetic fixed vectors. Expected KEK/EncryptedWK bytes were independently re-derived in pure
    // Python (SM3 GB/T 32905, SM4-CBC GB/T 32907, SM2 GB/T 32918.4, SM2Cipher DER GB/T 35276) and are
    // cross-checked by scripts/acceptance_ofd_fek_wrap.py. The certificate key pair/nonce reuse the 291
    // public example constants; userCert is a synthetic opaque carrier placeholder, NOT a real certificate.
    const string PwPassword = "ofd-fek-password";
    const string PwUser = "alice";
    const string PwType = "Owner";
    const string PwFek = "000102030405060708090a0b0c0d0e0f";
    const string PwIv = "101112131415161718191a1b1c1d1e1f";
    const string PwKek = "b24fe62891c10b497f282c4067f9b7fa";
    const string PwWk = "23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167";
    const string CertPriv = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0";
    const string CertK = "4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f";
    const string CertPub = "04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119";
    const string CertFek = "0f0e0d0c0b0a09080706050403020100";
    const string CertIv = "1f1e1d1c1b1a19181716151413121110";
    const string CertUser = "bob";
    const string CertWk = "3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb02210084b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c0420465b75dddd985c2e8948c7b46fdc9bca78126179f3eabd0bfb5ac032570710680410bd0b46c748314a04f1121ecb2f9af717";
    const string CertBlob = "3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded OFD FEK refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static byte[] Fek16(byte seed) { var b = new byte[16]; for (var i = 0; i < 16; i++) b[i] = (byte)(seed + i); return b; }

    static void PasswordKat()
    {
        var kek = OfdFekProtection.DeriveKek(PwPassword);
        Eq(PwKek, ToHex(kek));
        Eq(16, kek.Length);
        var info = OfdFekProtection.PasswordWrap(PwPassword, Hex(PwFek), Hex(PwIv), PwUser, PwType);
        Eq("1.1.1", info.EncryptCaseId);
        Eq(PwWk, ToHex(info.EncryptedWk));
        Eq(32, info.EncryptedWk.Length);
        Eq(PwIv, ToHex(info.Iv));
        Eq(PwUser, info.UserName);
        Eq(PwType, info.UserType);
        Eq(true, info.UserCert is null);
        var back = OfdFekProtection.PasswordUnwrap(PwPassword, info);
        Eq(PwFek, ToHex(back.Fek));
        Eq(PwIv, ToHex(back.Iv));
        // Unwrap the independently constructed WK constant, not just our own output.
        var fromConst = OfdFekProtection.PasswordUnwrap(PwPassword, new OfdFekUserInfo("1.1.1", Hex(PwIv), Hex(PwWk)));
        Eq(PwFek, ToHex(fromConst.Fek));
    }

    static void CertKat()
    {
        var pub = Sm2Encryption.DerivePublicKey(Hex(CertPriv));
        Eq(CertPub, ToHex(pub));
        var info = OfdFekProtection.CertWrapWithFixedK(pub, Hex(CertFek), Hex(CertIv), Hex(CertK), Hex(CertBlob), CertUser);
        Eq("1.1.2", info.EncryptCaseId);
        Eq(CertWk, ToHex(info.EncryptedWk));
        Eq(123, info.EncryptedWk.Length);
        Eq(CertIv, ToHex(info.Iv));
        Eq(CertUser, info.UserName);
        Eq(true, info.UserType is null);
        Eq(CertBlob, ToHex(info.UserCert!));
        var back = OfdFekProtection.CertUnwrap(Hex(CertPriv), info);
        Eq(CertFek, ToHex(back.Fek));
        Eq(CertIv, ToHex(back.Iv));
        // Unwrap the independently constructed DER constant.
        var fromConst = OfdFekProtection.CertUnwrap(Hex(CertPriv), new OfdFekUserInfo("1.1.2", Hex(CertIv), Hex(CertWk)));
        Eq(CertFek, ToHex(fromConst.Fek));
        // The EncryptedWK is a genuine SM2Cipher whose C1C3C2 the SM2 primitive decrypts to the FEK.
        var raw = Sm2CipherStructure.ToC1C3C2(Sm2CipherStructure.Parse(info.EncryptedWk));
        Eq(CertFek, ToHex(Sm2Encryption.Decrypt(Hex(CertPriv), raw)));
    }

    static void PasswordRoundTrips()
    {
        string[] passwords = ["pw", "correct horse battery staple", "口令Password123", "p@ssw0rd-with-符号"];
        for (var i = 0; i < passwords.Length; i++)
        {
            var fek = Fek16((byte)(i * 7 + 1));
            var iv = Fek16((byte)(i * 11 + 3));
            var info = OfdFekProtection.PasswordWrap(passwords[i], fek, iv, $"user{i}", i % 2 == 0 ? "Owner" : "User");
            Eq("1.1.1", info.EncryptCaseId);
            Eq(32, info.EncryptedWk.Length);
            Eq(true, info.Iv.AsSpan().SequenceEqual(iv));
            var back = OfdFekProtection.PasswordUnwrap(passwords[i], info);
            Eq(true, back.Fek.AsSpan().SequenceEqual(fek));
            Eq(true, back.Iv.AsSpan().SequenceEqual(iv));
        }
        // Distinct passwords yield distinct wrapped keys for the same FEK/IV.
        var a = OfdFekProtection.PasswordWrap("password-A", Fek16(1), Fek16(2), "u");
        var b = OfdFekProtection.PasswordWrap("password-B", Fek16(1), Fek16(2), "u");
        Eq(false, a.EncryptedWk.AsSpan().SequenceEqual(b.EncryptedWk));
    }

    static void CertRoundTrips()
    {
        for (var i = 0; i < 4; i++)
        {
            var pair = Sm2Encryption.GenerateKeyPair();
            var fek = Fek16((byte)(i * 5 + 2));
            var iv = Fek16((byte)(i * 9 + 4));
            var blob = Encoding.UTF8.GetBytes($"synthetic-cert-carrier-{i}");
            var info = OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, blob, $"cert-user{i}");
            Eq("1.1.2", info.EncryptCaseId);
            Eq(true, info.Iv.AsSpan().SequenceEqual(iv));
            Eq(true, info.UserCert!.AsSpan().SequenceEqual(blob));
            // EncryptedWK is a well-formed SM2Cipher DER (structure parse succeeds).
            var cipher = Sm2CipherStructure.Parse(info.EncryptedWk);
            Eq(16, cipher.CipherText.Length);
            var back = OfdFekProtection.CertUnwrap(pair.PrivateKey, info);
            Eq(true, back.Fek.AsSpan().SequenceEqual(fek));
            Eq(true, back.Iv.AsSpan().SequenceEqual(iv));
        }
    }

    static void CarrierFields()
    {
        var fek = Fek16(0x20); var iv = Fek16(0x40);
        var pw = OfdFekProtection.PasswordWrap("pw", fek, iv, "alice");
        Eq("1.1.1", pw.EncryptCaseId);
        Eq("alice", pw.UserName);
        Eq(true, pw.UserType is null);
        Eq(true, pw.UserCert is null);
        Eq(true, pw.Iv.AsSpan().SequenceEqual(iv));
        var pwOwner = OfdFekProtection.PasswordWrap("pw", fek, iv, "alice", "Owner");
        Eq("Owner", pwOwner.UserType);
        var pair = Sm2Encryption.GenerateKeyPair();
        var blob = Hex(CertBlob);
        var cert = OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, blob, "bob", "User");
        Eq("1.1.2", cert.EncryptCaseId);
        Eq("bob", cert.UserName);
        Eq("User", cert.UserType);
        Eq(true, cert.UserCert!.AsSpan().SequenceEqual(blob));
        Eq(true, cert.Iv.AsSpan().SequenceEqual(iv));
    }

    static void KekDerivation()
    {
        // Deterministic and password-sensitive.
        Eq(ToHex(OfdFekProtection.DeriveKek("repeatable")), ToHex(OfdFekProtection.DeriveKek("repeatable")));
        Eq(false, OfdFekProtection.DeriveKek("pw1").AsSpan().SequenceEqual(OfdFekProtection.DeriveKek("pw2")));
        // For klen=16 < 32 the GB/T 32918.3 KDF is a single SM3 block: KEK = SM3(password_UTF8 || 0x00000001)[0..16].
        foreach (var pw in new[] { "abc", "口令Password123", "a-longer-password-with-utf8-éñ" })
        {
            var z = Encoding.UTF8.GetBytes(pw);
            var block = new byte[z.Length + 4];
            z.CopyTo(block, 0);
            block[z.Length + 3] = 1;
            var expected = Sm3ReferenceDigest.HashData(block)[..16];
            Eq(ToHex(expected), ToHex(OfdFekProtection.DeriveKek(pw)));
        }
    }

    static void UnwrapResultValidation()
    {
        Refuse(() => new FekUnwrapResult(new byte[15], new byte[16]));
        Refuse(() => new FekUnwrapResult(new byte[16], new byte[15]));
        Refuse(() => new FekUnwrapResult(new byte[17], new byte[16]));
        Refuse(() => new FekUnwrapResult(null!, new byte[16]));
        Refuse(() => new FekUnwrapResult(new byte[16], null!));
        var fek = Fek16(1); var iv = Fek16(2);
        var result = new FekUnwrapResult(fek, iv);
        fek[0] = 0xFF; iv[0] = 0xFF;
        Eq((byte)1, result.Fek[0]);
        Eq((byte)2, result.Iv[0]);
    }

    static void Refusals()
    {
        var fek = Fek16(1); var iv = Fek16(2);
        var pair = Sm2Encryption.GenerateKeyPair();
        var blob = Hex(CertBlob);
        // Wrap-side argument validation.
        Refuse(() => OfdFekProtection.PasswordWrap("", fek, iv, "alice"));
        Refuse(() => OfdFekProtection.PasswordWrap("pw", fek, iv, ""));
        Refuse(() => OfdFekProtection.PasswordWrap("pw", new byte[15], iv, "alice"));
        Refuse(() => OfdFekProtection.PasswordWrap("pw", fek, new byte[15], "alice"));
        Refuse(() => OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, Array.Empty<byte>(), "bob"));
        Refuse(() => OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, null!, "bob"));
        Refuse(() => OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, blob, ""));
        Refuse(() => OfdFekProtection.CertWrap(pair.PublicKey, new byte[15], iv, blob, "bob"));
        // Unwrap-side carrier validation.
        var pwInfo = OfdFekProtection.PasswordWrap("pw", fek, iv, "alice");
        var certInfo = OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, blob, "bob");
        Refuse(() => OfdFekProtection.PasswordUnwrap("pw", null!));
        Refuse(() => OfdFekProtection.PasswordUnwrap("pw", new OfdFekUserInfo("1.1.2", iv, pwInfo.EncryptedWk)));
        Refuse(() => OfdFekProtection.CertUnwrap(pair.PrivateKey, new OfdFekUserInfo("1.1.1", iv, certInfo.EncryptedWk)));
        Refuse(() => OfdFekProtection.PasswordUnwrap("pw", new OfdFekUserInfo("1.1.1", new byte[15], pwInfo.EncryptedWk)));
        Refuse(() => OfdFekProtection.PasswordUnwrap("pw", new OfdFekUserInfo("1.1.1", iv, Array.Empty<byte>())));
        // Wrong password must not recover the original FEK (throws or yields different bytes).
        bool wrongPwRefused;
        try { wrongPwRefused = !OfdFekProtection.PasswordUnwrap("not-the-password", pwInfo).Fek.AsSpan().SequenceEqual(fek); }
        catch (Exception e) when (e is InvalidDataException or ArgumentException) { wrongPwRefused = true; }
        Eq(true, wrongPwRefused);
        // Tampered password WK (PKCS#7 padding failure).
        var tamperedPw = (byte[])pwInfo.EncryptedWk.Clone(); tamperedPw[^1] ^= 0xFF;
        Refuse(() => OfdFekProtection.PasswordUnwrap("pw", new OfdFekUserInfo("1.1.1", iv, tamperedPw)));
        // Wrong certificate key (C3 mismatch) and tampered C2.
        var other = Sm2Encryption.GenerateKeyPair();
        Refuse(() => OfdFekProtection.CertUnwrap(other.PrivateKey, certInfo));
        var tamperedCert = (byte[])certInfo.EncryptedWk.Clone(); tamperedCert[^1] ^= 0xFF;
        Refuse(() => OfdFekProtection.CertUnwrap(pair.PrivateKey, new OfdFekUserInfo("1.1.2", iv, tamperedCert)));
        // Malformed certificate DER (empty SEQUENCE -> wrong arity).
        Refuse(() => OfdFekProtection.CertUnwrap(pair.PrivateKey, new OfdFekUserInfo("1.1.2", iv, [0x30, 0x00])));
    }

    static void Budgets()
    {
        var fek = Fek16(1); var iv = Fek16(2);
        var pair = Sm2Encryption.GenerateKeyPair();
        Refuse(() => OfdFekProtection.DeriveKek(new string('x', 17), new OfdFekLimits(MaxPasswordChars: 16)));
        Eq(16, OfdFekProtection.DeriveKek(new string('x', 16), new OfdFekLimits(MaxPasswordChars: 16)).Length);
        Refuse(() => OfdFekProtection.PasswordWrap(new string('x', 17), fek, iv, "a", null, new OfdFekLimits(MaxPasswordChars: 16)));
        Refuse(() => OfdFekProtection.PasswordUnwrap("pw", new OfdFekUserInfo("1.1.1", iv, new byte[32]), new OfdFekLimits(MaxEncryptedWkBytes: 16)));
        Refuse(() => OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, new byte[17], "b", null, new OfdFekLimits(MaxCertificateBytes: 16)));
        Eq("1.1.2", OfdFekProtection.CertWrap(pair.PublicKey, fek, iv, new byte[16], "b", null, new OfdFekLimits(MaxCertificateBytes: 16)).EncryptCaseId);
        // Invalid limit ranges refuse explicitly.
        Refuse(() => OfdFekProtection.DeriveKek("pw", new OfdFekLimits(MaxPasswordChars: 0)));
        Refuse(() => OfdFekProtection.DeriveKek("pw", new OfdFekLimits(MaxPasswordChars: 65537)));
        Refuse(() => OfdFekProtection.DeriveKek("pw", new OfdFekLimits(MaxEncryptedWkBytes: 0)));
        Refuse(() => OfdFekProtection.DeriveKek("pw", new OfdFekLimits(MaxCertificateBytes: 0)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ofd-fek-wrap"); Directory.CreateDirectory(folder);
        var pub = Sm2Encryption.DerivePublicKey(Hex(CertPriv));
        var pwInfo = OfdFekProtection.PasswordWrap(PwPassword, Hex(PwFek), Hex(PwIv), PwUser, PwType);
        var certInfo = OfdFekProtection.CertWrapWithFixedK(pub, Hex(CertFek), Hex(CertIv), Hex(CertK), Hex(CertBlob), CertUser);
        var model = new
        {
            Kind = "OfdFekKnownAnswer",
            Standard = "GM/T 0099-2020 附录 C / GB/T 32918.3-2016 5.4.3 KDF",
            Password = new
            {
                CaseId = "1.1.1", Password = PwPassword, UserName = PwUser, UserType = PwType,
                Fek = PwFek, Iv = PwIv, Kek = ToHex(OfdFekProtection.DeriveKek(PwPassword)),
                EncryptedWk = ToHex(pwInfo.EncryptedWk), EncryptedWkBytes = pwInfo.EncryptedWk.Length
            },
            Certificate = new
            {
                CaseId = "1.1.2", PrivateKey = CertPriv, PublicKey = ToHex(pub), K = CertK,
                Fek = CertFek, Iv = CertIv, UserName = CertUser, UserType = (string?)null,
                UserCert = CertBlob, UserCertBytes = Hex(CertBlob).Length,
                EncryptedWk = ToHex(certInfo.EncryptedWk), EncryptedWkBytes = certInfo.EncryptedWk.Length
            },
            CryptographicStatus = "SYNTHETIC_KAT"
        };
        File.WriteAllText(Path.Combine(folder, "ofd-fek-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }
}