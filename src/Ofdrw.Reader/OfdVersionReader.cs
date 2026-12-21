using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

/// <summary>Summary entry for a declared historical version inside <c>OFD.xml</c> <c>DocBody/Versions</c>.</summary>
public sealed record OfdVersionEntry(
    string Id,
    int Index,
    bool Current,
    string BaseLoc,
    OfdDocVersion Manifest);

/// <summary>Historical version snapshot reader mirroring GB/T 33190-2016 §18 (<c>Versions</c> / <c>DocVersion.xml</c>).</summary>
public static class OfdVersionReader
{
    /// <summary>Lists all declared versions and parses their <c>DocVersion.xml</c> manifests.</summary>
    public static IReadOnlyList<OfdVersionEntry> ListVersions(OfdReader reader, int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var ofdRoot = reader.ReadXmlPart("OFD.xml").Root
            ?? throw new InvalidDataException("Missing OFD.xml root.");
        var bodies = ofdRoot.Elements(OfdXml.Namespace + "DocBody").ToArray();
        if (documentIndex < 0 || documentIndex >= bodies.Length)
            throw new ArgumentOutOfRangeException(nameof(documentIndex));

        var versionsEl = bodies[documentIndex].Element(OfdXml.Namespace + "Versions");
        if (versionsEl is null) return Array.Empty<OfdVersionEntry>();

        var result = new List<OfdVersionEntry>();
        foreach (var vEl in versionsEl.Elements(OfdXml.Namespace + "Version"))
        {
            var id = vEl.RequireAttribute("ID");
            var idx = int.TryParse((string?)vEl.Attribute("Index"), out var n) ? n : result.Count;
            var current = string.Equals((string?)vEl.Attribute("Current"), "true", StringComparison.OrdinalIgnoreCase);
            var baseLoc = vEl.RequireAttribute("BaseLoc");
            var normLoc = PackagePath.Resolve("", baseLoc.TrimStart('/'));
            var manifest = OfdDocVersion.Parse(reader.ReadXmlPart(normLoc));
            result.Add(new OfdVersionEntry(id, idx, current, baseLoc, manifest));
        }
        return result.AsReadOnly();
    }

    /// <summary>Reads the parsed <see cref="OfdDocument"/> referenced by a specific historical version ID.</summary>
    public static OfdDocument ReadVersionDocument(OfdReader reader, string versionId, int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var entry = ListVersions(reader, documentIndex).FirstOrDefault(v => v.Id == versionId)
            ?? throw new KeyNotFoundException($"OFD version '{versionId}' not found.");
        var docPart = PackagePath.Resolve("", entry.Manifest.DocRoot.TrimStart('/'));
        return OfdDocument.Parse(reader.ReadXmlPart(docPart));
    }
}
