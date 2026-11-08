using System.Buffers.Binary;

namespace Ofdrw.Packaging;

/// <summary>Rewrites classic ZIP central-directory metadata so archives written by this library are
/// byte identical on every supported host. The committed reference archives were produced by the
/// Linux .NET runtime, which records Unix as the creating host (version made by 0x0314) and the
/// Unix 0100644/040755 modes in each entry's external attributes. The Windows runtime records FAT
/// host metadata and zero attributes for the same entries. Payloads, names, order, compression and
/// fixed timestamps are never changed, and the archive must already be a complete single-disk
/// classic ZIP that this library produced.</summary>
internal static class PortableZip
{
    private const uint EndOfCentralDirectory = 0x06054B50;
    private const uint CentralDirectoryEntry = 0x02014B50;
    private const ushort UnixVersionMadeBy = 0x0314;
    private const uint UnixFileAttributes = 0x81A40000;
    private const uint UnixDirectoryAttributes = 0x41ED0000;

    internal static byte[] Normalize(byte[] archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        var bytes = archive.AsSpan();
        var end = FindEnd(bytes);
        var disk = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(end + 4)..]);
        var directoryDisk = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(end + 6)..]);
        var diskEntries = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(end + 8)..]);
        var entries = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(end + 10)..]);
        var directoryBytes = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(end + 12)..]);
        var directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(end + 16)..]);
        if (disk != 0 || directoryDisk != 0 || diskEntries != entries || entries == ushort.MaxValue
            || directoryBytes == uint.MaxValue || directoryOffset == uint.MaxValue)
            throw new InvalidDataException("Portable ZIP normalization requires a complete single-disk classic central directory.");
        var position = checked((int)directoryOffset);
        for (var index = 0; index < entries; index++)
        {
            if (position + 46 > end || BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]) != CentralDirectoryEntry)
                throw new InvalidDataException("Portable ZIP normalization found a malformed central directory entry.");
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(position + 28)..]);
            var extraLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(position + 30)..]);
            var commentLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(position + 32)..]);
            if (position + 46 + nameLength > end)
                throw new InvalidDataException("Portable ZIP normalization found a truncated central directory name.");
            var name = bytes.Slice(position + 46, nameLength);
            var directory = name.Length > 0 && name[^1] == (byte)'/';
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[(position + 4)..], UnixVersionMadeBy);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes[(position + 38)..], directory ? UnixDirectoryAttributes : UnixFileAttributes);
            position += 46 + nameLength + extraLength + commentLength;
        }
        return archive;
    }

    private static int FindEnd(ReadOnlySpan<byte> bytes)
    {
        for (var position = bytes.Length - 22; position >= 0; position--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]) != EndOfCentralDirectory) continue;
            if (position + 22 + BinaryPrimitives.ReadUInt16LittleEndian(bytes[(position + 20)..]) == bytes.Length) return position;
        }
        throw new InvalidDataException("Portable ZIP normalization requires an end of central directory record.");
    }
}
