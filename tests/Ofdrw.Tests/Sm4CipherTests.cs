using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm4CipherTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SM4 GB/T 32907 single-block known answer", SingleBlockKat),
        ("SM4 GB/T 32907 million-iteration known answer", IteratedKat),
        ("SM4 CBC PKCS7 round-trips arbitrary lengths", CbcRoundTrip),
        ("SM4 CBC chaining and IV sensitivity", CbcChaining),
        ("SM4 PKCS7 padding boundaries and invalid padding refuse", Padding),
        ("SM4 key IV block length and budget refusals", Refusals),
        ("SM4 samples and reports are deterministic", Samples)
    ];

    // Public GB/T 32907-2016 Appendix A example vectors; the example key is a standard
    // published constant, not a real secret. No real key, document or signature is used.
    const string KatKey = "0123456789ABCDEFFEDCBA9876543210";
    const string KatPlain = "0123456789ABCDEFFEDCBA9876543210";
    const string KatCipher = "681EDF34D206965E86B3E94F536E4246";
    const string KatIterated = "595298C7C6FD271F0402F804C33D3F66";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SM4 refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data);

    static void SingleBlockKat()
    {
        var key = Hex(KatKey); var plain = Hex(KatPlain); var expected = Hex(KatCipher);
        var cipher = new byte[16];
        Sm4BlockCipher.EncryptBlock(key, plain, cipher);
        Eq(KatCipher, ToHex(cipher));
        var back = new byte[16];
        Sm4BlockCipher.DecryptBlock(key, cipher, back);
        Eq(KatPlain, ToHex(back));
        // In-place transform must read all input before writing output.
        var inplace = (byte[])plain.Clone();
        Sm4BlockCipher.EncryptBlock(key, inplace, inplace);
        Eq(KatCipher, ToHex(inplace));
    }

    static void IteratedKat()
    {
        var key = Hex(KatKey);
        Span<byte> current = stackalloc byte[16]; Hex(KatPlain).CopyTo(current);
        Span<byte> next = stackalloc byte[16];
        for (var i = 0; i < 1_000_000; i++) { Sm4BlockCipher.EncryptBlock(key, current, next); next.CopyTo(current); }
        Eq(KatIterated, ToHex(current.ToArray()));
    }

    static void CbcRoundTrip()
    {
        var key = Hex("000102030405060708090A0B0C0D0E0F");
        var iv = Hex("F0E1D2C3B4A5968778695A4B3C2D1E0F");
        foreach (var length in new[] { 0, 1, 15, 16, 17, 31, 32, 33, 255, 256, 1000 })
        {
            var plain = new byte[length];
            for (var i = 0; i < length; i++) plain[i] = (byte)(i * 7 + 3);
            var cipher = Sm4BlockCipher.EncryptCbc(key, iv, plain);
            Eq(length + (16 - length % 16), cipher.Length);
            Eq(true, cipher.Length % 16 == 0);
            var back = Sm4BlockCipher.DecryptCbc(key, iv, cipher);
            Eq(true, back.AsSpan().SequenceEqual(plain));
        }
    }

    static void CbcChaining()
    {
        var key = Hex("000102030405060708090A0B0C0D0E0F");
        var iv1 = Hex("00000000000000000000000000000000");
        var iv2 = Hex("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF");
        var plain = new byte[48];
        for (var i = 0; i < plain.Length; i++) plain[i] = (byte)i;
        var c1 = Sm4BlockCipher.EncryptCbc(key, iv1, plain);
        var c2 = Sm4BlockCipher.EncryptCbc(key, iv2, plain);
        // A different IV changes the first block and propagates through CBC chaining.
        Eq(false, c1.AsSpan(0, 16).SequenceEqual(c2.AsSpan(0, 16)));
        Eq(false, c1.AsSpan(16, 16).SequenceEqual(c2.AsSpan(16, 16)));
        // Deterministic for identical key/IV/plaintext.
        Eq(true, c1.AsSpan().SequenceEqual(Sm4BlockCipher.EncryptCbc(key, iv1, plain)));
        // Empty plaintext yields exactly one full padding block of 0x10.
        var empty = Sm4BlockCipher.EncryptCbc(key, iv1, []);
        Eq(16, empty.Length);
        Eq(0, Sm4BlockCipher.DecryptCbc(key, iv1, empty).Length);
    }

    static void Padding()
    {
        var key = Hex("000102030405060708090A0B0C0D0E0F");
        var iv = Hex("00000000000000000000000000000000");
        // A 16-byte plaintext appends a whole 16-byte padding block.
        var full = Sm4BlockCipher.EncryptCbc(key, iv, new byte[16]);
        Eq(32, full.Length);
        Eq(true, Sm4BlockCipher.DecryptCbc(key, iv, full).AsSpan().SequenceEqual(new byte[16]));
        // Tampered padding must be refused.
        var bad = (byte[])full.Clone(); bad[^1] ^= 0xFF;
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, iv, bad));
        var zeroPad = (byte[])full.Clone(); zeroPad[^1] = 0;
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, iv, zeroPad));
        var bigPad = (byte[])full.Clone(); bigPad[^1] = 17;
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, iv, bigPad));
        // Non-multiple-of-16 and empty ciphertext refuse.
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, iv, new byte[15]));
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, iv, []));
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, iv, new byte[17]));
    }

    static void Refusals()
    {
        var key = Hex(KatKey); var iv = new byte[16]; var block = new byte[16]; var output = new byte[16];
        Refuse(() => Sm4BlockCipher.EncryptBlock(new byte[15], block, output));
        Refuse(() => Sm4BlockCipher.EncryptBlock(new byte[17], block, output));
        Refuse(() => Sm4BlockCipher.EncryptBlock([], block, output));
        Refuse(() => Sm4BlockCipher.EncryptBlock(key, new byte[15], output));
        Refuse(() => Sm4BlockCipher.EncryptBlock(key, block, new byte[15]));
        Refuse(() => Sm4BlockCipher.DecryptBlock(key, new byte[17], output));
        Refuse(() => Sm4BlockCipher.EncryptCbc(new byte[15], iv, block));
        Refuse(() => Sm4BlockCipher.EncryptCbc(key, new byte[15], block));
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, new byte[17], new byte[16]));
        Refuse(() => Sm4BlockCipher.EncryptCbc(key, iv, new byte[64], new Sm4Limits(MaxInputBytes: 32)));
        Refuse(() => Sm4BlockCipher.DecryptCbc(key, iv, new byte[64], new Sm4Limits(MaxInputBytes: 32)));
        Refuse(() => Sm4BlockCipher.EncryptCbc(key, iv, block, new Sm4Limits(MaxInputBytes: 0)));
        Refuse(() => Sm4BlockCipher.EncryptCbc(key, iv, block, new Sm4Limits(MaxInputBytes: 64 * 1024 * 1024 + 1)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "sm4-cipher"); Directory.CreateDirectory(folder);
        var key = Hex(KatKey); var plain = Hex(KatPlain);
        var cipher = new byte[16]; Sm4BlockCipher.EncryptBlock(key, plain, cipher);
        Span<byte> current = stackalloc byte[16]; plain.CopyTo(current);
        Span<byte> next = stackalloc byte[16];
        for (var i = 0; i < 1_000_000; i++) { Sm4BlockCipher.EncryptBlock(key, current, next); next.CopyTo(current); }
        var cbcKey = Hex("000102030405060708090A0B0C0D0E0F");
        var cbcIv = Hex("F0E1D2C3B4A5968778695A4B3C2D1E0F");
        var cbcPlain = Hex("000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E");
        var cbcCipher = Sm4BlockCipher.EncryptCbc(cbcKey, cbcIv, cbcPlain);
        var model = new
        {
            Kind = "Sm4KnownAnswer",
            Algorithm = "SM4",
            Standard = "GB/T 32907-2016",
            Key = KatKey.ToLowerInvariant(),
            Plaintext = KatPlain.ToLowerInvariant(),
            Ciphertext = ToHex(cipher).ToLowerInvariant(),
            Iterations = 1_000_000,
            IteratedCiphertext = ToHex(current.ToArray()).ToLowerInvariant(),
            Cbc = new
            {
                Mode = "CBC",
                Padding = "PKCS7",
                Key = ToHex(cbcKey).ToLowerInvariant(),
                Iv = ToHex(cbcIv).ToLowerInvariant(),
                Plaintext = ToHex(cbcPlain).ToLowerInvariant(),
                Ciphertext = ToHex(cbcCipher).ToLowerInvariant()
            }
        };
        File.WriteAllText(Path.Combine(folder, "sm4-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }
}