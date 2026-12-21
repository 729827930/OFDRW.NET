using System.Globalization;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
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
        var payloads = IntegrityPayloads();
        long compressedWork = 0;
        foreach (var payload in payloads.Values)
        {
            if (payload.CompressedBytes > source.Length - compressedWork)
                throw new InvalidDataException("Repeated/overlapping compressed read-work exceeds the archive byte budget.");
            compressedWork += payload.CompressedBytes;
        }
        foreach (var entry in archive.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            // ZipArchive's known-uncompressed-size inflater can stop at a forged
            // prefix. A public DeflateStream over the exact compressed extent
            // has no trusted output length and must expose any extra output.
            var payload = payloads[entry];
            using var input = IntegrityStream(payload);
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

    private readonly record struct IntegrityPayload(int Offset, int CompressedBytes, ushort Method);
    private readonly Dictionary<ZipArchiveEntry, IntegrityPayload> checkedPayloads = [];
    private Stream CheckedPayloadStream(ZipArchiveEntry entry)
    {
        if (!checkedPayloads.TryGetValue(entry, out var payload))
        {
            payload = IntegrityPayloads(entry)[entry];
            checkedPayloads.Add(entry, payload);
        }
        return IntegrityStream(payload);
    }
    private Stream IntegrityStream(IntegrityPayload payload)
    {
        var input = new MemoryStream(source.GetBuffer(), payload.Offset, payload.CompressedBytes, writable: false);
        return payload.Method == 0 ? input : new DeflateStream(input, CompressionMode.Decompress);
    }

    private (int Start, Dictionary<ZipArchiveEntry, int> Positions)? integrityDirectory;
    private (int Start, Dictionary<ZipArchiveEntry, int> Positions) IntegrityDirectory(ReadOnlySpan<byte> bytes)
    {
        if (integrityDirectory is { } cached) return cached;
        var end = -1;
        for (var p = bytes.Length - 22; p >= Math.Max(0, bytes.Length - 22 - ushort.MaxValue); p--)
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[p..]) == 0x06054b50) { end = p; break; }
        if (end < 0) throw new InvalidDataException("Missing ZIP end record.");
        var directoryRaw = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(end + 16)..]);
        if (directoryRaw > end) throw new InvalidDataException("Invalid ZIP directory offset.");
        var directory = (int)directoryRaw; var position = directory;
        var positions = new Dictionary<ZipArchiveEntry, int>();
        // ZipArchive's Entries retain central-directory order. Match the public
        // size/CRC fields as well; local and central filename bytes must agree.
        foreach (var entry in archive.Entries)
        {
            if (position > end - 46 || BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]) != 0x02014b50)
                throw new InvalidDataException("Invalid ZIP central entry.");
            var header = bytes[position..];
            var crc = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
            var compressed = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
            var uncompressed = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            var recordLength = 46 + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(header[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            var localRaw = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
            if (compressed == uint.MaxValue || uncompressed == uint.MaxValue || localRaw == uint.MaxValue ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[34..]) != 0)
                throw new NotSupportedException("Package payload reads do not support ZIP64/multidisk entries.");
            var expectedName = decodedEntryNames is not null ? decodedEntryNames[entry] : entry.FullName;
            if (recordLength > end - position || entry.Crc32 != crc || entry.Length != uncompressed || entry.CompressedLength != compressed ||
                !string.Equals(entryNames.Decode(bytes.Slice(position + 46, nameLength),BinaryPrimitives.ReadUInt16LittleEndian(header[8..])), expectedName, StringComparison.Ordinal))
                throw new InvalidDataException("ZIP entry metadata/order mismatch.");
            positions.Add(entry, position); position += recordLength;
        }
        if (position != end) throw new InvalidDataException("ZIP central entry extent mismatch.");
        integrityDirectory = (directory, positions);
        return integrityDirectory.Value;
    }

    private Dictionary<ZipArchiveEntry, IntegrityPayload> IntegrityPayloads(ZipArchiveEntry? selected = null)
    {
        // The private in-memory ZIP cannot be changed by its caller. Index the
        // central directory once, without decoding unreferenced payloads.
        var bytes = source.GetBuffer().AsSpan(0, checked((int)source.Length));
        var (directory, positions) = IntegrityDirectory(bytes);
        var result = new Dictionary<ZipArchiveEntry, IntegrityPayload>();
        IEnumerable<ZipArchiveEntry> candidates = selected is null ? archive.Entries : [selected];
        foreach (var entry in candidates)
        {
            var position = positions[entry]; var header = bytes[position..];
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(header[8..]);
            var method = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
            var crc = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
            var compressed = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
            var uncompressed = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            var localRaw = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
            if ((flags & 0x41) != 0 || method is not (0 or 8))
                throw new NotSupportedException("Package payload reads support unencrypted STORED/DEFLATED ZIP entries only.");
            if (compressed == uint.MaxValue || uncompressed == uint.MaxValue || localRaw == uint.MaxValue)
                throw new NotSupportedException("Package payload reads do not support ZIP64 entries.");
            if (localRaw > directory - 30L) throw new InvalidDataException("ZIP local header exceeds data region.");
            var local = (int)localRaw; var localHeader = bytes[local..];
            if (BinaryPrimitives.ReadUInt32LittleEndian(localHeader) != 0x04034b50 ||
                BinaryPrimitives.ReadUInt16LittleEndian(localHeader[6..]) != flags ||
                BinaryPrimitives.ReadUInt16LittleEndian(localHeader[8..]) != method)
                throw new InvalidDataException("ZIP local header method/flags mismatch.");
            var localName = BinaryPrimitives.ReadUInt16LittleEndian(localHeader[26..]);
            var extra = BinaryPrimitives.ReadUInt16LittleEndian(localHeader[28..]);
            var offset = (long)local + 30 + localName + extra;
            if (offset > directory || compressed > directory - offset || localName != nameLength ||
                !bytes.Slice(local + 30, localName).SequenceEqual(bytes.Slice(position + 46, nameLength)))
                throw new InvalidDataException("ZIP local name or compressed extent mismatch.");
            entryNames.ValidateExtra(bytes.Slice(local+30+localName,extra));
            if ((flags & 8) == 0 && (BinaryPrimitives.ReadUInt32LittleEndian(localHeader[14..]) != crc ||
                BinaryPrimitives.ReadUInt32LittleEndian(localHeader[18..]) != compressed ||
                BinaryPrimitives.ReadUInt32LittleEndian(localHeader[22..]) != uncompressed))
                throw new InvalidDataException("ZIP local size/CRC differs from central metadata.");
            result.Add(entry, new((int)offset, (int)compressed, method));
        }
        return result;
    }
}
