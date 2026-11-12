using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdFekCommands
{
    const string KatPassword = "ofd-fek-password";
    const string KatPasswordUser = "alice";
    const string KatPasswordType = "Owner";
    const string KatPasswordFek = "000102030405060708090a0b0c0d0e0f";
    const string KatPasswordIv = "101112131415161718191a1b1c1d1e1f";
    const string KatPasswordKek = "b24fe62891c10b497f282c4067f9b7fa";
    const string KatPasswordWk = "23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167";
    const string KatCertPrivate = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0";
    const string KatCertK = "4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f";
    const string KatCertPublic = "04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119";
    const string KatCertFek = "0f0e0d0c0b0a09080706050403020100";
    const string KatCertIv = "1f1e1d1c1b1a19181716151413121110";
    const string KatCertUser = "bob";
    const string KatCertWk = "3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb02210084b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c0420465b75dddd985c2e8948c7b46fdc9bca78126179f3eabd0bfb5ac032570710680410bd0b46c748314a04f1121ecb2f9af717";
    const string KatCertBlob = "3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274";
    const string Standard = "GM/T 0099-2020 附录 C / GB/T 32918.3-2016 5.4.3 KDF";
    const string Scope = "Bounded OFD FEK wrap/unwrap primitive (GM/T 0099-2020 附录 C): password SM3-KDF+SM4-CBC (1.1.1) and certificate SM2+SM2Cipher DER (1.1.2) over caller-supplied synthetic keys; not the OFD document encryption container, UserInfo/DecyptSeed XML, package integration or integrity protection.";

    internal static int Run(string[] args)
    {
        if (args.Length == 1 && args[0] == "fek-kat") return KnownAnswer();
        if (args[0] == "fek-wrap" && args.Length >= 2) return Wrap(args);
        if (args[0] == "fek-unwrap" && args.Length >= 2) return Unwrap(args);
        throw new ArgumentException("fek-kat | fek-wrap password <password> <fekHex> <ivHex> <userName> [userType] | fek-wrap cert <pubHex> <fekHex> <ivHex> <userCertHex> <userName> [userType] [--k=<kHex>] | fek-unwrap password <password> <ivHex> <encryptedWkHex> | fek-unwrap cert <privHex> <ivHex> <encryptedWkHex>");
    }

    private static int KnownAnswer()
    {
        var pwFek = Convert.FromHexString(KatPasswordFek);
        var pwIv = Convert.FromHexString(KatPasswordIv);
        var kek = OfdFekProtection.DeriveKek(KatPassword);
        var pwInfo = OfdFekProtection.PasswordWrap(KatPassword, pwFek, pwIv, KatPasswordUser, KatPasswordType);
        var pwBack = OfdFekProtection.PasswordUnwrap(KatPassword, pwInfo);
        var kekHex = Hex(kek);
        var pwWkHex = Hex(pwInfo.EncryptedWk);

        var certPriv = Convert.FromHexString(KatCertPrivate);
        var certFek = Convert.FromHexString(KatCertFek);
        var certIv = Convert.FromHexString(KatCertIv);
        var certBlob = Convert.FromHexString(KatCertBlob);
        var certPub = Sm2Encryption.DerivePublicKey(certPriv);
        var certInfo = OfdFekProtection.CertWrapWithFixedK(certPub, certFek, certIv, Convert.FromHexString(KatCertK), certBlob, KatCertUser);
        var certBack = OfdFekProtection.CertUnwrap(certPriv, certInfo);
        var certPubHex = Hex(certPub);
        var certWkHex = Hex(certInfo.EncryptedWk);

        var report = new
        {
            Kind = "OfdFekKnownAnswer",
            Standard,
            Password = new
            {
                CaseId = OfdFekProtection.PasswordCaseId,
                Password = KatPassword,
                UserName = KatPasswordUser,
                UserType = KatPasswordType,
                Fek = KatPasswordFek,
                Iv = KatPasswordIv,
                Kek = kekHex,
                EncryptedWk = pwWkHex,
                EncryptedWkBytes = pwInfo.EncryptedWk.Length,
                KekMatches = kekHex == KatPasswordKek,
                EncryptedWkMatches = pwWkHex == KatPasswordWk,
                UnwrapMatches = pwBack.Fek.AsSpan().SequenceEqual(pwFek) && pwBack.Iv.AsSpan().SequenceEqual(pwIv)
            },
            Certificate = new
            {
                CaseId = OfdFekProtection.CertCaseId,
                PrivateKey = KatCertPrivate,
                PublicKey = certPubHex,
                K = KatCertK,
                Fek = KatCertFek,
                Iv = KatCertIv,
                UserName = KatCertUser,
                UserType = (string?)null,
                UserCert = KatCertBlob,
                UserCertBytes = certBlob.Length,
                EncryptedWk = certWkHex,
                EncryptedWkBytes = certInfo.EncryptedWk.Length,
                PublicKeyMatches = certPubHex == KatCertPublic,
                EncryptedWkMatches = certWkHex == KatCertWk,
                UnwrapMatches = certBack.Fek.AsSpan().SequenceEqual(certFek) && certBack.Iv.AsSpan().SequenceEqual(certIv)
            },
            Scope
        };
        Emit(report);
        var p = report.Password;
        var c = report.Certificate;
        return p.KekMatches && p.EncryptedWkMatches && p.UnwrapMatches && c.PublicKeyMatches && c.EncryptedWkMatches && c.UnwrapMatches ? 0 : 1;
    }

    private static int Wrap(string[] args)
    {
        if (args[1] == "password") return WrapPassword(args);
        if (args[1] == "cert") return WrapCert(args);
        throw new ArgumentException("fek-wrap mode must be 'password' or 'cert'.");
    }

    private static int WrapPassword(string[] args)
    {
        if (args.Length is < 6 or > 7) throw new ArgumentException("fek-wrap password <password> <fekHex> <ivHex> <userName> [userType]");
        var password = args[2];
        var fek = ParseHex(args[3], 32, 32, "OFD FEK must be 32 hex characters (16 bytes).");
        var iv = ParseHex(args[4], 32, 32, "OFD FEK IV must be 32 hex characters (16 bytes).");
        var userName = args[5];
        var userType = args.Length == 7 ? args[6] : null;
        var info = OfdFekProtection.PasswordWrap(password, fek, iv, userName, userType);
        var report = new
        {
            Kind = "OfdFekWrap",
            Mode = "password",
            CaseId = info.EncryptCaseId,
            Standard,
            UserName = info.UserName,
            UserType = info.UserType,
            Fek = Hex(fek),
            Iv = Hex(iv),
            Kek = Hex(OfdFekProtection.DeriveKek(password)),
            EncryptedWk = Hex(info.EncryptedWk),
            EncryptedWkBytes = info.EncryptedWk.Length,
            UserCert = (string?)null,
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int WrapCert(string[] args)
    {
        var positional = new List<string>();
        string? kHex = null;
        for (var i = 2; i < args.Length; i++)
        {
            if (args[i].StartsWith("--k=", StringComparison.Ordinal)) kHex = args[i][4..];
            else positional.Add(args[i]);
        }
        if (positional.Count is < 5 or > 6) throw new ArgumentException("fek-wrap cert <pubHex> <fekHex> <ivHex> <userCertHex> <userName> [userType] [--k=<kHex>]");
        var pub = ParseHex(positional[0], 130, 130, "SM2 public key must be 130 hex characters (65 bytes).");
        var fek = ParseHex(positional[1], 32, 32, "OFD FEK must be 32 hex characters (16 bytes).");
        var iv = ParseHex(positional[2], 32, 32, "OFD FEK IV must be 32 hex characters (16 bytes).");
        var userCert = ParseHex(positional[3], 2, 2 * 1024 * 1024, "OFD FEK userCert must be 1..1048576 bytes of hex.");
        var userName = positional[4];
        var userType = positional.Count == 6 ? positional[5] : null;
        OfdFekUserInfo info;
        string? normalizedK = null;
        if (kHex != null)
        {
            var k = ParseHex(kHex, 64, 64, "SM2 fixed k must be 64 hex characters (32 bytes).");
            normalizedK = Hex(k);
            info = OfdFekProtection.CertWrapWithFixedK(pub, fek, iv, k, userCert, userName, userType);
        }
        else
        {
            info = OfdFekProtection.CertWrap(pub, fek, iv, userCert, userName, userType);
        }
        var report = new
        {
            Kind = "OfdFekWrap",
            Mode = "certificate",
            CaseId = info.EncryptCaseId,
            Standard,
            UserName = info.UserName,
            UserType = info.UserType,
            Fek = Hex(fek),
            Iv = Hex(iv),
            PublicKey = Hex(pub),
            Nonce = normalizedK != null ? "fixed" : "random",
            K = normalizedK,
            EncryptedWk = Hex(info.EncryptedWk),
            EncryptedWkBytes = info.EncryptedWk.Length,
            UserCert = Hex(userCert),
            UserCertBytes = userCert.Length,
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int Unwrap(string[] args)
    {
        if (args[1] == "password") return UnwrapPassword(args);
        if (args[1] == "cert") return UnwrapCert(args);
        throw new ArgumentException("fek-unwrap mode must be 'password' or 'cert'.");
    }

    private static int UnwrapPassword(string[] args)
    {
        if (args.Length != 5) throw new ArgumentException("fek-unwrap password <password> <ivHex> <encryptedWkHex>");
        var password = args[2];
        var iv = ParseHex(args[3], 32, 32, "OFD FEK IV must be 32 hex characters (16 bytes).");
        var wk = ParseHex(args[4], 2, 2 * 1024 * 1024, "OFD FEK EncryptedWK must be 1..1048576 bytes of hex.");
        var info = new OfdFekUserInfo(OfdFekProtection.PasswordCaseId, iv, wk);
        var result = OfdFekProtection.PasswordUnwrap(password, info);
        EmitUnwrap("password", OfdFekProtection.PasswordCaseId, iv, wk, result);
        return 0;
    }

    private static int UnwrapCert(string[] args)
    {
        if (args.Length != 5) throw new ArgumentException("fek-unwrap cert <privHex> <ivHex> <encryptedWkHex>");
        var priv = ParseHex(args[2], 64, 64, "SM2 private key must be 64 hex characters (32 bytes).");
        var iv = ParseHex(args[3], 32, 32, "OFD FEK IV must be 32 hex characters (16 bytes).");
        var wk = ParseHex(args[4], 2, 2 * 1024 * 1024, "OFD FEK EncryptedWK must be 1..1048576 bytes of hex.");
        var info = new OfdFekUserInfo(OfdFekProtection.CertCaseId, iv, wk);
        var result = OfdFekProtection.CertUnwrap(priv, info);
        EmitUnwrap("certificate", OfdFekProtection.CertCaseId, iv, wk, result);
        return 0;
    }

    private static void EmitUnwrap(string mode, string caseId, byte[] iv, byte[] wk, FekUnwrapResult result)
    {
        var report = new
        {
            Kind = "OfdFekUnwrap",
            Mode = mode,
            CaseId = caseId,
            Iv = Hex(iv),
            EncryptedWkBytes = wk.Length,
            EncryptedWkSha256 = Sha(wk),
            Fek = Hex(result.Fek),
            FekBytes = result.Fek.Length,
            IvBytes = result.Iv.Length,
            Scope
        };
        Emit(report);
    }

    private static byte[] ParseHex(string hex, int minChars, int maxChars, string message)
    {
        if (hex.Length < minChars || hex.Length > maxChars || hex.Length % 2 != 0) throw new ArgumentException(message);
        return Convert.FromHexString(hex);
    }

    private static void Emit(object report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("OFD FEK summary exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}