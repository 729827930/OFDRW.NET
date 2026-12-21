using System.IO.Compression;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Packaging;

public sealed record PackageLimits
{
    /// <summary>Explicit legacy ZIP name interpretation. No auto-detection; UTF8-flagged names retain UTF8.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public PackageEntryNameEncoding EntryNameEncoding {get;init;}
    public long MaxArchiveBytes { get; init; } = 100 * 1024 * 1024;
    public long MaxEntryBytes { get; init; } = 64 * 1024 * 1024;
    public long MaxTotalUncompressedBytes { get; init; } = 256 * 1024 * 1024;
    public int MaxEntries { get; init; } = 10_000;
    public long MaxXmlCharacters { get; init; } = OfdXml.DefaultMaxCharacters;
    public int MaxXmlDepth { get; init; } = OfdXml.DefaultMaxDepth;

    internal void Validate()
    {
        if(!Enum.IsDefined(EntryNameEncoding))throw new ArgumentOutOfRangeException(nameof(EntryNameEncoding));
        if (MaxArchiveBytes <= 0 || MaxEntryBytes <= 0 || MaxTotalUncompressedBytes <= 0 || MaxEntries <= 0 || MaxXmlCharacters <= 0 || MaxXmlDepth <= 0)
            throw new ArgumentOutOfRangeException(nameof(PackageLimits), "All package limits must be positive.");
    }
}

/// <summary>Bounded ZIP-backed package. Reads parts without extracting any files.</summary>
public sealed partial class OfdPackage : IDisposable
{
    private readonly ZipArchive archive;
    private readonly MemoryStream source;
    private readonly Dictionary<string, ZipArchiveEntry> entries = new(StringComparer.Ordinal);
    private readonly PackageLimits limits;
    private readonly ZipEntryNames entryNames;
    private readonly Dictionary<ZipArchiveEntry, string>? decodedEntryNames;
    private bool disposed;

    private OfdPackage(MemoryStream source, PackageLimits limits)
    {
        this.limits = limits;
        this.source = source;
        entryNames=new(limits.EntryNameEncoding);
        ZipDirectoryGuard.Validate(source, limits.MaxEntries, entryNames, out var decodedList);
        archive = entryNames.ArchiveEncoding is{}encoding?new ZipArchive(source,ZipArchiveMode.Read,leaveOpen:false,entryNameEncoding:encoding):new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: false);
        try
        {
            if (archive.Entries.Count > limits.MaxEntries) throw new InvalidDataException("ZIP entry count limit exceeded.");
            if (decodedList is not null)
            {
                if (decodedList.Count != archive.Entries.Count)
                    throw new InvalidDataException("ZIP central directory entry count mismatch.");
                decodedEntryNames = new Dictionary<ZipArchiveEntry, string>(archive.Entries.Count);
                for (var i = 0; i < archive.Entries.Count; i++)
                    decodedEntryNames[archive.Entries[i]] = decodedList[i];
            }
            long total = 0;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                var rawFullName = decodedEntryNames is not null ? decodedEntryNames[entry] : entry.FullName;
                var directory = rawFullName.EndsWith('/');
                var name = PackagePath.ValidateEntryName(directory ? rawFullName[..^1] : rawFullName);
                if (!names.Add(name)) throw new InvalidDataException($"Duplicate ZIP entry: {name}.");
                if (entry.Length > limits.MaxEntryBytes) throw new InvalidDataException($"ZIP entry size limit exceeded: {name}.");
                if (entry.Length > limits.MaxTotalUncompressedBytes - total) throw new InvalidDataException("ZIP total uncompressed size limit exceeded.");
                total += entry.Length;
                if (!directory) entries.Add(name, entry);
            }
        }
        catch { archive.Dispose(); throw; }
    }

    public static OfdPackage Open(string path, PackageLimits? limits = null)
    {
        using var stream = File.OpenRead(path);
        return Open(stream, limits);
    }

    /// <summary>Copies the input with a size bound. The caller retains stream ownership by default.</summary>
    public static OfdPackage Open(Stream stream, PackageLimits? limits = null, bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var effective = limits ?? new PackageLimits();
        effective.Validate();
        var buffer = new MemoryStream();
        try
        {
            CopyBounded(stream, buffer, effective.MaxArchiveBytes);
            buffer.Position = 0;
            return new OfdPackage(buffer, effective);
        }
        catch { buffer.Dispose(); throw; }
        finally { if (!leaveOpen) stream.Dispose(); }
    }

    public IReadOnlyList<string> Parts
    {
        get { EnsureOpen(); return Array.AsReadOnly(entries.Keys.Order(StringComparer.Ordinal).ToArray()); }
    }

    public bool Contains(string location) { EnsureOpen(); return entries.ContainsKey(PackagePath.Resolve("", location)); }

    public byte[] ReadPart(string location)=>ReadPart(location,limits.MaxEntryBytes);
    /// <summary>Validated central-directory uncompressed length for reserving budgets; ReadPart still validates actual output length.</summary>
    public long GetPartLength(string location)
    {
        ObjectDisposedException.ThrowIf(disposed,this);var name=PackagePath.Resolve("",location);
        return entries.TryGetValue(name,out var entry)?entry.Length:throw new FileNotFoundException("OFD package part not found.",name);
    }

    /// <summary>Applies a caller's remaining budget before opening/decompressing a part.</summary>
    public byte[] ReadPart(string location,long maxBytes)
    {
        EnsureOpen();
        if(maxBytes<0)throw new ArgumentOutOfRangeException(nameof(maxBytes));
        var name = PackagePath.Resolve("", location);
        if (!entries.TryGetValue(name, out var entry)) throw new FileNotFoundException($"Missing package part: {name}.", name);
        var bound=Math.Min(maxBytes,limits.MaxEntryBytes);if(entry.Length>bound)throw new InvalidDataException("Part exceeds caller's remaining byte budget.");
        using var input = CheckedPayloadStream(entry);
        using var output = new MemoryStream();
        CopyBounded(input, output, entry.Length);
        if (output.Length != entry.Length) throw new InvalidDataException($"ZIP entry length mismatch: {name}.");
        var bytes=output.ToArray();
        if(Crc32(bytes)!=entry.Crc32)throw new InvalidDataException($"ZIP entry CRC-32 mismatch: {name}.");
        return bytes;
    }

    // ZIP CRC detects accidental/corrupt content; it is not authentication. BCL decompression/length
    // checks alone accept stale CRCs for both STORED and DEFLATED entries. Original managed table.
    private static readonly uint[] CrcTable=CreateCrcTable();
    private static uint[] CreateCrcTable()
    {var table=new uint[256];for(uint i=0;i<256;i++){var value=i;for(var bit=0;bit<8;bit++)value=(value&1)!=0?0xedb88320u^(value>>1):value>>1;table[i]=value;}return table;}
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {var crc=uint.MaxValue;foreach(var value in bytes)crc=CrcTable[(crc^value)&255]^(crc>>8);return~crc;}

    public XDocument ReadXml(string location)
    {
        using var stream = new MemoryStream(ReadPart(location), writable: false);
        return OfdXml.Load(stream, limits.MaxXmlCharacters, limits.MaxXmlDepth);
    }

    internal static void CopyBounded(Stream input, Stream output, long limit)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            if (read > limit - total) throw new InvalidDataException("Stream size limit exceeded.");
            output.Write(buffer, 0, read);
            total += read;
        }
    }

    private void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        archive.Dispose();
    }
}
