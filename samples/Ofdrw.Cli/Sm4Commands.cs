using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm4Commands
{
    internal static int Run(string[] args)
    {
        if (args.Length == 1 && args[0] == "sm4-kat") return KnownAnswer();
        if (args.Length == 5 && args[0] == "sm4-cipher") return Cipher(args);
        throw new ArgumentException("sm4-kat | sm4-cipher <encrypt|decrypt> <keyHex> <ivHex> <dataHex>");
    }

    private static int KnownAnswer()
    {
        var key = Convert.FromHexString("0123456789ABCDEFFEDCBA9876543210");
        var plain = Convert.FromHexString("0123456789ABCDEFFEDCBA9876543210");
        var cipher = new byte[16];
        Sm4BlockCipher.EncryptBlock(key, plain, cipher);
        var back = new byte[16];
        Sm4BlockCipher.DecryptBlock(key, cipher, back);
        Span<byte> current = stackalloc byte[16]; plain.CopyTo(current);
        Span<byte> next = stackalloc byte[16];
        for (var i = 0; i < 1_000_000; i++) { Sm4BlockCipher.EncryptBlock(key, current, next); next.CopyTo(current); }
        var cipherHex = Convert.ToHexString(cipher);
        var iteratedHex = Convert.ToHexString(current.ToArray());
        var report = new
        {
            Kind = "Sm4KnownAnswer",
            Algorithm = "SM4",
            Standard = "GB/T 32907-2016",
            Key = "0123456789abcdeffedcba9876543210",
            Plaintext = "0123456789abcdeffedcba9876543210",
            Ciphertext = cipherHex.ToLowerInvariant(),
            CiphertextMatches = cipherHex.Equals("681EDF34D206965E86B3E94F536E4246", StringComparison.OrdinalIgnoreCase),
            RoundTripMatches = back.AsSpan().SequenceEqual(plain),
            Iterations = 1_000_000,
            IteratedCiphertext = iteratedHex.ToLowerInvariant(),
            IteratedCiphertextMatches = iteratedHex.Equals("595298C7C6FD271F0402F804C33D3F66", StringComparison.OrdinalIgnoreCase),
            Scope = "Raw SM4 block-cipher known-answer self-test (GB/T 32907 Appendix A); not OFD document encryption and not signature verification.",
            CryptographicStatus = "NOT_VERIFIED"
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return report.CiphertextMatches && report.RoundTripMatches && report.IteratedCiphertextMatches ? 0 : 1;
    }

    private static int Cipher(string[] args)
    {
        var operation = args[1];
        if (operation is not ("encrypt" or "decrypt")) throw new ArgumentException("sm4-cipher operation must be encrypt or decrypt.");
        if (args[2].Length != 32) throw new ArgumentException("SM4 key must be 32 hex characters (16 bytes).");
        if (args[3].Length != 32) throw new ArgumentException("SM4 IV must be 32 hex characters (16 bytes).");
        if (args[4].Length > 8192) throw new InvalidDataException("SM4 cipher data exceeds 4096 bytes.");
        var key = Convert.FromHexString(args[2]);
        var iv = Convert.FromHexString(args[3]);
        var data = Convert.FromHexString(args[4]);
        var output = operation == "encrypt"
            ? Sm4BlockCipher.EncryptCbc(key, iv, data)
            : Sm4BlockCipher.DecryptCbc(key, iv, data);
        var report = new
        {
            Kind = "Sm4Cbc",
            Mode = "CBC",
            Padding = "PKCS7",
            Operation = operation,
            KeyBytes = key.Length,
            KeySha256 = Sha(key),
            Iv = Convert.ToHexString(iv).ToLowerInvariant(),
            InputBytes = data.Length,
            InputSha256 = Sha(data),
            OutputHex = Convert.ToHexString(output).ToLowerInvariant(),
            OutputBytes = output.Length,
            OutputSha256 = Sha(output),
            Scope = "Raw SM4-CBC/PKCS7 primitive with caller-supplied synthetic key/IV; not OFD document encryption.",
            CryptographicStatus = "NOT_VERIFIED"
        };
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("SM4 summary exceeds 4MiB.");
        Console.WriteLine(json);
        return 0;
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}