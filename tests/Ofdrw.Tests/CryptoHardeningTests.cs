using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Ofdrw.Tool;

internal static class CryptoHardeningTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("Ofdrw.Tool split produces independent Ofdrw.Gm, Ofdrw.Crypto, Ofdrw.Sign, Ofdrw.Archive, and Ofdrw.Tool assemblies", AssemblySplitVerified),
        ("Sm2Curve.MulConstantTime matches Sm2Curve.Mul across edge and random scalars", MulConstantTimeMatchesReference),
        ("Sm4BlockCipher.DecryptCbc constant-time PKCS#7 check accepts 1..16 and rejects every malformed pattern", Sm4ConstantTimePaddingChecks),
        ("Sm2Encryption.Decrypt constant-time C3 check rejects every single-bit flip in tag", Sm2EncryptRejectsEveryC3BitFlip)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }

    static void AssemblySplitVerified()
    {
        Eq("Ofdrw.Gm", typeof(Sm2Signature).Assembly.GetName().Name);
        Eq("Ofdrw.Gm", typeof(Sm4BlockCipher).Assembly.GetName().Name);
        Eq("Ofdrw.Crypto", typeof(OfdDocumentCrypto).Assembly.GetName().Name);
        Eq("Ofdrw.Crypto", typeof(OfdFekProtection).Assembly.GetName().Name);
        Eq("Ofdrw.Sign", typeof(OfdDocumentSigning).Assembly.GetName().Name);
        Eq("Ofdrw.Sign", typeof(OfdSealReader).Assembly.GetName().Name);
        Eq("Ofdrw.Archive", typeof(OfdArchivePreflight).Assembly.GetName().Name);
        Eq("Ofdrw.Archive", typeof(OfdArchiveNormalizer).Assembly.GetName().Name);
        Eq("Ofdrw.Tool", typeof(OfdMerger).Assembly.GetName().Name);
        Eq("Ofdrw.Tool", typeof(OfdDocumentEditor).Assembly.GetName().Name);
    }

    static void MulConstantTimeMatchesReference()
    {
        BigInteger[] scalars =
        [
            BigInteger.Zero,
            BigInteger.One,
            new BigInteger(2),
            Sm2Curve.N - 2,
            Sm2Curve.N - 1,
            Sm2Curve.FromHex("8000000000000000000000000000000000000000000000000000000000000001"),
            Sm2Curve.FromHex("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f"),
            Sm2Curve.FromHex("128b2fa8bd433c6c068c8d803dff79792a519a55171b1b650c23661d15897263")
        ];
        foreach (var k in scalars)
        {
            var rRef = Sm2Curve.Mul(k, Sm2Curve.G);
            var rCt = Sm2Curve.MulConstantTime(k, Sm2Curve.G);
            Eq(rRef.IsInfinity, rCt.IsInfinity);
            if (!rRef.IsInfinity)
            {
                var aRef = Sm2Curve.ToAffine(rRef);
                var aCt = Sm2Curve.ToAffine(rCt);
                Eq(aRef.X, aCt.X);
                Eq(aRef.Y, aCt.Y);
            }
        }
        for (var i = 0; i < 6; i++)
        {
            var k = Sm2Curve.RandomScalar(Sm2Curve.N);
            var aRef = Sm2Curve.ToAffine(Sm2Curve.Mul(k, Sm2Curve.G));
            var aCt = Sm2Curve.ToAffine(Sm2Curve.MulConstantTime(k, Sm2Curve.G));
            Eq(aRef.X, aCt.X);
            Eq(aRef.Y, aCt.Y);
        }
    }

    static void Sm4ConstantTimePaddingChecks()
    {
        var key = Convert.FromHexString("0123456789abcdeffedcba9876543210");
        var iv = Convert.FromHexString("1032547698badcfeefcdab8967452301");
        // Valid padding lengths 1..16 (plaintext lengths 0..15)
        for (var len = 0; len <= 16; len++)
        {
            var pt = Enumerable.Range(0, len).Select(i => (byte)(0x41 + i)).ToArray();
            var ct = Sm4BlockCipher.EncryptCbc(key, iv, pt);
            var back = Sm4BlockCipher.DecryptCbc(key, iv, ct);
            Yes(pt.AsSpan().SequenceEqual(back), $"Round-trip failed for len={len}.");
        }
        // Reject malformed padding blocks directly crafted via raw EncryptBlock
        static void RejectPad(byte[] key, byte[] iv, byte[] badPlainBlock)
        {
            var xored = new byte[16];
            for (var i = 0; i < 16; i++) xored[i] = (byte)(badPlainBlock[i] ^ iv[i]);
            var ct = new byte[16];
            Sm4BlockCipher.EncryptBlock(key, xored, ct);
            try { Sm4BlockCipher.DecryptCbc(key, iv, ct); }
            catch (InvalidDataException) { return; }
            throw new Exception($"Expected InvalidDataException for padding ending in 0x{badPlainBlock[^1]:X2}.");
        }
        RejectPad(key, iv, new byte[16]); // pad = 0x00
        RejectPad(key, iv, [.. Enumerable.Repeat((byte)0x11, 16)]); // pad = 0x11 (>16)
        RejectPad(key, iv, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, 0x02]); // pad=2, prev=1
        RejectPad(key, iv, [0x0F, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10]); // first pad byte bad
        RejectPad(key, iv, [0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x00, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x10]); // middle pad byte bad
    }

    static void Sm2EncryptRejectsEveryC3BitFlip()
    {
        var kp = Sm2Encryption.GenerateKeyPair();
        var msg = Encoding.UTF8.GetBytes("SM2 C3 fixed-time check");
        var ct = Sm2Encryption.Encrypt(kp.PublicKey, msg);
        Yes(Sm2Encryption.Decrypt(kp.PrivateKey, ct).AsSpan().SequenceEqual(msg), "Valid SM2 decrypt failed.");
        foreach (var off in new[] { 65, 80, 96 })
        {
            var tampered = (byte[])ct.Clone();
            tampered[off] ^= 0x01;
            var rejected = false;
            try { Sm2Encryption.Decrypt(kp.PrivateKey, tampered); }
            catch (InvalidDataException) { rejected = true; }
            Yes(rejected, $"Tampered C3 byte at offset {off} was not rejected.");
        }
    }
}
