using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Ofdrw.Packaging;

public sealed partial class OfdPackage
{
    /// <summary>Copies one selected file part, retaining its exact decompressed bytes. A first
    /// bounded pass verifies length/CRC/SHA before any target write; a second pass streams bytes
    /// with one shared 80 KiB buffer. The package's existing private archive copy remains in memory.
    /// The caller owns the target, including its current position. Final target I/O failure may
    /// leave partial bytes. No XML parsing, other-entry verification, execution or authentication.</summary>
    public PackagePartIntegrity CopyPartTo(string location, Stream target, long? maxBytes = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!target.CanWrite) throw new ArgumentException("A writable part target is required.", nameof(target));
        var plan = PreparePartCopy(location, maxBytes);
        var written = CopyCheckedPart(plan.Entry, target, plan.Buffer);
        if (written != plan.Report) throw new InvalidDataException("Immutable package part changed between verification and copy.");
        return written;
    }

    /// <summary>Copies to an explicitly chosen new file in an existing, caller-trusted parent.
    /// Does not derive output paths from ZIP names or create directories. Source failure leaves
    /// the destination absent. A completed sibling temporary is moved with no overwrite.</summary>
    public PackagePartIntegrity CopyPartTo(string location, string targetPath, long? maxBytes = null)
    {
        var destination = Path.GetFullPath(targetPath);
        if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("Part export target already exists.");
        var plan = PreparePartCopy(location, maxBytes);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".ofdrw-part-" + Guid.NewGuid().ToString("N") + ".tmp");
        var created = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                var written = CopyCheckedPart(plan.Entry, file, plan.Buffer);
                if (written != plan.Report) throw new InvalidDataException("Immutable package part changed between verification and copy.");
            }
            File.Move(temporary, destination, false);
            return plan.Report;
        }
        finally { if (created && File.Exists(temporary)) File.Delete(temporary); }
    }

    private (ZipArchiveEntry Entry, byte[] Buffer, PackagePartIntegrity Report) PreparePartCopy(string location, long? maxBytes)
    {
        EnsureOpen();
        if (maxBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        var name = PackagePath.Resolve("", location);
        if (!entries.TryGetValue(name, out var entry)) throw new FileNotFoundException("Missing package file part.", name);
        if (entry.Length > Math.Min(maxBytes ?? limits.MaxEntryBytes, limits.MaxEntryBytes))
            throw new InvalidDataException("Part exceeds caller's remaining byte budget before decompression.");
        var buffer = new byte[81920];
        return (entry, buffer, CopyCheckedPart(entry, null, buffer));
    }

    private PackagePartIntegrity CopyCheckedPart(ZipArchiveEntry entry, Stream? target, byte[] buffer)
    {
        using var input = CheckedPayloadStream(entry);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long count = 0; var crc = uint.MaxValue;
        int n;
        while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (n > entry.Length - count) throw new InvalidDataException("ZIP part exceeds its declared size.");
            count += n; sha.AppendData(buffer, 0, n);
            foreach (var value in buffer.AsSpan(0, n)) crc = CrcTable[(crc ^ value) & 255] ^ (crc >> 8);
            target?.Write(buffer, 0, n);
        }
        crc = ~crc;
        if (count != entry.Length || crc != entry.Crc32) throw new InvalidDataException("ZIP part length/CRC mismatch.");
        return new(entry.FullName, count, crc.ToString("x8", CultureInfo.InvariantCulture),
            Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant(), false);
    }
}
