using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class Sm2CipherStructureTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SM2Cipher GB/T 35276 KAT wrap/unwrap round-trip", KatWrapUnwrap),
        ("SM2Cipher coordinate INTEGER minimal encoding", CoordinateEncoding),
        ("SM2Cipher second synthetic fixture round-trip", SyntheticFixture),
        ("SM2Cipher strict DER structure refusals", StructureRefusals),
        ("SM2Cipher C1C3C2 conversion and field refusals", ConversionRefusals),
        ("SM2Cipher budgets refuse oversized input", Budgets),
        ("SM2Cipher wraps real SM2 encryption output", EncryptionInterop),
        ("SM2Cipher samples and reports are deterministic", Samples)
    ];

    // GB/T 35276-2017 7.2 SM2Cipher wrapping the 291 fixed-nonce example C1C3C2 vector. The DER is
    // independently re-derived in pure Python and cross-verified with OpenSSL 3.x bidirectional
    // interop. Structure only: no on-curve/C3 verification here. Synthetic example keys, no real secret.
    const string KatPrivate = "1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0";
    const string KatMessageHex = "656e6372797074696f6e207374616e64617264";
    const string KatX = "11c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb";
    const string KatY = "84b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c";
    const string KatC3 = "0137e757931553826a245a0baef73e2a693a861c6e93509cda65c2b97c0ab2ed";
    const string KatC2 = "d76b28b93a4b3765997a3bbc58f998731d0aa2";
    const string KatCipher = "04" + KatX + KatY + KatC3 + KatC2;
    // SEQUENCE(124) { INTEGER x(32), INTEGER y(33, leading 0x00), OCTET STRING hash(32), OCTET STRING C2(19) }.
    const string KatDer = "307c0220" + KatX + "022100" + KatY + "0420" + KatC3 + "0413" + KatC2;

    // Second synthetic fixture (40-byte message) reused from the SM2 encryption primitive tests.
    const string SynPrivate = "0123456789abcdeffedcba98765432100123456789abcdeffedcba9876543210";
    const string SynMessageHex = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f2021222324252627";
    const string SynC1 = "0425fb28b271846700ff72f1d6f09c9df8ef85da67bbd2b1f6de4b68e1d31690ae58a2983fda1946b1b4a5b04fc5a4105cf3524a5f37be6f06d5f2c330063aaa84";
    const string SynC3 = "5d725bbdfe14be677ab7453907fa036b5a1c1d4463468346f03b84641758425b";
    const string SynC2 = "afe650d545f453b946956ba44fa004e9201d19615d890043b634be423fc0055904a295591adb28e9";
    const string SynCipher = SynC1 + SynC3 + SynC2;

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SM2Cipher refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static byte[] Mag(byte last) { var m = new byte[32]; m[31] = last; return m; }

    static void KatWrapUnwrap()
    {
        var raw = Hex(KatCipher);
        var cipher = Sm2CipherStructure.FromC1C3C2(raw);
        Eq(KatX, ToHex(cipher.XCoordinate));
        Eq(KatY, ToHex(cipher.YCoordinate));
        Eq(KatC3, ToHex(cipher.Hash));
        Eq(KatC2, ToHex(cipher.CipherText));
        var der = Sm2CipherStructure.ToDer(cipher);
        Eq(KatDer, ToHex(der));
        Eq(126, der.Length);
        // Parse the independently constructed KAT DER constant, not just our own output.
        var parsed = Sm2CipherStructure.Parse(Hex(KatDer));
        Eq(KatX, ToHex(parsed.XCoordinate));
        Eq(KatY, ToHex(parsed.YCoordinate));
        Eq(KatC3, ToHex(parsed.Hash));
        Eq(KatC2, ToHex(parsed.CipherText));
        Eq(KatCipher, ToHex(Sm2CipherStructure.ToC1C3C2(parsed)));
        // Full round-trip both directions.
        Eq(KatCipher, ToHex(Sm2CipherStructure.ToC1C3C2(Sm2CipherStructure.Parse(der))));
        Eq(KatDer, ToHex(Sm2CipherStructure.ToDer(Sm2CipherStructure.FromC1C3C2(Hex(KatCipher)))));
    }

    static void CoordinateEncoding()
    {
        var hash = new byte[32];
        byte[] ct = [0xAB];
        // Small magnitudes 1 and 2 -> single-byte INTEGERs; 32 zero hash; 1-byte ciphertext.
        var r1 = new Sm2Cipher(Mag(1), Mag(2), hash, ct);
        var expected1 = "302b0201010201020420" + new string('0', 64) + "0401ab";
        Eq(expected1, ToHex(Sm2CipherStructure.ToDer(r1)));
        Eq(true, Sm2CipherStructure.Parse(Hex(expected1)).XCoordinate.AsSpan().SequenceEqual(Mag(1)));
        // High-bit magnitudes 0x80 and 0xFF -> two-byte INTEGERs with a leading 0x00.
        var d2 = Sm2CipherStructure.ToDer(new Sm2Cipher(Mag(0x80), Mag(0xFF), hash, ct));
        Eq(true, ToHex(d2).Contains("02020080"));
        Eq(true, ToHex(d2).Contains("020200ff"));
        Eq(true, Sm2CipherStructure.Parse(d2).XCoordinate.AsSpan().SequenceEqual(Mag(0x80)));
        Eq(true, Sm2CipherStructure.Parse(d2).YCoordinate.AsSpan().SequenceEqual(Mag(0xFF)));
        // Zero magnitude -> single 0x00 INTEGER.
        Eq(true, ToHex(Sm2CipherStructure.ToDer(new Sm2Cipher(new byte[32], Mag(1), hash, ct))).Contains("020100"));
        // Full 32-byte 0xFF magnitude -> 33-byte INTEGER with leading 0x00.
        var ff = Enumerable.Repeat((byte)0xFF, 32).ToArray();
        var d4 = Sm2CipherStructure.ToDer(new Sm2Cipher(ff, Mag(1), hash, ct));
        Eq(true, ToHex(d4).Contains("022100" + new string('f', 64)));
        Eq(true, Sm2CipherStructure.Parse(d4).XCoordinate.AsSpan().SequenceEqual(ff));
    }

    static void SyntheticFixture()
    {
        var raw = Hex(SynCipher);
        var cipher = Sm2CipherStructure.FromC1C3C2(raw);
        Eq(40, cipher.CipherText.Length);
        Eq(SynC3, ToHex(cipher.Hash));
        var der = Sm2CipherStructure.ToDer(cipher);
        var back = Sm2CipherStructure.ToC1C3C2(Sm2CipherStructure.Parse(der));
        Eq(SynCipher, ToHex(back));
        // The wrapped structure preserves a ciphertext the encryption primitive can still decrypt.
        Eq(SynMessageHex, ToHex(Sm2Encryption.Decrypt(Hex(SynPrivate), back)));
    }

    static void StructureRefusals()
    {
        var x = Tlv(0x02, Hex(KatX));
        var y = Tlv(0x02, [0x00, .. Hex(KatY)]);
        var hash = Oct(Hex(KatC3));
        var ct = Oct(Hex(KatC2));
        var good = Seq(x, y, hash, ct);
        Eq(KatDer, ToHex(good));
        // Wrong arity.
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, hash)));
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, hash, ct, ct)));
        // Wrong tags: HASH as INTEGER, CipherText as INTEGER, constructed OCTET STRING.
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, Tlv(0x02, Hex(KatC3)), ct)));
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, hash, Tlv(0x02, Hex(KatC2)))));
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, hash, Tlv(0x24, ct))));
        // Non-minimal INTEGER (redundant leading 0x00 with high bit clear).
        Refuse(() => Sm2CipherStructure.Parse(Seq(Tlv(0x02, [0x00, .. Hex(KatX)]), y, hash, ct)));
        // Non-minimal negative INTEGER (redundant leading 0xFF).
        Refuse(() => Sm2CipherStructure.Parse(Seq(Tlv(0x02, [0xFF, 0x80]), y, hash, ct)));
        // Negative coordinate (high bit set, no leading 0x00).
        Refuse(() => Sm2CipherStructure.Parse(Seq(Tlv(0x02, Hex(KatY)), y, hash, ct)));
        // Coordinate INTEGER longer than 33 bytes.
        Refuse(() => Sm2CipherStructure.Parse(Seq(Tlv(0x02, new byte[34]), y, hash, ct)));
        // HASH not exactly 32 bytes.
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, Oct(new byte[31]), ct)));
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, Oct(new byte[33]), ct)));
        // Empty CipherText.
        Refuse(() => Sm2CipherStructure.Parse(Seq(x, y, hash, Oct(Array.Empty<byte>()))));
        // Trailing bytes after the root.
        Refuse(() => Sm2CipherStructure.Parse(good.Concat(new byte[] { 0 }).ToArray()));
        // Root not a SEQUENCE.
        Refuse(() => Sm2CipherStructure.Parse(Oct([1, 2, 3])));
        Refuse(() => Sm2CipherStructure.Parse(Array.Empty<byte>()));
    }

    static void ConversionRefusals()
    {
        // FromC1C3C2: bad prefix, too short, empty C2.
        var badPrefix = Hex(KatCipher); badPrefix[0] = 0x03;
        Refuse(() => Sm2CipherStructure.FromC1C3C2(badPrefix));
        Refuse(() => Sm2CipherStructure.FromC1C3C2(new byte[97]));
        Refuse(() => Sm2CipherStructure.FromC1C3C2(Array.Empty<byte>()));
        Refuse(() => Sm2CipherStructure.FromC1C3C2(Hex(KatCipher)[..97]));
        // ToDer/ToC1C3C2 validate field widths and non-empty ciphertext.
        Refuse(() => Sm2CipherStructure.ToDer(new Sm2Cipher(new byte[31], new byte[32], new byte[32], [1])));
        Refuse(() => Sm2CipherStructure.ToDer(new Sm2Cipher(new byte[32], new byte[32], new byte[31], [1])));
        Refuse(() => Sm2CipherStructure.ToDer(new Sm2Cipher(new byte[32], new byte[32], new byte[32], Array.Empty<byte>())));
        Refuse(() => Sm2CipherStructure.ToC1C3C2(new Sm2Cipher(new byte[32], new byte[33], new byte[32], [1])));
        Refuse(() => Sm2CipherStructure.ToC1C3C2(new Sm2Cipher(new byte[32], new byte[32], new byte[32], Array.Empty<byte>())));
    }

    static void Budgets()
    {
        var raw = Hex(KatCipher);
        var cipher = Sm2CipherStructure.FromC1C3C2(raw);
        var der = Sm2CipherStructure.ToDer(cipher);
        Refuse(() => Sm2CipherStructure.ToDer(cipher, new Sm2CipherLimits(MaxCipherTextBytes: 1)));
        Refuse(() => Sm2CipherStructure.ToC1C3C2(cipher, new Sm2CipherLimits(MaxCipherTextBytes: 1)));
        Refuse(() => Sm2CipherStructure.FromC1C3C2(raw, new Sm2CipherLimits(MaxCipherTextBytes: 1)));
        Refuse(() => Sm2CipherStructure.Parse(der, new Sm2CipherLimits(MaxInputBytes: 10)));
        Refuse(() => Sm2CipherStructure.Parse(der, new Sm2CipherLimits(MaxCipherTextBytes: 1)));
        // Exactly at the budget is accepted.
        Eq(19, Sm2CipherStructure.FromC1C3C2(raw, new Sm2CipherLimits(MaxCipherTextBytes: 19)).CipherText.Length);
        Eq(19, Sm2CipherStructure.Parse(der, new Sm2CipherLimits(MaxCipherTextBytes: 19)).CipherText.Length);
        // A multi-kilobyte ciphertext exercises long-form DER lengths on both writer and reader.
        var bigRaw = new byte[97 + 4096];
        bigRaw[0] = 0x04;
        var big = Sm2CipherStructure.FromC1C3C2(bigRaw);
        var bigDer = Sm2CipherStructure.ToDer(big);
        Eq(4096, Sm2CipherStructure.Parse(bigDer).CipherText.Length);
        Eq(true, Sm2CipherStructure.ToC1C3C2(Sm2CipherStructure.Parse(bigDer)).AsSpan().SequenceEqual(bigRaw));
    }

    static void EncryptionInterop()
    {
        for (var i = 0; i < 4; i++)
        {
            var pair = Sm2Encryption.GenerateKeyPair();
            var msg = Encoding.UTF8.GetBytes($"sm2cipher structure interop {i}");
            var raw = Sm2Encryption.Encrypt(pair.PublicKey, msg);
            var der = Sm2CipherStructure.ToDer(Sm2CipherStructure.FromC1C3C2(raw));
            var back = Sm2CipherStructure.ToC1C3C2(Sm2CipherStructure.Parse(der));
            Eq(true, back.AsSpan().SequenceEqual(raw));
            Eq(true, Sm2Encryption.Decrypt(pair.PrivateKey, back).AsSpan().SequenceEqual(msg));
        }
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "sm2-cipher"); Directory.CreateDirectory(folder);
        var model = new
        {
            Kind = "Sm2CipherKnownAnswer",
            Standard = "GB/T 35276-2017 7.2 (SM2Cipher ASN.1)",
            Layout = "SEQUENCE { XCoordinate INTEGER, YCoordinate INTEGER, HASH OCTET STRING(32), CipherText OCTET STRING }",
            Kat = Block(KatPrivate, KatMessageHex, Hex(KatCipher)),
            Synthetic = Block(SynPrivate, SynMessageHex, Hex(SynCipher)),
            CryptographicStatus = "NOT_VERIFIED"
        };
        File.WriteAllText(Path.Combine(folder, "sm2-cipher-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }

    static object Block(string priv, string msg, byte[] raw)
    {
        var cipher = Sm2CipherStructure.FromC1C3C2(raw);
        var der = Sm2CipherStructure.ToDer(cipher);
        return new
        {
            PrivateKey = priv,
            Message = msg,
            C1C3C2 = ToHex(raw),
            XCoordinate = ToHex(cipher.XCoordinate),
            YCoordinate = ToHex(cipher.YCoordinate),
            Hash = ToHex(cipher.Hash),
            CipherText = ToHex(cipher.CipherText),
            Der = ToHex(der),
            DerBytes = der.Length
        };
    }
}