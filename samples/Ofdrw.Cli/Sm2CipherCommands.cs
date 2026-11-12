using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm2CipherCommands
{
    const string Scope = "SM2Cipher ASN.1 structure wrapper (GB/T 35276-2017 7.2) converting to/from GM/T 0009-2012 raw C1C3C2; structure parse/build only, no encryption, decryption, on-curve or C3 verification (NOT_VERIFIED); not the OFD document encryption container or key exchange.";

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-sm2-cipher" && args.Length == 2) return Inspect(args[1]);
        if (args[0] == "sm2-cipher-wrap" && args.Length == 2) return Wrap(args[1]);
        if (args[0] == "sm2-cipher-unwrap" && args.Length == 2) return Unwrap(args[1]);
        throw new ArgumentException("inspect-sm2-cipher <file.der> | sm2-cipher-wrap <c1c3c2Hex> | sm2-cipher-unwrap <derHex>");
    }

    private static int Inspect(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length > 1024 * 1024) throw new InvalidDataException("SM2Cipher input exceeds 1MiB.");
        var der = new byte[input.Length];
        input.ReadExactly(der);
        var cipher = Sm2CipherStructure.Parse(der);
        var raw = Sm2CipherStructure.ToC1C3C2(cipher);
        var report = new
        {
            Kind = "Sm2CipherStructure",
            Standard = "GB/T 35276-2017 7.2 (SM2Cipher ASN.1)",
            Layout = "SEQUENCE { XCoordinate INTEGER, YCoordinate INTEGER, HASH OCTET STRING(32), CipherText OCTET STRING }",
            DerBytes = der.Length,
            DerSha256 = Sha(der),
            Structure = StructureReport(cipher),
            C1C3C2 = Hex(raw),
            C1C3C2Bytes = raw.Length,
            CryptographicStatus = "NOT_VERIFIED",
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int Wrap(string c1c3c2Hex)
    {
        var raw = ParseHex(c1c3c2Hex, 196, 16578, "SM2 C1C3C2 must be 98..8289 bytes (0x04||x1||y1||C3||non-empty C2).");
        var cipher = Sm2CipherStructure.FromC1C3C2(raw);
        var der = Sm2CipherStructure.ToDer(cipher);
        var roundTrip = Sm2CipherStructure.ToC1C3C2(Sm2CipherStructure.Parse(der));
        var report = new
        {
            Kind = "Sm2CipherWrap",
            InputLayout = "C1C3C2 (GM/T 0009-2012)",
            OutputLayout = "SM2Cipher DER (GB/T 35276-2017 7.2)",
            C1C3C2 = Hex(raw),
            C1C3C2Bytes = raw.Length,
            Der = Hex(der),
            DerBytes = der.Length,
            DerSha256 = Sha(der),
            Structure = StructureReport(cipher),
            RoundTripMatches = roundTrip.AsSpan().SequenceEqual(raw),
            CryptographicStatus = "NOT_VERIFIED",
            Scope
        };
        Emit(report);
        return report.RoundTripMatches ? 0 : 1;
    }

    private static int Unwrap(string derHex)
    {
        var der = ParseHex(derHex, 2, 16700, "SM2Cipher DER must be 1..8350 bytes.");
        var cipher = Sm2CipherStructure.Parse(der);
        var raw = Sm2CipherStructure.ToC1C3C2(cipher);
        var roundTrip = Sm2CipherStructure.ToDer(Sm2CipherStructure.FromC1C3C2(raw));
        var report = new
        {
            Kind = "Sm2CipherUnwrap",
            InputLayout = "SM2Cipher DER (GB/T 35276-2017 7.2)",
            OutputLayout = "C1C3C2 (GM/T 0009-2012)",
            Der = Hex(der),
            DerBytes = der.Length,
            C1C3C2 = Hex(raw),
            C1C3C2Bytes = raw.Length,
            Structure = StructureReport(cipher),
            RoundTripMatches = roundTrip.AsSpan().SequenceEqual(der),
            CryptographicStatus = "NOT_VERIFIED",
            Scope
        };
        Emit(report);
        return report.RoundTripMatches ? 0 : 1;
    }

    private static object StructureReport(Sm2Cipher cipher) => new
    {
        XCoordinate = Hex(cipher.XCoordinate),
        YCoordinate = Hex(cipher.YCoordinate),
        Hash = Hex(cipher.Hash),
        CipherTextBytes = cipher.CipherText.Length,
        CipherTextSha256 = Sha(cipher.CipherText)
    };

    private static byte[] ParseHex(string hex, int minChars, int maxChars, string message)
    {
        if (hex.Length < minChars || hex.Length > maxChars || hex.Length % 2 != 0) throw new ArgumentException(message);
        return Convert.FromHexString(hex);
    }

    private static void Emit(object report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("SM2Cipher summary exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}