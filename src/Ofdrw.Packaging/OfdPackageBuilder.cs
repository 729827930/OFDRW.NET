using System.IO.Compression;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Packaging;

/// <summary>Creates ZIP packages from named XML/binary parts with deterministic entry timestamps.</summary>
public sealed partial class OfdPackageBuilder
{
    private readonly SortedDictionary<string, byte[]> parts = new(StringComparer.Ordinal);

    /// <summary>When true, orders ZIP entries for fast linearized reading (OFD.xml, Document.xml, common resources, Page_0, ...).</summary>
    public bool LinearizeEntries { get; set; }

    public OfdPackageBuilder AddPart(string name, ReadOnlySpan<byte> content)
    {
        EnsureDraftMutable();
        var canonical = PackagePath.ValidateEntryName(name);
        if (!parts.TryAdd(canonical, content.ToArray())) throw new InvalidOperationException($"Part already exists: {canonical}.");
        return this;
    }

    public OfdPackageBuilder AddXml(string name, XDocument document)
    {EnsureDraftMutable();return AddPart(name, OfdXml.Serialize(document));}

    /// <summary>Computes a linearized sort key (rank, subIndex, subOrder) per GB/T 48666-2026 §6.1.3.</summary>
    public static (int Rank, int PageIndex, int SubOrder) GetLinearizationKey(string entryName)
    {
        var n = entryName.Replace('\\', '/').TrimStart('/');
        if (string.Equals(n, "OFD.xml", StringComparison.Ordinal)) return (0, 0, 0);
        if (string.Equals(n, "Doc_0/Document.xml", StringComparison.Ordinal)) return (1, 0, 0);
        if (string.Equals(n, "Doc_0/PublicRes.xml", StringComparison.Ordinal)) return (2, 0, 0);
        if (string.Equals(n, "Doc_0/DocumentRes.xml", StringComparison.Ordinal)) return (3, 0, 0);
        if (n.StartsWith("Doc_0/Pages/Page_", StringComparison.Ordinal))
        {
            var rest = n.AsSpan("Doc_0/Pages/Page_".Length);
            var slash = rest.IndexOf('/');
            var idxSpan = slash >= 0 ? rest[..slash] : rest;
            var pageIdx = int.TryParse(idxSpan, out var parsed) ? parsed : int.MaxValue;
            var file = slash >= 0 ? rest[(slash + 1)..] : ReadOnlySpan<char>.Empty;
            var sub = file.EndsWith("PageRes.xml", StringComparison.Ordinal) ? 0
                : file.EndsWith("Content.xml", StringComparison.Ordinal) ? 1
                : 2;
            return (4, pageIdx, sub);
        }
        if (n.StartsWith("Doc_0/Res/", StringComparison.Ordinal)) return (5, 0, 0);
        if (n.StartsWith("Doc_0/Temps/", StringComparison.Ordinal)) return (6, 0, 0);
        if (n.StartsWith("Doc_0/Tags/", StringComparison.Ordinal)) return (7, 0, 0);
        if (n.StartsWith("Doc_0/Attachs/", StringComparison.Ordinal)) return (8, 0, 0);
        if (n.StartsWith("Doc_0/Annots/", StringComparison.Ordinal)) return (9, 0, 0);
        if (n.StartsWith("Doc_0/Signs/", StringComparison.Ordinal)) return (10, 0, 0);
        return (11, 0, 0);
    }

    /// <summary>Returns entry names ordered per GB/T 48666-2026 §6.1.3 linearization order.</summary>
    public static IReadOnlyList<string> OrderEntriesLinearly(IEnumerable<string> entryNames)
    {
        ArgumentNullException.ThrowIfNull(entryNames);
        return entryNames
            .OrderBy(n => GetLinearizationKey(n).Rank)
            .ThenBy(n => GetLinearizationKey(n).PageIndex)
            .ThenBy(n => GetLinearizationKey(n).SubOrder)
            .ThenBy(n => n, StringComparer.Ordinal)
            .ToArray();
    }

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
                var orderedNames = LinearizeEntries ? OrderEntriesLinearly(parts.Keys) : (IEnumerable<string>)parts.Keys;
                foreach (var name in orderedNames)
                {
                    var bytes = parts[name];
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
