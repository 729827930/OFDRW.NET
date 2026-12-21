namespace Ofdrw.Tool;

/// <summary>Budgets for the SM2Cipher DER structure reader/writer; every limit refuses explicitly.</summary>
public sealed record Sm2CipherLimits(int MaxInputBytes = 1024 * 1024, int MaxCipherTextBytes = 1024 * 1024);

/// <summary>A parsed GB/T 35276-2017 7.2 SM2Cipher ASN.1 structure. XCoordinate/YCoordinate are
/// 32-byte left-padded unsigned magnitudes; Hash is the 32-byte SM3 tag; CipherText stays opaque.</summary>
public sealed record Sm2Cipher(byte[] XCoordinate, byte[] YCoordinate, byte[] Hash, byte[] CipherText);

/// <summary>Bounded read/build SM2Cipher ASN.1 structure (GB/T 35276-2017 7.2), mirroring upstream
/// gm SM2Cipher.java: SEQUENCE { XCoordinate INTEGER, YCoordinate INTEGER, HASH OCTET STRING SIZE(32),
/// CipherText OCTET STRING }. Converts to/from the GM/T 0009-2012 raw C1C3C2 layout
/// (0x04||x1(32)||y1(32)||C3(32)||C2) that <see cref="Sm2Encryption"/> produces and consumes.
/// This is ONLY the ASN.1 wrapper: it performs no encryption, decryption, KDF, on-curve check or C3
/// tag verification — coordinate field-range/on-curve validation and plaintext recovery are done by
/// <see cref="Sm2Encryption.Decrypt"/>, so a parsed structure is NOT_VERIFIED. Stricter than upstream:
/// definite minimal DER only, exactly four elements, non-negative minimally-encoded coordinates within
/// 32 bytes, a 32-byte HASH, a non-empty bounded CipherText, and no trailing bytes; upstream
/// fromC1C3C2 ignores the prefix byte and validates nothing.</summary>
public static class Sm2CipherStructure
{
    public const int CoordinateSize = 32;
    public const int HashSize = 32;

    /// <summary>Raw C1C3C2 header before C2: 0x04 || x1(32) || y1(32) || C3(32) = 97 bytes.</summary>
    public const int C1C3C2Overhead = 1 + 2 * CoordinateSize + HashSize;

    /// <summary>Parse a DER SM2Cipher into its typed structure. Throws on malformed DER, wrong
    /// arity/tags, non-minimal or negative coordinates, a HASH that is not 32 bytes, an empty or
    /// over-budget CipherText, trailing bytes or input budget violations. No crypto is performed.</summary>
    public static Sm2Cipher Parse(byte[] der, Sm2CipherLimits? limits = null)
    {
        var l = limits ?? new Sm2CipherLimits();
        var root = DerReader.Parse(der, new DerLimits(l.MaxInputBytes, MaxDepth: 4, MaxSequenceElements: 8, MaxNodes: 16));
        if (root.Tag != 0x30 || root.Children is null) throw new InvalidDataException("SM2Cipher must be a DER SEQUENCE.");
        if (root.Children.Length != 4) throw new InvalidDataException("SM2Cipher SEQUENCE must contain exactly XCoordinate/YCoordinate/HASH/CipherText.");
        var x = Coordinate(root.Children[0]);
        var y = Coordinate(root.Children[1]);
        var hash = FixedOctetString(root.Children[2], HashSize, "SM2Cipher HASH must be a 32-byte OCTET STRING.");
        var cipherText = OctetString(root.Children[3], 1, l.MaxCipherTextBytes);
        return new Sm2Cipher(x, y, hash, cipherText);
    }

    /// <summary>Encode a structure back to minimal DER. Throws on malformed field lengths or budget violations.</summary>
    public static byte[] ToDer(Sm2Cipher cipher, Sm2CipherLimits? limits = null)
    {
        Validate(cipher, limits ?? new Sm2CipherLimits());
        return DerWriter.Sequence(
            DerWriter.Integer(cipher.XCoordinate),
            DerWriter.Integer(cipher.YCoordinate),
            DerWriter.OctetString(cipher.Hash),
            DerWriter.OctetString(cipher.CipherText));
    }

    /// <summary>Convert a structure to the raw GM/T 0009-2012 C1C3C2 layout (0x04||x1||y1||C3||C2).</summary>
    public static byte[] ToC1C3C2(Sm2Cipher cipher, Sm2CipherLimits? limits = null)
    {
        Validate(cipher, limits ?? new Sm2CipherLimits());
        var raw = new byte[C1C3C2Overhead + cipher.CipherText.Length];
        raw[0] = 0x04;
        cipher.XCoordinate.CopyTo(raw, 1);
        cipher.YCoordinate.CopyTo(raw, 1 + CoordinateSize);
        cipher.Hash.CopyTo(raw, 1 + 2 * CoordinateSize);
        cipher.CipherText.CopyTo(raw, C1C3C2Overhead);
        return raw;
    }

    /// <summary>Split raw C1C3C2 (0x04||x1(32)||y1(32)||C3(32)||C2) into a structure. Validates the
    /// uncompressed prefix, fixed field widths and a non-empty bounded C2; it does NOT check that C1
    /// is on the curve or that C3 matches — that is <see cref="Sm2Encryption.Decrypt"/>'s job.</summary>
    public static Sm2Cipher FromC1C3C2(byte[] c1c3c2, Sm2CipherLimits? limits = null)
    {
        var l = limits ?? new Sm2CipherLimits();
        if (c1c3c2.Length < C1C3C2Overhead + 1) throw new InvalidDataException("SM2 C1C3C2 must be at least 98 bytes (0x04||x1||y1||C3||non-empty C2).");
        if (c1c3c2[0] != 0x04) throw new InvalidDataException("SM2 C1C3C2 must start with the uncompressed point prefix 0x04.");
        var cipherText = c1c3c2.AsSpan(C1C3C2Overhead);
        if (cipherText.Length > l.MaxCipherTextBytes) throw new InvalidDataException("SM2Cipher CipherText byte limit exceeded.");
        return new Sm2Cipher(
            c1c3c2.AsSpan(1, CoordinateSize).ToArray(),
            c1c3c2.AsSpan(1 + CoordinateSize, CoordinateSize).ToArray(),
            c1c3c2.AsSpan(1 + 2 * CoordinateSize, HashSize).ToArray(),
            cipherText.ToArray());
    }

    private static byte[] Coordinate(DerNode node)
    {
        if (node.Tag != 0x02) throw new InvalidDataException("SM2Cipher coordinate must be a DER INTEGER.");
        var content = node.Content;
        if (content.Length is < 1 or > CoordinateSize + 1) throw new InvalidDataException("SM2Cipher coordinate INTEGER must be 1..33 bytes.");
        if (content.Length > 1 && content[0] == 0 && (content[1] & 0x80) == 0) throw new InvalidDataException("SM2Cipher coordinate INTEGER is not minimally encoded.");
        if (content.Length > 1 && content[0] == 0xFF && (content[1] & 0x80) != 0) throw new InvalidDataException("SM2Cipher coordinate INTEGER is not minimally encoded.");
        if ((content[0] & 0x80) != 0) throw new InvalidDataException("SM2Cipher coordinate must be non-negative.");
        var start = 0;
        while (start < content.Length - 1 && content[start] == 0) start++;
        var magnitude = content[start..];
        var coordinate = new byte[CoordinateSize];
        magnitude.CopyTo(coordinate.AsSpan(CoordinateSize - magnitude.Length));
        return coordinate;
    }

    private static byte[] FixedOctetString(DerNode node, int size, string message)
    {
        if (node.Tag != 0x04) throw new InvalidDataException(message);
        if (node.Content.Length != size) throw new InvalidDataException(message);
        return node.Content.ToArray();
    }

    private static byte[] OctetString(DerNode node, int min, int max)
    {
        if (node.Tag != 0x04) throw new InvalidDataException("SM2Cipher CipherText must be a DER OCTET STRING.");
        if (node.Content.Length < min || node.Content.Length > max) throw new InvalidDataException("SM2Cipher CipherText byte limit exceeded.");
        return node.Content.ToArray();
    }

    private static void Validate(Sm2Cipher cipher, Sm2CipherLimits l)
    {
        if (cipher.XCoordinate.Length != CoordinateSize) throw new ArgumentException("SM2Cipher XCoordinate must be 32 bytes.", nameof(cipher));
        if (cipher.YCoordinate.Length != CoordinateSize) throw new ArgumentException("SM2Cipher YCoordinate must be 32 bytes.", nameof(cipher));
        if (cipher.Hash.Length != HashSize) throw new ArgumentException("SM2Cipher Hash must be 32 bytes.", nameof(cipher));
        if (cipher.CipherText.Length < 1 || cipher.CipherText.Length > l.MaxCipherTextBytes) throw new InvalidDataException("SM2Cipher CipherText byte limit exceeded.");
    }
}