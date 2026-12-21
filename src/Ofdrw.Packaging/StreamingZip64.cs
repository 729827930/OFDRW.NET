using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Ofdrw.Packaging;

/// <summary>Options controlling <see cref="StreamingZip64Writer"/>.</summary>
public sealed record Zip64WriteOptions(
    CompressionLevel CompressionLevel = CompressionLevel.Optimal,
    bool ForceZip64Headers = false,
    bool UseGbkEncoding = false);

/// <summary>Options controlling <see cref="StreamingZip64Reader"/> security and resource limits.</summary>
public sealed record Zip64ReadOptions(
    long MaxUncompressedBytes = 2L * 1024 * 1024 * 1024,
    int MaxEntries = 200_000,
    double MaxCompressionRatio = 100.0,
    bool AllowGbkEncoding = false);

/// <summary>Metadata summary for one entry inside a streaming ZIP64 archive.</summary>
public sealed record Zip64EntryInfo(
    string Name,
    long CompressedSize,
    long UncompressedSize,
    uint Crc32,
    ushort CompressionMethod,
    long LocalHeaderOffset,
    bool IsZip64);

/// <summary>Result metadata returned after writing a single entry with <see cref="StreamingZip64Writer"/>.</summary>
public sealed record Zip64WrittenEntry(
    string Name,
    long CompressedSize,
    long UncompressedSize,
    uint Crc32,
    byte[] Sha256);

/// <summary>
/// Pure managed streaming ZIP64 writer supporting &gt;65,535 entries and &gt;4 GB sizes/offsets
/// without buffering the entire archive or entry payload in memory.
/// Reuses <see cref="PackagePath.ValidateEntryName"/> and duplicate-entry guards.
/// </summary>
public sealed class StreamingZip64Writer : IDisposable
{
    private const int ChunkSize = 64 * 1024;
    private const uint LfhSig = 0x04034b50;
    private const uint DdSig = 0x08074b50;
    private const uint CdhSig = 0x02014b50;
    private const uint Zip64EocdSig = 0x06064b50;
    private const uint Zip64LocSig = 0x07064b50;
    private const uint EocdSig = 0x06054b50;

    private readonly Stream target;
    private readonly bool leaveOpen;
    private readonly Zip64WriteOptions options;
    private readonly Encoding nameEncoding;
    private readonly ushort nameFlags;
    private readonly HashSet<string> seenNames = new(StringComparer.Ordinal);
    private readonly List<CdEntry> cdEntries = [];
    private long position;
    private bool finished;
    private bool disposed;

    private sealed record CdEntry(
        string Name, byte[] NameBytes, ushort Flags, ushort Method,
        uint Crc32, long CompSize, long UncompSize, long LocalOffset, bool UseZip64);

    public StreamingZip64Writer(Stream target, Zip64WriteOptions? options = null, bool leaveOpen = true)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        if (!target.CanWrite) throw new ArgumentException("Target stream must be writable.", nameof(target));
        this.options = options ?? new Zip64WriteOptions();
        this.leaveOpen = leaveOpen;
        if (this.options.UseGbkEncoding)
        {
            nameEncoding = CodePagesEncodingProvider.Instance.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
                ?? throw new NotSupportedException("GBK code page 936 is unavailable.");
            nameFlags = 0;
        }
        else
        {
            nameEncoding = new UTF8Encoding(false, true);
            nameFlags = 0x0800; // EFS UTF-8 flag
        }
        if (target.CanSeek) position = target.Position;
    }

    /// <summary>Streams an entry from <paramref name="source"/> in bounded 64 KB chunks while computing CRC-32 and SHA-256.</summary>
    public Zip64WrittenEntry WriteEntry(string entryName, Stream source, CompressionLevel? compressionLevel = null)
    {
        EnsureWritable();
        ArgumentNullException.ThrowIfNull(source);
        var canonical = PackagePath.ValidateEntryName(entryName);
        if (!seenNames.Add(canonical))
            throw new InvalidDataException($"Duplicate ZIP64 entry name: {canonical}");

        var level = compressionLevel ?? options.CompressionLevel;
        var method = level == CompressionLevel.NoCompression ? (ushort)0 : (ushort)8;
        var nameBytes = nameEncoding.GetBytes(canonical);
        var useZip64 = options.ForceZip64Headers;
        var flags = nameFlags;
        var useDataDescriptor = !target.CanSeek;
        if (useDataDescriptor) flags |= 0x0008;

        var localOffset = position;
        var crc = 0xFFFFFFFFu;
        long uncompSize = 0;
        long compSize = 0;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // Local File Header
        var lfh = new byte[30];
        BinaryPrimitives.WriteUInt32LittleEndian(lfh.AsSpan(0), LfhSig);
        BinaryPrimitives.WriteUInt16LittleEndian(lfh.AsSpan(4), (ushort)(useZip64 ? 45 : 20));
        BinaryPrimitives.WriteUInt16LittleEndian(lfh.AsSpan(6), flags);
        BinaryPrimitives.WriteUInt16LittleEndian(lfh.AsSpan(8), method);
        // time/date = 0 (deterministic)
        if (useZip64 && !useDataDescriptor)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(lfh.AsSpan(18), uint.MaxValue);
            BinaryPrimitives.WriteUInt32LittleEndian(lfh.AsSpan(22), uint.MaxValue);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(lfh.AsSpan(26), (ushort)nameBytes.Length);
        byte[] lfhExtra = useZip64 && !useDataDescriptor ? new byte[20] : [];
        if (lfhExtra.Length > 0)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(lfhExtra.AsSpan(0), 0x0001);
            BinaryPrimitives.WriteUInt16LittleEndian(lfhExtra.AsSpan(2), 16);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(lfh.AsSpan(28), (ushort)lfhExtra.Length);

        WriteBytes(lfh);
        WriteBytes(nameBytes);
        if (lfhExtra.Length > 0) WriteBytes(lfhExtra);

        var dataStartPos = position;
        var buffer = new byte[ChunkSize];
        using (var counting = new CountingWriteStream(this))
        {
            if (method == 8)
            {
                using var deflate = new DeflateStream(counting, level, leaveOpen: true);
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    crc = Zip64Crc32.Update(crc, buffer.AsSpan(0, read));
                    sha.AppendData(buffer, 0, read);
                    uncompSize += read;
                    deflate.Write(buffer, 0, read);
                }
            }
            else
            {
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    crc = Zip64Crc32.Update(crc, buffer.AsSpan(0, read));
                    sha.AppendData(buffer, 0, read);
                    uncompSize += read;
                    counting.Write(buffer, 0, read);
                }
            }
            compSize = counting.Written;
        }
        crc ^= 0xFFFFFFFFu;
        var entryNeedsZip64 = useZip64 || uncompSize >= uint.MaxValue || compSize >= uint.MaxValue || localOffset >= uint.MaxValue;

        if (useDataDescriptor)
        {
            if (entryNeedsZip64)
            {
                var dd = new byte[24];
                BinaryPrimitives.WriteUInt32LittleEndian(dd.AsSpan(0), DdSig);
                BinaryPrimitives.WriteUInt32LittleEndian(dd.AsSpan(4), crc);
                BinaryPrimitives.WriteUInt64LittleEndian(dd.AsSpan(8), (ulong)compSize);
                BinaryPrimitives.WriteUInt64LittleEndian(dd.AsSpan(16), (ulong)uncompSize);
                WriteBytes(dd);
            }
            else
            {
                var dd = new byte[16];
                BinaryPrimitives.WriteUInt32LittleEndian(dd.AsSpan(0), DdSig);
                BinaryPrimitives.WriteUInt32LittleEndian(dd.AsSpan(4), crc);
                BinaryPrimitives.WriteUInt32LittleEndian(dd.AsSpan(8), (uint)compSize);
                BinaryPrimitives.WriteUInt32LittleEndian(dd.AsSpan(12), (uint)uncompSize);
                WriteBytes(dd);
            }
        }
        else
        {
            // Back-patch CRC and sizes in LFH (no need to buffer entry payload!).
            var endPos = position;
            target.Position = localOffset + 14;
            var patch = new byte[12];
            BinaryPrimitives.WriteUInt32LittleEndian(patch.AsSpan(0), crc);
            BinaryPrimitives.WriteUInt32LittleEndian(patch.AsSpan(4), useZip64 ? uint.MaxValue : (uint)compSize);
            BinaryPrimitives.WriteUInt32LittleEndian(patch.AsSpan(8), useZip64 ? uint.MaxValue : (uint)uncompSize);
            target.Write(patch, 0, patch.Length);
            if (useZip64)
            {
                target.Position = localOffset + 30 + nameBytes.Length + 4;
                var z64 = new byte[16];
                BinaryPrimitives.WriteUInt64LittleEndian(z64.AsSpan(0), (ulong)uncompSize);
                BinaryPrimitives.WriteUInt64LittleEndian(z64.AsSpan(8), (ulong)compSize);
                target.Write(z64, 0, z64.Length);
            }
            target.Position = endPos;
            position = endPos;
        }
        _ = dataStartPos;

        cdEntries.Add(new CdEntry(canonical, nameBytes, flags, method, crc, compSize, uncompSize, localOffset, entryNeedsZip64));
        return new Zip64WrittenEntry(canonical, compSize, uncompSize, crc, sha.GetHashAndReset());
    }

    public Zip64WrittenEntry WriteEntry(string entryName, ReadOnlySpan<byte> data, CompressionLevel? compressionLevel = null)
    {
        using var ms = new MemoryStream(data.ToArray(), writable: false);
        return WriteEntry(entryName, ms, compressionLevel);
    }

    /// <summary>Finalizes the Central Directory, ZIP64 EOCD, ZIP64 Locator, and standard EOCD.</summary>
    public void Finish()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (finished) return;
        finished = true;

        var cdStart = position;
        foreach (var e in cdEntries)
        {
            var needUncomp = e.UseZip64 || e.UncompSize >= uint.MaxValue;
            var needComp = e.UseZip64 || e.CompSize >= uint.MaxValue;
            var needOff = e.UseZip64 || e.LocalOffset >= uint.MaxValue;
            var extraPayloadLen = (needUncomp ? 8 : 0) + (needComp ? 8 : 0) + (needOff ? 8 : 0);
            var extra = extraPayloadLen > 0 ? new byte[4 + extraPayloadLen] : [];
            if (extra.Length > 0)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(0), 0x0001);
                BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(2), (ushort)extraPayloadLen);
                var off = 4;
                if (needUncomp) { BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(off), (ulong)e.UncompSize); off += 8; }
                if (needComp) { BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(off), (ulong)e.CompSize); off += 8; }
                if (needOff) { BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(off), (ulong)e.LocalOffset); }
            }

            var cdh = new byte[46];
            BinaryPrimitives.WriteUInt32LittleEndian(cdh.AsSpan(0), CdhSig);
            BinaryPrimitives.WriteUInt16LittleEndian(cdh.AsSpan(4), (ushort)(extra.Length > 0 ? 45 : 20));
            BinaryPrimitives.WriteUInt16LittleEndian(cdh.AsSpan(6), (ushort)(extra.Length > 0 ? 45 : 20));
            BinaryPrimitives.WriteUInt16LittleEndian(cdh.AsSpan(8), e.Flags);
            BinaryPrimitives.WriteUInt16LittleEndian(cdh.AsSpan(10), e.Method);
            BinaryPrimitives.WriteUInt32LittleEndian(cdh.AsSpan(16), e.Crc32);
            BinaryPrimitives.WriteUInt32LittleEndian(cdh.AsSpan(20), needComp ? uint.MaxValue : (uint)e.CompSize);
            BinaryPrimitives.WriteUInt32LittleEndian(cdh.AsSpan(24), needUncomp ? uint.MaxValue : (uint)e.UncompSize);
            BinaryPrimitives.WriteUInt16LittleEndian(cdh.AsSpan(28), (ushort)e.NameBytes.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(cdh.AsSpan(30), (ushort)extra.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(cdh.AsSpan(42), needOff ? uint.MaxValue : (uint)e.LocalOffset);

            WriteBytes(cdh);
            WriteBytes(e.NameBytes);
            if (extra.Length > 0) WriteBytes(extra);
        }

        var cdSize = position - cdStart;
        var needZip64Eocd = options.ForceZip64Headers || cdEntries.Count >= ushort.MaxValue || cdSize >= uint.MaxValue || cdStart >= uint.MaxValue;

        if (needZip64Eocd)
        {
            var z64EocdOffset = position;
            var z64Eocd = new byte[56];
            BinaryPrimitives.WriteUInt32LittleEndian(z64Eocd.AsSpan(0), Zip64EocdSig);
            BinaryPrimitives.WriteUInt64LittleEndian(z64Eocd.AsSpan(4), 44);
            BinaryPrimitives.WriteUInt16LittleEndian(z64Eocd.AsSpan(12), 45);
            BinaryPrimitives.WriteUInt16LittleEndian(z64Eocd.AsSpan(14), 45);
            BinaryPrimitives.WriteUInt64LittleEndian(z64Eocd.AsSpan(24), (ulong)cdEntries.Count);
            BinaryPrimitives.WriteUInt64LittleEndian(z64Eocd.AsSpan(32), (ulong)cdEntries.Count);
            BinaryPrimitives.WriteUInt64LittleEndian(z64Eocd.AsSpan(40), (ulong)cdSize);
            BinaryPrimitives.WriteUInt64LittleEndian(z64Eocd.AsSpan(48), (ulong)cdStart);
            WriteBytes(z64Eocd);

            var loc = new byte[20];
            BinaryPrimitives.WriteUInt32LittleEndian(loc.AsSpan(0), Zip64LocSig);
            BinaryPrimitives.WriteUInt32LittleEndian(loc.AsSpan(4), 0);
            BinaryPrimitives.WriteUInt64LittleEndian(loc.AsSpan(8), (ulong)z64EocdOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(loc.AsSpan(16), 1);
            WriteBytes(loc);
        }

        var eocd = new byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(eocd.AsSpan(0), EocdSig);
        var count16 = cdEntries.Count >= ushort.MaxValue || needZip64Eocd ? ushort.MaxValue : (ushort)cdEntries.Count;
        BinaryPrimitives.WriteUInt16LittleEndian(eocd.AsSpan(8), count16);
        BinaryPrimitives.WriteUInt16LittleEndian(eocd.AsSpan(10), count16);
        BinaryPrimitives.WriteUInt32LittleEndian(eocd.AsSpan(12), cdSize >= uint.MaxValue || needZip64Eocd ? uint.MaxValue : (uint)cdSize);
        BinaryPrimitives.WriteUInt32LittleEndian(eocd.AsSpan(16), cdStart >= uint.MaxValue || needZip64Eocd ? uint.MaxValue : (uint)cdStart);
        WriteBytes(eocd);
        target.Flush();
    }

    private void WriteBytes(ReadOnlySpan<byte> data)
    {
        target.Write(data);
        position += data.Length;
    }

    private void EnsureWritable()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (finished) throw new InvalidOperationException("StreamingZip64Writer has already been finished.");
    }

    public void Dispose()
    {
        if (disposed) return;
        try { if (!finished) Finish(); }
        finally
        {
            disposed = true;
            if (!leaveOpen) target.Dispose();
        }
    }

    private sealed class CountingWriteStream(StreamingZip64Writer owner) : Stream
    {
        public long Written { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count)
        {
            owner.WriteBytes(buffer.AsSpan(offset, count));
            Written += count;
        }
    }
}

/// <summary>
/// Pure managed seekable streaming ZIP64 reader supporting &gt;65,535 entries and &gt;4 GB sizes/offsets.
/// Enforces path-traversal, duplicate-name, entry-count, aggregate uncompressed byte, and live decompression-ratio guards.
/// </summary>
public sealed class StreamingZip64Reader : IDisposable
{
    private const uint LfhSig = 0x04034b50;
    private const uint CdhSig = 0x02014b50;
    private const uint Zip64EocdSig = 0x06064b50;
    private const uint Zip64LocSig = 0x07064b50;
    private const uint EocdSig = 0x06054b50;

    private readonly Stream source;
    private readonly bool leaveOpen;
    private readonly Zip64ReadOptions options;
    private readonly Dictionary<string, Zip64EntryInfo> entryMap = new(StringComparer.Ordinal);
    private readonly List<Zip64EntryInfo> entryList = [];
    private bool disposed;

    public bool IsZip64Archive { get; }
    public IReadOnlyList<Zip64EntryInfo> Entries => entryList.AsReadOnly();

    private StreamingZip64Reader(Stream source, Zip64ReadOptions options, bool leaveOpen)
    {
        this.source = source;
        this.options = options;
        this.leaveOpen = leaveOpen;
        var names = new ZipEntryNames(options.AllowGbkEncoding ? PackageEntryNameEncoding.Gbk : PackageEntryNameEncoding.Default);

        var len = source.Length;
        if (len < 22) throw new InvalidDataException("Stream too small to be a ZIP/ZIP64 archive.");

        var tailLen = (int)Math.Min(len, 22 + ushort.MaxValue);
        var tail = new byte[tailLen];
        source.Position = len - tailLen;
        ReadExactly(source, tail);

        var eocdRel = -1;
        for (var i = tailLen - 22; i >= 0; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i)) == EocdSig) { eocdRel = i; break; }
        }
        if (eocdRel < 0) throw new InvalidDataException("Missing ZIP EOCD signature.");

        var eocdPos = len - tailLen + eocdRel;
        var eocdSpan = tail.AsSpan(eocdRel);
        if (eocdRel + 22 + BinaryPrimitives.ReadUInt16LittleEndian(eocdSpan[20..]) != tailLen)
            throw new InvalidDataException("Invalid ZIP EOCD comment length or trailing bytes.");

        long totalEntries = BinaryPrimitives.ReadUInt16LittleEndian(eocdSpan[10..]);
        long cdSize = BinaryPrimitives.ReadUInt32LittleEndian(eocdSpan[12..]);
        long cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(eocdSpan[16..]);

        if (totalEntries == ushort.MaxValue || cdSize == uint.MaxValue || cdOffset == uint.MaxValue ||
            (eocdRel >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(eocdRel - 20)) == Zip64LocSig))
        {
            if (eocdRel < 20) throw new InvalidDataException("Missing ZIP64 EOCD Locator.");
            var locSpan = tail.AsSpan(eocdRel - 20, 20);
            if (BinaryPrimitives.ReadUInt32LittleEndian(locSpan) != Zip64LocSig)
                throw new InvalidDataException("Invalid ZIP64 EOCD Locator signature.");
            var z64EocdOff = (long)BinaryPrimitives.ReadUInt64LittleEndian(locSpan[8..]);
            if (z64EocdOff < 0 || z64EocdOff + 56 > eocdPos)
                throw new InvalidDataException("Invalid ZIP64 EOCD offset.");

            var z64Buf = new byte[56];
            source.Position = z64EocdOff;
            ReadExactly(source, z64Buf);
            if (BinaryPrimitives.ReadUInt32LittleEndian(z64Buf) != Zip64EocdSig)
                throw new InvalidDataException("Invalid ZIP64 EOCD signature.");
            totalEntries = (long)BinaryPrimitives.ReadUInt64LittleEndian(z64Buf.AsSpan(32));
            cdSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(z64Buf.AsSpan(40));
            cdOffset = (long)BinaryPrimitives.ReadUInt64LittleEndian(z64Buf.AsSpan(48));
            IsZip64Archive = true;
        }

        if (totalEntries < 0 || totalEntries > options.MaxEntries)
            throw new InvalidDataException($"ZIP64 entry count ({totalEntries}) exceeds limit ({options.MaxEntries}).");
        if (cdOffset < 0 || cdSize < 0 || cdOffset + cdSize > len)
            throw new InvalidDataException("Invalid ZIP64 Central Directory bounds.");

        source.Position = cdOffset;
        long totalUncompressed = 0;
        var cdHdr = new byte[46];
        for (long i = 0; i < totalEntries; i++)
        {
            ReadExactly(source, cdHdr);
            if (BinaryPrimitives.ReadUInt32LittleEndian(cdHdr) != CdhSig)
                throw new InvalidDataException("Invalid Central Directory entry signature.");
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(cdHdr.AsSpan(8));
            var method = BinaryPrimitives.ReadUInt16LittleEndian(cdHdr.AsSpan(10));
            var crc = BinaryPrimitives.ReadUInt32LittleEndian(cdHdr.AsSpan(16));
            long compSize = BinaryPrimitives.ReadUInt32LittleEndian(cdHdr.AsSpan(20));
            long uncompSize = BinaryPrimitives.ReadUInt32LittleEndian(cdHdr.AsSpan(24));
            var nameLen = BinaryPrimitives.ReadUInt16LittleEndian(cdHdr.AsSpan(28));
            var extraLen = BinaryPrimitives.ReadUInt16LittleEndian(cdHdr.AsSpan(30));
            var commentLen = BinaryPrimitives.ReadUInt16LittleEndian(cdHdr.AsSpan(32));
            long localOff = BinaryPrimitives.ReadUInt32LittleEndian(cdHdr.AsSpan(42));

            var nameBytes = new byte[nameLen];
            if (nameLen > 0) ReadExactly(source, nameBytes);
            var extraBytes = new byte[extraLen];
            if (extraLen > 0) ReadExactly(source, extraBytes);
            if (commentLen > 0) source.Seek(commentLen, SeekOrigin.Current);

            var rawName = names.Decode(nameBytes, flags);
            var isZip64 = false;
            for (var at = 0; at + 4 <= extraBytes.Length;)
            {
                var id = BinaryPrimitives.ReadUInt16LittleEndian(extraBytes.AsSpan(at));
                var sz = BinaryPrimitives.ReadUInt16LittleEndian(extraBytes.AsSpan(at + 2));
                at += 4;
                if (at + sz > extraBytes.Length) throw new InvalidDataException("Truncated ZIP64 extra field.");
                if (id == 0x0001)
                {
                    isZip64 = true;
                    var eo = at;
                    if (uncompSize == uint.MaxValue && eo + 8 <= at + sz) { uncompSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(extraBytes.AsSpan(eo)); eo += 8; }
                    if (compSize == uint.MaxValue && eo + 8 <= at + sz) { compSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(extraBytes.AsSpan(eo)); eo += 8; }
                    if (localOff == uint.MaxValue && eo + 8 <= at + sz) { localOff = (long)BinaryPrimitives.ReadUInt64LittleEndian(extraBytes.AsSpan(eo)); }
                }
                at += sz;
            }

            if (rawName.EndsWith('/')) continue;
            var canonical = PackagePath.ValidateEntryName(rawName);
            if (entryMap.ContainsKey(canonical))
                throw new InvalidDataException($"Duplicate ZIP64 entry: {canonical}");
            if (uncompSize < 0 || compSize < 0 || uncompSize > options.MaxUncompressedBytes - totalUncompressed)
                throw new InvalidDataException($"ZIP64 aggregate uncompressed size exceeds limit ({options.MaxUncompressedBytes}).");
            if (compSize > 0 && uncompSize > compSize * options.MaxCompressionRatio && uncompSize > 1024 * 1024)
                throw new InvalidDataException($"ZIP64 entry '{canonical}' exceeds max compression ratio ({options.MaxCompressionRatio}x).");
            totalUncompressed += uncompSize;

            var info = new Zip64EntryInfo(canonical, compSize, uncompSize, crc, method, localOff, isZip64);
            entryMap.Add(canonical, info);
            entryList.Add(info);
        }
    }

    public static StreamingZip64Reader Open(Stream source, Zip64ReadOptions? options = null, bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("StreamingZip64Reader requires a readable, seekable stream.", nameof(source));
        return new StreamingZip64Reader(source, options ?? new Zip64ReadOptions(), leaveOpen);
    }

    public static StreamingZip64Reader Open(string path, Zip64ReadOptions? options = null)
        => Open(File.OpenRead(path), options, leaveOpen: false);

    public Zip64EntryInfo GetEntry(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return entryMap.TryGetValue(name, out var info) ? info : throw new FileNotFoundException($"Entry not found: {name}");
    }

    /// <summary>Opens a bounded streaming reader for one entry with live decompression-bomb and CRC-32 validation.</summary>
    public Stream OpenEntryStream(string name)
    {
        var info = GetEntry(name);
        source.Position = info.LocalHeaderOffset;
        var lfh = new byte[30];
        ReadExactly(source, lfh);
        if (BinaryPrimitives.ReadUInt32LittleEndian(lfh) != LfhSig)
            throw new InvalidDataException($"Invalid Local File Header for '{name}'.");
        var nameLen = BinaryPrimitives.ReadUInt16LittleEndian(lfh.AsSpan(26));
        var extraLen = BinaryPrimitives.ReadUInt16LittleEndian(lfh.AsSpan(28));
        source.Seek(nameLen + extraLen, SeekOrigin.Current);

        var slice = new BoundedSliceStream(source, info.CompressedSize);
        Stream raw = info.CompressionMethod switch
        {
            0 => slice,
            8 => new DeflateStream(slice, CompressionMode.Decompress, leaveOpen: false),
            _ => throw new NotSupportedException($"Unsupported ZIP64 compression method {info.CompressionMethod}.")
        };
        return new VerifyingReadStream(raw, info, options.MaxCompressionRatio);
    }

    public byte[] ComputeEntrySha256(string name)
    {
        using var s = OpenEntryStream(name);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buf = new byte[64 * 1024];
        int read;
        while ((read = s.Read(buf, 0, buf.Length)) > 0)
            sha.AppendData(buf, 0, read);
        return sha.GetHashAndReset();
    }

    private static void ReadExactly(Stream s, Span<byte> buffer)
    {
        while (buffer.Length > 0)
        {
            var n = s.Read(buffer);
            if (n == 0) throw new EndOfStreamException("Unexpected EOF in ZIP64 archive.");
            buffer = buffer[n..];
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (!leaveOpen) source.Dispose();
    }

    private sealed class BoundedSliceStream(Stream inner, long length) : Stream
    {
        private readonly long totalLength = length;
        private long remaining = length;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => totalLength;
        public override long Position { get => totalLength - remaining; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (remaining <= 0) return 0;
            var toRead = (int)Math.Min(count, remaining);
            var n = inner.Read(buffer, offset, toRead);
            remaining -= n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class VerifyingReadStream(Stream inner, Zip64EntryInfo info, double maxRatio) : Stream
    {
        private uint crc = 0xFFFFFFFFu;
        private long readTotal;
        private bool verified;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => info.UncompressedSize;
        public override long Position { get => readTotal; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = inner.Read(buffer, offset, count);
            if (n > 0)
            {
                readTotal += n;
                if (readTotal > info.UncompressedSize)
                    throw new InvalidDataException($"ZIP64 entry '{info.Name}' decompressed past declared size.");
                if (info.CompressedSize > 0 && readTotal > info.CompressedSize * maxRatio && readTotal > 1024 * 1024)
                    throw new InvalidDataException($"ZIP64 entry '{info.Name}' triggered live zip-bomb guard.");
                crc = Zip64Crc32.Update(crc, buffer.AsSpan(offset, n));
            }
            else if (!verified)
            {
                verified = true;
                var actual = crc ^ 0xFFFFFFFFu;
                if (actual != info.Crc32)
                    throw new InvalidDataException($"ZIP64 CRC-32 mismatch for '{info.Name}'.");
            }
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}

internal static class Zip64Crc32
{
    private static readonly uint[] Table = BuildTable();
    private static uint[] BuildTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[i] = c;
        }
        return t;
    }
    internal static uint Update(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data) crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
