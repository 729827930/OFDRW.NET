using System.Buffers.Binary;

namespace Ofdrw.Packaging;

/// <summary>Checks classic ZIP directory structure and entry count before ZipArchive allocates entry objects.</summary>
internal static class ZipDirectoryGuard
{
    public static void Validate(MemoryStream stream, int maxEntries, ZipEntryNames? names = null)
        => Validate(stream, maxEntries, names, out _);

    public static void Validate(MemoryStream stream, int maxEntries, ZipEntryNames? names, out List<string>? decodedNames)
    {
        decodedNames = names?.ArchiveEncoding is not null ? new List<string>() : null;
        var bytes = stream.GetBuffer().AsSpan(0, checked((int)stream.Length));
        var end = -1;
        // An EOCD record is 22 bytes plus up to 65535 bytes of ZIP comment.
        for (var offset = bytes.Length - 22; offset >= Math.Max(0, bytes.Length - 22 - ushort.MaxValue); offset--)
        {
            // Match ZipArchive's last signature selection. Never skip a malformed later
            // signature to validate an earlier, different directory hidden by a ZIP comment.
            if (U32(bytes, offset) == 0x06054b50)
            { end = offset; break; }
        }
        if (end < 0) throw new InvalidDataException("Missing ZIP end-of-central-directory record.");
        if (end + 22 + U16(bytes, end + 20) != bytes.Length)
            throw new InvalidDataException("Invalid ZIP end record or trailing bytes.");
        if (U16(bytes, end + 4) != 0 || U16(bytes, end + 6) != 0)
            throw new NotSupportedException("Multi-disk ZIP packages are not supported.");
        var declaredCount = U16(bytes, end + 10);
        var directorySize = U32(bytes, end + 12);
        var directoryOffset = U32(bytes, end + 16);
        if (declaredCount == ushort.MaxValue || directorySize == uint.MaxValue || directoryOffset == uint.MaxValue)
            throw new NotSupportedException("ZIP64 packages are not supported by the foundation reader.");
        if (U16(bytes, end + 8) != declaredCount) throw new InvalidDataException("Inconsistent ZIP entry counts.");
        if (declaredCount > maxEntries) throw new InvalidDataException("ZIP entry count limit exceeded.");
        if ((long)directoryOffset + directorySize != end) throw new InvalidDataException("Invalid ZIP central directory extent.");

        var position = checked((int)directoryOffset);
        var count = 0;
        while (position < end)
        {
            if (++count > maxEntries) throw new InvalidDataException("ZIP entry count limit exceeded.");
            if (end - position < 46 || U32(bytes, position) != 0x02014b50)
                throw new InvalidDataException("Invalid ZIP central directory entry.");
            var recordLength = 46 + U16(bytes, position + 28) + U16(bytes, position + 30) + U16(bytes, position + 32);
            if (recordLength > end - position) throw new InvalidDataException("Truncated ZIP central directory entry.");
            if(names is not null&&names.ArchiveEncoding is not null)
            {
                var nameLength=U16(bytes,position+28);
                var decoded=names.Decode(bytes.Slice(position+46,nameLength),U16(bytes,position+8));
                decodedNames!.Add(decoded);
                names.ValidateExtra(bytes.Slice(position+46+nameLength,U16(bytes,position+30)));
            }
            position += recordLength;
        }
        if (count != declaredCount) throw new InvalidDataException("ZIP central directory entry count mismatch.");
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
    private static uint U32(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
}
