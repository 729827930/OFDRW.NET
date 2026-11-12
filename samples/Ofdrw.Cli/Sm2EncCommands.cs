using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm2EncCommands
{
    const string KatPrivate = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0";
    const string KatPublic = "04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119";
    const string KatK = "4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f";
    const string KatCipher = "0411c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb84b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c0137e757931553826a245a0baef73e2a693a861c6e93509cda65c2b97c0ab2edd76b28b93a4b3765997a3bbc58f998731d0aa2";
    const string Scope = "Raw SM2 public-key encryption primitive (GB/T 32918.4, sm2p256v1) producing GM/T 0009-2012 C1C3C2 over caller-supplied synthetic keys; not the OFD document encryption container, ASN.1 SM2Cipher wrapper, or key exchange.";

    internal static int Run(string[] args)
    {
        if (args.Length == 1 && args[0] == "sm2-enc-kat") return KnownAnswer();
        if (args.Length == 1 && args[0] == "sm2-enc-keygen") return KeyGen();
        if (args[0] == "sm2-encrypt" && args.Length == 3) return EncryptCmd(args, fixedK: false);
        if (args[0] == "sm2-enc-fixed" && args.Length == 4) return EncryptCmd(args, fixedK: true);
        if (args[0] == "sm2-decrypt" && args.Length == 3) return DecryptCmd(args);
        throw new ArgumentException("sm2-enc-kat | sm2-enc-keygen | sm2-encrypt <pubHex> <msgHex> | sm2-enc-fixed <pubHex> <msgHex> <kHex> | sm2-decrypt <privHex> <cipherHex>");
    }

    private static int KnownAnswer()
    {
        var priv = Convert.FromHexString(KatPrivate);
        var msg = Encoding.UTF8.GetBytes("encryption standard");
        var pub = Sm2Encryption.DerivePublicKey(priv);
        var cipher = Sm2Encryption.EncryptWithFixedK(pub, msg, Convert.FromHexString(KatK));
        var pubHex = Convert.ToHexString(pub).ToLowerInvariant();
        var cipherHex = Convert.ToHexString(cipher).ToLowerInvariant();
        var plain = Sm2Encryption.Decrypt(priv, cipher);
        var report = new
        {
            Kind = "Sm2EncryptionKnownAnswer",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            Standard = "GB/T 32918.4-2016 (fixed-nonce example vector)",
            Layout = "C1C3C2 (GM/T 0009-2012)",
            PrivateKey = KatPrivate,
            PublicKey = pubHex,
            Message = Convert.ToHexString(msg).ToLowerInvariant(),
            K = KatK,
            C1 = Convert.ToHexString(cipher[..65]).ToLowerInvariant(),
            C3 = Convert.ToHexString(cipher[65..97]).ToLowerInvariant(),
            C2 = Convert.ToHexString(cipher[97..]).ToLowerInvariant(),
            Cipher = cipherHex,
            CipherBytes = cipher.Length,
            PublicKeyMatches = pubHex == KatPublic,
            CipherMatches = cipherHex == KatCipher,
            DecryptMatches = plain.AsSpan().SequenceEqual(msg),
            Scope
        };
        Emit(report);
        return report.PublicKeyMatches && report.CipherMatches && report.DecryptMatches ? 0 : 1;
    }

    private static int KeyGen()
    {
        var pair = Sm2Encryption.GenerateKeyPair();
        var msg = Encoding.UTF8.GetBytes("sm2-enc-keygen synthetic round-trip");
        var cipher = Sm2Encryption.Encrypt(pair.PublicKey, msg);
        var plain = Sm2Encryption.Decrypt(pair.PrivateKey, cipher);
        var report = new
        {
            Kind = "Sm2EncryptionKeyPair",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            PrivateKey = Convert.ToHexString(pair.PrivateKey).ToLowerInvariant(),
            PublicKey = Convert.ToHexString(pair.PublicKey).ToLowerInvariant(),
            PrivateKeyBytes = pair.PrivateKey.Length,
            PublicKeyBytes = pair.PublicKey.Length,
            DerivationMatches = pair.PublicKey.AsSpan().SequenceEqual(Sm2Encryption.DerivePublicKey(pair.PrivateKey)),
            RoundTripMatches = plain.AsSpan().SequenceEqual(msg),
            Synthetic = true,
            Scope
        };
        Emit(report);
        return report.DerivationMatches && report.RoundTripMatches ? 0 : 1;
    }

    private static int EncryptCmd(string[] args, bool fixedK)
    {
        var pub = ParseHex(args[1], 130, 130, "SM2 public key must be 130 hex characters (65 bytes).");
        var msg = ParseHex(args[2], 2, 16384, "SM2 message must be 1..8192 bytes (non-empty).");
        byte[] cipher;
        string? kHex = null;
        if (fixedK)
        {
            var k = ParseHex(args[3], 64, 64, "SM2 fixed k must be 64 hex characters (32 bytes).");
            kHex = Convert.ToHexString(k).ToLowerInvariant();
            cipher = Sm2Encryption.EncryptWithFixedK(pub, msg, k);
        }
        else
        {
            cipher = Sm2Encryption.Encrypt(pub, msg);
        }
        var report = new
        {
            Kind = fixedK ? "Sm2EncryptionFixedK" : "Sm2Encryption",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            Layout = "C1C3C2 (GM/T 0009-2012)",
            PublicKey = Convert.ToHexString(pub).ToLowerInvariant(),
            MessageBytes = msg.Length,
            MessageSha256 = Sha(msg),
            Nonce = fixedK ? "fixed" : "random",
            K = kHex,
            C1 = Convert.ToHexString(cipher[..65]).ToLowerInvariant(),
            C3 = Convert.ToHexString(cipher[65..97]).ToLowerInvariant(),
            C2 = Convert.ToHexString(cipher[97..]).ToLowerInvariant(),
            Cipher = Convert.ToHexString(cipher).ToLowerInvariant(),
            CipherBytes = cipher.Length,
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int DecryptCmd(string[] args)
    {
        var priv = ParseHex(args[1], 64, 64, "SM2 private key must be 64 hex characters (32 bytes).");
        var cipher = ParseHex(args[2], 196, 16578, "SM2 ciphertext must be 98..8289 bytes (C1||C3||non-empty C2).");
        var plain = Sm2Encryption.Decrypt(priv, cipher);
        var report = new
        {
            Kind = "Sm2Decryption",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            Layout = "C1C3C2 (GM/T 0009-2012)",
            CipherBytes = cipher.Length,
            CipherSha256 = Sha(cipher),
            MessageBytes = plain.Length,
            Message = Convert.ToHexString(plain).ToLowerInvariant(),
            MessageSha256 = Sha(plain),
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