using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm2Commands
{
    const string KatPrivate = "3945208F7B2144B13F36E38AC6D39F95889393692860B51A42FB81EF4DF7C5B8";
    const string KatPublicX = "09F9DF311E5421A150DD7D161E4BC5C672179FAD1833FC076BB08FF356F35020";
    const string KatPublicY = "CCEA490CE26775A52DC6EA718CC1AA600AED05FBF35E084A6632F6072DA9AD13";
    const string KatK = "59276E27D506861A16680F3AD9C02DCCEF3CC1FA3CDBE4CE6D54B80DEAC1BC21";
    const string KatZA = "B2E14C5C79C6DF5B85F4FE7ED8DB7A262B9DA7E07CCB0EA9F4747B8CCDA8A4F3";
    const string KatR = "F5A03B0648D2C4630EEAC513E1BB81A15944DA3827D5B74143AC7EACEEE720B3";
    const string KatS = "B1B6AA29DF212FD8763182BC0D421CA1BB9038FD1F7F42D4840B69C485BBC1AA";
    const string Scope = "Raw SM2-with-SM3 signature primitive (GB/T 32918, sm2p256v1) over caller-supplied synthetic keys; not OFD document signature verification, certificate-chain/trust validation, SM2 encryption or key exchange.";

    internal static int Run(string[] args)
    {
        if (args.Length == 1 && args[0] == "sm2-kat") return KnownAnswer();
        if (args.Length == 1 && args[0] == "sm2-keygen") return KeyGen();
        if (args[0] == "sm2-sign" && args.Length is 3 or 4) return Sign(args, fixedK: false);
        if (args[0] == "sm2-sign-fixed" && args.Length is 4 or 5) return Sign(args, fixedK: true);
        if (args[0] == "sm2-verify" && args.Length is 4 or 5) return VerifyCmd(args);
        throw new ArgumentException("sm2-kat | sm2-keygen | sm2-sign <privHex> <msgHex> [idHex] | sm2-sign-fixed <privHex> <msgHex> <kHex> [idHex] | sm2-verify <pubHex> <msgHex> <sigHex> [idHex]");
    }

    private static int KnownAnswer()
    {
        var priv = Convert.FromHexString(KatPrivate);
        var uid = Sm2Signature.DefaultUserId.ToArray();
        var msg = Encoding.UTF8.GetBytes("message digest");
        var pub = Sm2Signature.DerivePublicKey(priv);
        var za = Sm2Signature.ComputeZA(pub, uid);
        var sig = Sm2Signature.SignWithFixedK(priv, msg, uid, Convert.FromHexString(KatK));
        var pubHex = Convert.ToHexString(pub).ToLowerInvariant();
        var zaHex = Convert.ToHexString(za).ToLowerInvariant();
        var sigHex = Convert.ToHexString(sig).ToLowerInvariant();
        var valid = Sm2Signature.Verify(pub, msg, sig, uid);
        var report = new
        {
            Kind = "Sm2KnownAnswer",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            Standard = "GB/T 32918.5-2017 Appendix A.2",
            PrivateKey = KatPrivate.ToLowerInvariant(),
            PublicKey = pubHex,
            UserId = Convert.ToHexString(uid).ToLowerInvariant(),
            Message = Convert.ToHexString(msg).ToLowerInvariant(),
            K = KatK.ToLowerInvariant(),
            ZA = zaHex,
            R = Convert.ToHexString(sig[..32]).ToLowerInvariant(),
            S = Convert.ToHexString(sig[32..]).ToLowerInvariant(),
            Signature = sigHex,
            PublicKeyMatches = pubHex == ("04" + KatPublicX + KatPublicY).ToLowerInvariant(),
            ZAMatches = zaHex == KatZA.ToLowerInvariant(),
            SignatureMatches = sigHex == (KatR + KatS).ToLowerInvariant(),
            VerifyMatches = valid,
            Scope
        };
        Emit(report);
        return report.PublicKeyMatches && report.ZAMatches && report.SignatureMatches && report.VerifyMatches ? 0 : 1;
    }

    private static int KeyGen()
    {
        var pair = Sm2Signature.GenerateKeyPair();
        var uid = Sm2Signature.DefaultUserId.ToArray();
        var msg = Encoding.UTF8.GetBytes("sm2-keygen synthetic round-trip");
        var sig = Sm2Signature.Sign(pair.PrivateKey, msg, uid);
        var report = new
        {
            Kind = "Sm2KeyPair",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            PrivateKey = Convert.ToHexString(pair.PrivateKey).ToLowerInvariant(),
            PublicKey = Convert.ToHexString(pair.PublicKey).ToLowerInvariant(),
            PrivateKeyBytes = pair.PrivateKey.Length,
            PublicKeyBytes = pair.PublicKey.Length,
            DerivationMatches = pair.PublicKey.AsSpan().SequenceEqual(Sm2Signature.DerivePublicKey(pair.PrivateKey)),
            RoundTripValid = Sm2Signature.Verify(pair.PublicKey, msg, sig, uid),
            Synthetic = true,
            Scope
        };
        Emit(report);
        return report.DerivationMatches && report.RoundTripValid ? 0 : 1;
    }

    private static int Sign(string[] args, bool fixedK)
    {
        var priv = ParseHex(args[1], 64, 64, "SM2 private key must be 64 hex characters (32 bytes).");
        var msg = ParseHex(args[2], 0, 16384, "SM2 message exceeds 8192 bytes.");
        var uid = fixedK
            ? (args.Length == 5 ? ParseHex(args[4], 0, 16382, "SM2 user ID exceeds 8191 bytes.") : Sm2Signature.DefaultUserId.ToArray())
            : (args.Length == 4 ? ParseHex(args[3], 0, 16382, "SM2 user ID exceeds 8191 bytes.") : Sm2Signature.DefaultUserId.ToArray());
        byte[] sig;
        string? kHex = null;
        if (fixedK)
        {
            var k = ParseHex(args[3], 64, 64, "SM2 fixed k must be 64 hex characters (32 bytes).");
            kHex = Convert.ToHexString(k).ToLowerInvariant();
            sig = Sm2Signature.SignWithFixedK(priv, msg, uid, k);
        }
        else
        {
            sig = Sm2Signature.Sign(priv, msg, uid);
        }
        var pub = Sm2Signature.DerivePublicKey(priv);
        var report = new
        {
            Kind = fixedK ? "Sm2SignatureFixedK" : "Sm2Signature",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            PublicKey = Convert.ToHexString(pub).ToLowerInvariant(),
            UserId = Convert.ToHexString(uid).ToLowerInvariant(),
            MessageBytes = msg.Length,
            MessageSha256 = Sha(msg),
            ZA = Convert.ToHexString(Sm2Signature.ComputeZA(pub, uid)).ToLowerInvariant(),
            Nonce = fixedK ? "fixed" : "random",
            K = kHex,
            R = Convert.ToHexString(sig[..32]).ToLowerInvariant(),
            S = Convert.ToHexString(sig[32..]).ToLowerInvariant(),
            Signature = Convert.ToHexString(sig).ToLowerInvariant(),
            SignatureBytes = sig.Length,
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int VerifyCmd(string[] args)
    {
        var pub = ParseHex(args[1], 130, 130, "SM2 public key must be 130 hex characters (65 bytes).");
        var msg = ParseHex(args[2], 0, 16384, "SM2 message exceeds 8192 bytes.");
        var sig = ParseHex(args[3], 128, 128, "SM2 signature must be 128 hex characters (64 bytes).");
        var uid = args.Length == 5 ? ParseHex(args[4], 0, 16382, "SM2 user ID exceeds 8191 bytes.") : Sm2Signature.DefaultUserId.ToArray();
        var valid = Sm2Signature.Verify(pub, msg, sig, uid);
        var report = new
        {
            Kind = "Sm2Verify",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            PublicKey = Convert.ToHexString(pub).ToLowerInvariant(),
            UserId = Convert.ToHexString(uid).ToLowerInvariant(),
            MessageBytes = msg.Length,
            MessageSha256 = Sha(msg),
            SignatureSha256 = Sha(sig),
            Valid = valid,
            Scope
        };
        Emit(report);
        return 0;
    }

    private static byte[] ParseHex(string hex, int minChars, int maxChars, string message)
    {
        if (hex.Length < minChars || hex.Length > maxChars || hex.Length % 2 != 0) throw new ArgumentException(message);
        return Convert.FromHexString(hex);
    }

    private static void Emit(object report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("SM2 summary exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}