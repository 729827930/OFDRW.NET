using System.Globalization;
using System.Security.Cryptography;

namespace Ofdrw.Packaging;

/// <summary>Actual decompressed bytes checked against the ZIP central-directory length and CRC.
/// SHA256 identifies the bytes read; none of these values authenticate a document or signature.</summary>
public sealed record PackagePartIntegrity(string Location, long Bytes, string Crc32, string Sha256, bool IsDirectory);
public sealed record PackageIntegrityReport(IReadOnlyList<PackagePartIntegrity> Parts, long UncompressedBytes);

public sealed partial class OfdPackage
{
    /// <summary>Read and check every ZIP entry, including unreferenced parts and directory payloads,
    /// with one fixed-size buffer. Nothing is extracted, executed or parsed as XML/OFD. This is
    /// central-directory payload integrity, not OFD conformance or cryptographic verification.
    /// An optional aggregate bound is charged before any entry is decompressed.</summary>
    public PackageIntegrityReport VerifyAllParts(long? maxTotalBytes = null)
    {
        EnsureOpen();
        if (maxTotalBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxTotalBytes));
        var bound = Math.Min(maxTotalBytes ?? limits.MaxTotalUncompressedBytes, limits.MaxTotalUncompressedBytes);
        long declared = 0;
        foreach (var entry in archive.Entries)
        {
            if (entry.Length > bound - declared) throw new InvalidDataException("Package verification aggregate byte budget exceeded.");
            declared += entry.Length;
        }
        var result = new List<PackagePartIntegrity>(archive.Entries.Count);
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            using var input = entry.Open();
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long count = 0; var crc = uint.MaxValue;
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (n > entry.Length - count || n > limits.MaxEntryBytes - count)
                    throw new InvalidDataException($"ZIP entry exceeds its declared/allowed size: {entry.FullName}.");
                count += n; sha.AppendData(buffer, 0, n);
                foreach (var value in buffer.AsSpan(0, n)) crc = CrcTable[(crc ^ value) & 255] ^ (crc >> 8);
            }
            crc = ~crc;
            if (count != entry.Length) throw new InvalidDataException($"ZIP entry length mismatch: {entry.FullName}.");
            if (crc != entry.Crc32) throw new InvalidDataException($"ZIP entry CRC-32 mismatch: {entry.FullName}.");
            result.Add(new(entry.FullName, count, crc.ToString("x8", CultureInfo.InvariantCulture),
                Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant(), entry.FullName.EndsWith('/')));
        }
        return new(result.AsReadOnly(), declared);
    }
}
