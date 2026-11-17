using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public sealed record ArchiveNormalizationOptions(
    bool EnsureDocTypeOfdA = true,
    bool PruneOrphans = false,
    bool RemovePermissions = false);

public sealed record ArchiveNormalizationResult(
    byte[] PackageBytes,
    ArchivePreflightReport BeforeReport,
    ArchivePreflightReport AfterReport,
    IReadOnlyList<string> AppliedActions);

/// <summary>Bounded non-cryptographic OFD archive normalizer addressing pinpointed
/// OfdArchivePreflight metadata/orphan issues (DocType="OFD-A", optional Permissions stripping,
/// optional REFERENCE_CLOSURE orphan pruning, deterministic PortableZip repack).
/// Refuses signed OFDs because rewriting parts invalidates existing signatures.</summary>
public static class OfdArchiveNormalizer
{
    private const long MaxPartCopyBytes = 64 * 1024 * 1024;

    public static ArchiveNormalizationResult Normalize(
        ReadOnlySpan<byte> sourceBytes,
        ArchiveNormalizationOptions? options = null,
        ArchiveCheckLimits? limits = null,
        PackageLimits? packageLimits = null)
    {
        options ??= new ArchiveNormalizationOptions();
        limits ??= new ArchiveCheckLimits();

        using var reader = OfdReader.Open(new MemoryStream(sourceBytes.ToArray()), packageLimits);
        var ofdDoc = reader.ReadXmlPart("OFD.xml");
        var root = ofdDoc.Root ?? throw new InvalidDataException("Missing OFD.xml root.");
        if (root.Name != OfdXml.Namespace + "OFD")
            throw new NotSupportedException("Archive normalization requires standard OFD namespace root.");

        var bodies = root.Elements(OfdXml.Namespace + "DocBody").ToArray();
        if (bodies.Length is < 1 or > 64)
            throw new InvalidDataException("Archive normalization requires 1..64 declared DocBody elements.");
        if (bodies.Any(b => b.Element(OfdXml.Namespace + "Signatures") != null))
            throw new NotSupportedException("Archive normalization refuses signed OFD packages because rewriting parts invalidates signatures.");

        var beforeReport = OfdArchivePreflight.Check(reader, limits: limits);
        var actions = new List<string>();
        var docRoot = bodies[0].Element(OfdXml.Namespace + "DocRoot")?.Value;
        if (string.IsNullOrWhiteSpace(docRoot))
            throw new InvalidDataException("Default DocBody missing DocRoot.");
        var normalizedDocRoot = PackagePath.Resolve("", docRoot.TrimStart('/'));

        var modifiedParts = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        if (options.EnsureDocTypeOfdA)
        {
            var docTypeAttr = root.Attribute("DocType")?.Value;
            if (!string.Equals(docTypeAttr, "OFD-A", StringComparison.Ordinal))
            {
                root.SetAttributeValue("DocType", "OFD-A");
                modifiedParts["OFD.xml"] = OfdXml.Serialize(ofdDoc);
                actions.Add("Set OFD/@DocType=OFD-A");
            }
        }

        if (options.RemovePermissions)
        {
            var docXml = reader.ReadXmlPart(normalizedDocRoot);
            var perms = docXml.Root?.Elements(OfdXml.Namespace + "Permissions").ToArray();
            if (perms is { Length: > 0 })
            {
                foreach (var p in perms) p.Remove();
                modifiedParts[normalizedDocRoot] = OfdXml.Serialize(docXml);
                actions.Add($"Removed Permissions from {normalizedDocRoot}");
            }
        }

        var orphanSet = new HashSet<string>(StringComparer.Ordinal);
        if (options.PruneOrphans)
        {
            var closure = beforeReport.Rules.FirstOrDefault(r => r.Rule == "REFERENCE_CLOSURE");
            if (closure != null)
            {
                foreach (var issue in closure.Issues)
                {
                    if (issue.Severity == ArchiveIssueSeverity.Warn &&
                        !string.IsNullOrWhiteSpace(issue.Location) &&
                        !string.Equals(issue.Location, "OFD.xml", StringComparison.Ordinal))
                    {
                        var normLoc = PackagePath.Resolve("", issue.Location.TrimStart('/'));
                        if (!modifiedParts.ContainsKey(normLoc))
                            orphanSet.Add(normLoc);
                    }
                }
            }
            if (orphanSet.Count > 0)
                actions.Add($"Pruned {orphanSet.Count} unreferenced orphan part(s)");
        }

        var builder = new OfdPackageBuilder();
        foreach (var part in reader.Parts)
        {
            if (orphanSet.Contains(part)) continue;
            var payload = modifiedParts.TryGetValue(part, out var updated)
                ? updated
                : reader.ReadPart(part, MaxPartCopyBytes);
            builder.AddPart(part, payload);
        }

        using var outMs = new MemoryStream();
        builder.Write(outMs);
        var normalizedBytes = outMs.ToArray();
        if (actions.Count == 0)
            actions.Add("Repacked deterministically via PortableZip");

        using var afterReader = OfdReader.Open(new MemoryStream(normalizedBytes), packageLimits);
        var afterReport = OfdArchivePreflight.Check(afterReader, limits: limits);
        return new ArchiveNormalizationResult(normalizedBytes, beforeReport, afterReport, Array.AsReadOnly(actions.ToArray()));
    }

    public static ArchiveNormalizationResult NormalizeFile(
        string inputPath,
        string outputPath,
        ArchiveNormalizationOptions? options = null,
        ArchiveCheckLimits? limits = null,
        PackageLimits? packageLimits = null,
        bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(inputPath)) throw new ArgumentException("Input path required.", nameof(inputPath));
        if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Output path required.", nameof(outputPath));
        var dest = Path.GetFullPath(outputPath);
        if (!overwrite && (File.Exists(dest) || Directory.Exists(dest)))
            throw new IOException("Normalized archive output target already exists.");
        var srcBytes = File.ReadAllBytes(inputPath);
        var result = Normalize(srcBytes, options, limits, packageLimits);
        var tmp = Path.Combine(Path.GetDirectoryName(dest)!, $".{Path.GetFileName(dest)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(tmp, result.PackageBytes);
            if (overwrite && File.Exists(dest))
                File.Replace(tmp, dest, null);
            else
                File.Move(tmp, dest);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        return result;
    }
}
