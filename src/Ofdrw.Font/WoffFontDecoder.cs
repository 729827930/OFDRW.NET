using System.Buffers.Binary;
using System.IO.Compression;

namespace Ofdrw.Font;

/// <summary>Bounded pure-managed WOFF 1.0 to standalone SFNT (TTF/OTF) decoder.</summary>
public static class WoffFontDecoder
{
    private const uint WoffSignature = 0x774F4646; // 'wOFF'

    /// <summary>Returns true when <paramref name="data"/> begins with the WOFF 1.0 magic signature.</summary>
    public static bool IsWoff1(ReadOnlySpan<byte> data)
        => data.Length >= 44 && BinaryPrimitives.ReadUInt32BigEndian(data) == WoffSignature;

    /// <summary>Decodes a WOFF 1.0 binary payload into a standalone SFNT (TTF/OTF) font byte array.</summary>
    public static byte[] Decode(ReadOnlySpan<byte> woff, long maxOutputBytes = 32 * 1024 * 1024)
    {
        if (maxOutputBytes < 12) throw new ArgumentOutOfRangeException(nameof(maxOutputBytes));
        if (woff.Length < 44) throw new InvalidDataException("WOFF 1.0 header is truncated.");
        if (BinaryPrimitives.ReadUInt32BigEndian(woff) != WoffSignature)
            throw new InvalidDataException("Invalid WOFF 1.0 signature.");

        var flavor = BinaryPrimitives.ReadUInt32BigEndian(woff[4..]);
        var length = BinaryPrimitives.ReadUInt32BigEndian(woff[8..]);
        var numTables = BinaryPrimitives.ReadUInt16BigEndian(woff[12..]);
        var totalSfntSize = BinaryPrimitives.ReadUInt32BigEndian(woff[16..]);

        if (length > woff.Length || length < 44)
            throw new InvalidDataException("WOFF 1.0 declared length exceeds input bytes.");
        if (numTables is 0 or > 512)
            throw new InvalidDataException($"WOFF 1.0 table count out of bounds: {numTables}.");
        if (totalSfntSize > maxOutputBytes)
            throw new InvalidDataException("WOFF 1.0 totalSfntSize exceeds output budget.");
        if (44 + numTables * 20 > length)
            throw new InvalidDataException("WOFF 1.0 table directory truncated.");

        var entries = new (uint Tag, uint Offset, uint CompLen, uint OrigLen, uint Checksum)[numTables];
        for (var i = 0; i < numTables; i++)
        {
            var e = woff.Slice(44 + i * 20, 20);
            var tag = BinaryPrimitives.ReadUInt32BigEndian(e);
            var offset = BinaryPrimitives.ReadUInt32BigEndian(e[4..]);
            var compLen = BinaryPrimitives.ReadUInt32BigEndian(e[8..]);
            var origLen = BinaryPrimitives.ReadUInt32BigEndian(e[12..]);
            var checksum = BinaryPrimitives.ReadUInt32BigEndian(e[16..]);
            if ((long)offset + compLen > length || origLen > maxOutputBytes)
                throw new InvalidDataException("WOFF 1.0 table extent out of bounds.");
            entries[i] = (tag, offset, compLen, origLen, checksum);
        }

        // Compute SFNT offset table parameters.
        ushort entrySelector = 0;
        ushort maxPow2 = 1;
        while ((maxPow2 << 1) <= numTables) { maxPow2 <<= 1; entrySelector++; }
        var searchRange = (ushort)(maxPow2 * 16);
        var rangeShift = (ushort)(numTables * 16 - searchRange);

        var decodedTables = new (uint Tag, uint Checksum, byte[] Data)[numTables];
        long runningBytes = 12 + numTables * 16L;
        for (var i = 0; i < numTables; i++)
        {
            var (tag, offset, compLen, origLen, checksum) = entries[i];
            var slice = woff.Slice((int)offset, (int)compLen);
            byte[] tableData;
            if (compLen == origLen)
            {
                tableData = slice.ToArray();
            }
            else if (compLen < origLen)
            {
                using var src = new MemoryStream(slice.ToArray(), writable: false);
                using var zlib = new ZLibStream(src, CompressionMode.Decompress);
                tableData = new byte[origLen];
                var read = 0;
                while (read < origLen)
                {
                    var n = zlib.Read(tableData, read, (int)origLen - read);
                    if (n == 0) break;
                    read += n;
                }
                if (read != origLen)
                    throw new InvalidDataException("WOFF 1.0 compressed table length mismatch.");
            }
            else
            {
                throw new InvalidDataException("WOFF 1.0 compLength exceeds origLength.");
            }
            runningBytes += (tableData.Length + 3) & ~3;
            if (runningBytes > maxOutputBytes)
                throw new InvalidDataException("WOFF 1.0 decoded SFNT exceeds output budget.");
            decodedTables[i] = (tag, checksum, tableData);
        }

        Array.Sort(decodedTables, static (a, b) => a.Tag.CompareTo(b.Tag));

        var sfnt = new byte[runningBytes];
        BinaryPrimitives.WriteUInt32BigEndian(sfnt, flavor);
        BinaryPrimitives.WriteUInt16BigEndian(sfnt.AsSpan(4), numTables);
        BinaryPrimitives.WriteUInt16BigEndian(sfnt.AsSpan(6), searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(sfnt.AsSpan(8), entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(sfnt.AsSpan(10), rangeShift);

        var dataOffset = 12 + numTables * 16;
        for (var i = 0; i < numTables; i++)
        {
            var (tag, checksum, data) = decodedTables[i];
            var dirOff = 12 + i * 16;
            BinaryPrimitives.WriteUInt32BigEndian(sfnt.AsSpan(dirOff), tag);
            BinaryPrimitives.WriteUInt32BigEndian(sfnt.AsSpan(dirOff + 4), checksum);
            BinaryPrimitives.WriteUInt32BigEndian(sfnt.AsSpan(dirOff + 8), (uint)dataOffset);
            BinaryPrimitives.WriteUInt32BigEndian(sfnt.AsSpan(dirOff + 12), (uint)data.Length);
            Buffer.BlockCopy(data, 0, sfnt, dataOffset, data.Length);
            dataOffset += (data.Length + 3) & ~3;
        }
        return sfnt;
    }
}
