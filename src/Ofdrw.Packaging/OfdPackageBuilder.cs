using System.IO.Compression;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Packaging;

/// <summary>Creates ZIP packages from named XML/binary parts with deterministic entry timestamps.</summary>
public sealed partial class OfdPackageBuilder
{
    private readonly SortedDictionary<string, byte[]> parts = new(StringComparer.Ordinal);

    public OfdPackageBuilder AddPart(string name, ReadOnlySpan<byte> content)
    {
        EnsureDraftMutable();
        var canonical = PackagePath.ValidateEntryName(name);
        if (!parts.TryAdd(canonical, content.ToArray())) throw new InvalidOperationException($"Part already exists: {canonical}.");
        return this;
    }

    public OfdPackageBuilder AddXml(string name, XDocument document)
    {EnsureDraftMutable();return AddPart(name, OfdXml.Serialize(document));}

    /// <summary>Writes all parts as a deterministic classic ZIP. The archive is completed in memory and its
    /// central-directory metadata is made host independent before any bytes reach the caller.</summary>
    public void Write(Stream output, bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(output);
        try
        {
            using var buffer = new MemoryStream();
            using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            {
                foreach (var (name, bytes) in parts)
                {
                    var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                    entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using var target = entry.Open();
                    target.Write(bytes);
                }
            }
            output.Write(PortableZip.Normalize(buffer.ToArray()));
        }
        finally { if (!leaveOpen) output.Dispose(); }
    }

    /// <summary>Completes a sibling temporary file before replacing the destination.</summary>
    public void Write(string path, bool overwrite = false)
    {
        var destination = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(destination)!;
        var temporary = Path.Combine(parent, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { created = true; Write(stream); }
            File.Move(temporary, destination, overwrite);
        }
        finally { if (created && File.Exists(temporary)) File.Delete(temporary); }
    }
}
