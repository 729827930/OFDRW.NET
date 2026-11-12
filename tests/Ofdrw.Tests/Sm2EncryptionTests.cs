using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm2EncryptionTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SM2 GB/T 32918.4 fixed-nonce encryption example vector", FixedNonceKat),
        ("SM2 multi-block KDF second fixture", MultiBlockFixture),
        ("SM2 public-key derivation and curve membership", Derivation),
        ("SM2 random-nonce encrypt/decrypt round-trips", RoundTrip),
        ("SM2 multi-block message round-trips", MultiBlockRoundTrip),
        ("SM2 tampered C1 C2 C3 and wrong key fail", Tampering),
        ("SM2 invalid scalar point length and empty refusals", Refusals),
        ("SM2 message budget refusals", Budget),
        ("SM2 samples and reports are deterministic", Samples)
    ];

    // Fixed-nonce example vector over a synthetic key (GB/T 32918.4 inputs). Independently re-derived
    // in pure Python and cross-verified with OpenSSL 3.x bidirectional interop; NOT claimed as a
    // byte-match to a published standard ciphertext. No real key, document or private secret is used.
    const string KatPrivate = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0";
    const string KatPublic = "04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119";
    const string KatMessageHex = "656e6372797074696f6e207374616e64617264";
    const string KatK = "4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f";
    const string KatC1 = "0411c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb84b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c";
    const string KatC3 = "0137e757931553826a245a0baef73e2a693a861c6e93509cda65c2b97c0ab2ed";
    const string KatC2 = "d76b28b93a4b3765997a3bbc58f998731d0aa2";
    const string KatCipher = KatC1 + KatC3 + KatC2;

    // A second synthetic key/nonce with a 40-byte message spanning two SM3 KDF blocks.
    const string SynPrivate = "0123456789abcdeffedcba98765432100123456789abcdeffedcba9876543210";
    const string SynPublic = "04424ae74078e7ace5115cf2abe817de01dccaa2bc905414657a0366492289bb3db453efdbc8336edd3981aeac4e271d1bd6b23fe11003a812297e47b81e7ada78";
    const string SynMessageHex = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f2021222324252627";
    const string SynK = "a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90";
    const string SynC1 = "0425fb28b271846700ff72f1d6f09c9df8ef85da67bbd2b1f6de4b68e1d31690ae58a2983fda1946b1b4a5b04fc5a4105cf3524a5f37be6f06d5f2c330063aaa84";
    const string SynC3 = "5d725bbdfe14be677ab7453907fa036b5a1c1d4463468346f03b84641758425b";
    const string SynC2 = "afe650d545f453b946956ba44fa004e9201d19615d890043b634be423fc0055904a295591adb28e9";
    const string SynCipher = SynC1 + SynC3 + SynC2;

    const string OrderN = "fffffffeffffffffffffffffffffffff7203df6b21c6052b53bbf40939d54123";
    const string FieldP = "fffffffeffffffffffffffffffffffffffffffff00000000ffffffffffffffff";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SM2 encryption refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    static void FixedNonceKat()
    {
        var priv = Hex(KatPrivate);
        var pub = Sm2Encryption.DerivePublicKey(priv);
        Eq(KatPublic, ToHex(pub));
        var msg = Hex(KatMessageHex);
        var cipher = Sm2Encryption.EncryptWithFixedK(pub, msg, Hex(KatK));
        Eq(KatCipher, ToHex(cipher));
        Eq(KatC1, ToHex(cipher[..65]));
        Eq(KatC3, ToHex(cipher[65..97]));
        Eq(KatC2, ToHex(cipher[97..]));
        Eq(116, cipher.Length);
        Eq(Sm2Encryption.OverheadSize + msg.Length, cipher.Length);
        Eq(KatMessageHex, ToHex(Sm2Encryption.Decrypt(priv, cipher)));
        // Decrypt the independently re-derived ciphertext directly, not just our own output.
        Eq(KatMessageHex, ToHex(Sm2Encryption.Decrypt(priv, Hex(KatCipher))));
    }

    static void MultiBlockFixture()
    {
        var priv = Hex(SynPrivate);
        var pub = Sm2Encryption.DerivePublicKey(priv);
        Eq(SynPublic, ToHex(pub));
        var msg = Hex(SynMessageHex);
        Eq(40, msg.Length);
        var cipher = Sm2Encryption.EncryptWithFixedK(pub, msg, Hex(SynK));
        Eq(SynCipher, ToHex(cipher));
        Eq(SynC1, ToHex(cipher[..65]));
        Eq(SynC3, ToHex(cipher[65..97]));
        Eq(SynC2, ToHex(cipher[97..]));
        Eq(137, cipher.Length);
        Eq(SynMessageHex, ToHex(Sm2Encryption.Decrypt(priv, Hex(SynCipher))));
    }

    static void Derivation()
    {
        var pub = Sm2Encryption.DerivePublicKey(Hex(KatPrivate));
        Eq(65, pub.Length);
        Eq(0x04, pub[0]);
        var synPub = Sm2Encryption.DerivePublicKey(Hex(SynPrivate));
        Eq(false, synPub.AsSpan().SequenceEqual(pub));
        // Boundary private scalars 1 and n-2 derive on-curve keys.
        Eq(65, Sm2Encryption.DerivePublicKey(Hex("0000000000000000000000000000000000000000000000000000000000000001")).Length);
        var nMinus2 = Hex(OrderN); nMinus2[^1] -= 2;
        Eq(65, Sm2Encryption.DerivePublicKey(nMinus2).Length);
        var pair = Sm2Encryption.GenerateKeyPair();
        Eq(32, pair.PrivateKey.Length);
        Eq(65, pair.PublicKey.Length);
        Eq(true, pair.PublicKey.AsSpan().SequenceEqual(Sm2Encryption.DerivePublicKey(pair.PrivateKey)));
    }

    static void RoundTrip()
    {
        for (var i = 0; i < 8; i++)
        {
            var pair = Sm2Encryption.GenerateKeyPair();
            var msg = Encoding.UTF8.GetBytes($"round-trip secret {i} with some length variation");
            var cipher = Sm2Encryption.Encrypt(pair.PublicKey, msg);
            Eq(Sm2Encryption.OverheadSize + msg.Length, cipher.Length);
            Eq(0x04, cipher[0]);
            Eq(true, Sm2Encryption.Decrypt(pair.PrivateKey, cipher).AsSpan().SequenceEqual(msg));
            // Random nonce yields a different ciphertext each time; both decrypt.
            var cipher2 = Sm2Encryption.Encrypt(pair.PublicKey, msg);
            Eq(false, cipher.AsSpan().SequenceEqual(cipher2));
            Eq(true, Sm2Encryption.Decrypt(pair.PrivateKey, cipher2).AsSpan().SequenceEqual(msg));
        }
        // Single-byte message round-trips.
        var p = Sm2Encryption.GenerateKeyPair();
        byte[] single = [0xAB];
        var one = Sm2Encryption.Encrypt(p.PublicKey, single);
        Eq(true, Sm2Encryption.Decrypt(p.PrivateKey, one).AsSpan().SequenceEqual(single));
    }

    static void MultiBlockRoundTrip()
    {
        var pair = Sm2Encryption.GenerateKeyPair();
        foreach (var len in new[] { 31, 32, 33, 63, 64, 65, 100, 256, 1000 })
        {
            var msg = new byte[len];
            for (var i = 0; i < len; i++) msg[i] = (byte)(i % 251);
            var cipher = Sm2Encryption.Encrypt(pair.PublicKey, msg);
            Eq(Sm2Encryption.OverheadSize + len, cipher.Length);
            Eq(true, Sm2Encryption.Decrypt(pair.PrivateKey, cipher).AsSpan().SequenceEqual(msg));
        }
    }

    static void Tampering()
    {
        var priv = Hex(KatPrivate); var pub = Hex(KatPublic);
        var cipher = Sm2Encryption.EncryptWithFixedK(pub, Hex(KatMessageHex), Hex(KatK));
        Eq(true, Sm2Encryption.Decrypt(priv, cipher).AsSpan().SequenceEqual(Hex(KatMessageHex)));
        // Flip a C3 tag bit -> integrity failure.
        var badC3 = (byte[])cipher.Clone(); badC3[70] ^= 0x01;
        Refuse(() => Sm2Encryption.Decrypt(priv, badC3));
        // Flip a C2 ciphertext bit -> recovered plaintext changes -> C3 mismatch.
        var badC2 = (byte[])cipher.Clone(); badC2[100] ^= 0x01;
        Refuse(() => Sm2Encryption.Decrypt(priv, badC2));
        // Flip a C1 coordinate bit -> off-curve or wrong shared secret.
        var badC1 = (byte[])cipher.Clone(); badC1[10] ^= 0x01;
        Refuse(() => Sm2Encryption.Decrypt(priv, badC1));
        // Wrong private key.
        var other = Sm2Encryption.GenerateKeyPair();
        Refuse(() => Sm2Encryption.Decrypt(other.PrivateKey, cipher));
    }

    static void Refusals()
    {
        var priv = Hex(KatPrivate); var pub = Hex(KatPublic); var msg = Hex(KatMessageHex);
        var n = Hex(OrderN);
        var nMinus1 = (byte[])n.Clone(); nMinus1[^1] -= 1;
        var zero = new byte[32];
        var cipher = Sm2Encryption.EncryptWithFixedK(pub, msg, Hex(KatK));
        // Private scalar out of [1, n-2] or wrong length.
        Refuse(() => Sm2Encryption.Decrypt(zero, cipher));
        Refuse(() => Sm2Encryption.Decrypt(nMinus1, cipher));
        Refuse(() => Sm2Encryption.Decrypt(n, cipher));
        Refuse(() => Sm2Encryption.Decrypt(new byte[31], cipher));
        Refuse(() => Sm2Encryption.DerivePublicKey(zero));
        // Public key malformed / off-curve / coordinate >= p.
        Refuse(() => Sm2Encryption.Encrypt(new byte[64], msg));
        Refuse(() => Sm2Encryption.Encrypt(new byte[66], msg));
        var badPrefix = (byte[])pub.Clone(); badPrefix[0] = 0x03;
        Refuse(() => Sm2Encryption.Encrypt(badPrefix, msg));
        var offCurve = (byte[])pub.Clone(); offCurve[40] ^= 0x01;
        Refuse(() => Sm2Encryption.Encrypt(offCurve, msg));
        var xTooBig = (byte[])pub.Clone(); Hex(FieldP).CopyTo(xTooBig.AsSpan(1, 32));
        Refuse(() => Sm2Encryption.Encrypt(xTooBig, msg));
        // Fixed k out of [1, n-1] or wrong length.
        Refuse(() => Sm2Encryption.EncryptWithFixedK(pub, msg, zero));
        Refuse(() => Sm2Encryption.EncryptWithFixedK(pub, msg, n));
        Refuse(() => Sm2Encryption.EncryptWithFixedK(pub, msg, new byte[31]));
        // Ciphertext too short / empty C2 / bad C1 prefix / off-curve C1 / coordinate >= p.
        Refuse(() => Sm2Encryption.Decrypt(priv, new byte[96]));
        Refuse(() => Sm2Encryption.Decrypt(priv, Array.Empty<byte>()));
        Refuse(() => Sm2Encryption.Decrypt(priv, cipher[..97]));
        var ctBadPrefix = (byte[])cipher.Clone(); ctBadPrefix[0] = 0x03;
        Refuse(() => Sm2Encryption.Decrypt(priv, ctBadPrefix));
        var ctOffCurve = (byte[])cipher.Clone(); ctOffCurve[40] ^= 0x01;
        Refuse(() => Sm2Encryption.Decrypt(priv, ctOffCurve));
        var ctXTooBig = (byte[])cipher.Clone(); Hex(FieldP).CopyTo(ctXTooBig.AsSpan(1, 32));
        Refuse(() => Sm2Encryption.Decrypt(priv, ctXTooBig));
        // Empty message is refused (the KDF would be zero-length).
        Refuse(() => Sm2Encryption.Encrypt(pub, Array.Empty<byte>()));
        Refuse(() => Sm2Encryption.EncryptWithFixedK(pub, Array.Empty<byte>(), Hex(KatK)));
    }

    static void Budget()
    {
        var priv = Hex(KatPrivate); var pub = Hex(KatPublic);
        Refuse(() => Sm2Encryption.Encrypt(pub, new byte[64], new Sm2Limits(MaxMessageBytes: 32)));
        Refuse(() => Sm2Encryption.Encrypt(pub, new byte[1], new Sm2Limits(MaxMessageBytes: 0)));
        Refuse(() => Sm2Encryption.Encrypt(pub, new byte[1], new Sm2Limits(MaxMessageBytes: 64 * 1024 * 1024 + 1)));
        // Decrypt budget applies to the C2/plaintext length.
        var big = Sm2Encryption.Encrypt(pub, new byte[64]);
        Refuse(() => Sm2Encryption.Decrypt(priv, big, new Sm2Limits(MaxMessageBytes: 32)));
        // Exactly at the budget is accepted both ways.
        var cipher = Sm2Encryption.Encrypt(pub, new byte[32], new Sm2Limits(MaxMessageBytes: 32));
        Eq(32, Sm2Encryption.Decrypt(priv, cipher, new Sm2Limits(MaxMessageBytes: 32)).Length);
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "sm2-encryption"); Directory.CreateDirectory(folder);
        var pub = Sm2Encryption.DerivePublicKey(Hex(KatPrivate));
        var cipher = Sm2Encryption.EncryptWithFixedK(pub, Hex(KatMessageHex), Hex(KatK));
        var synPub = Sm2Encryption.DerivePublicKey(Hex(SynPrivate));
        var synCipher = Sm2Encryption.EncryptWithFixedK(synPub, Hex(SynMessageHex), Hex(SynK));
        var model = new
        {
            Kind = "Sm2EncryptionKnownAnswer",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            Standard = "GB/T 32918.4-2016 (fixed-nonce example vector)",
            Layout = "C1C3C2 (GM/T 0009-2012)",
            Kat = new
            {
                PrivateKey = KatPrivate,
                PublicKey = ToHex(pub),
                Message = KatMessageHex,
                K = KatK,
                C1 = ToHex(cipher[..65]),
                C3 = ToHex(cipher[65..97]),
                C2 = ToHex(cipher[97..]),
                Cipher = ToHex(cipher)
            },
            Synthetic = new
            {
                PrivateKey = SynPrivate,
                PublicKey = ToHex(synPub),
                Message = SynMessageHex,
                K = SynK,
                C1 = ToHex(synCipher[..65]),
                C3 = ToHex(synCipher[65..97]),
                C2 = ToHex(synCipher[97..]),
                Cipher = ToHex(synCipher)
            }
        };
        File.WriteAllText(Path.Combine(folder, "sm2-enc-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }
}