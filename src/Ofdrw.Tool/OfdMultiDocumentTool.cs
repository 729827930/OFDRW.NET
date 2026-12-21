using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

/// <summary>
/// Multi-document OFD package helper supporting <c>Doc_0</c>, <c>Doc_1</c>, ..., <c>Doc_N</c>
/// isolation (separate <c>DocID</c>, resources, pages, and metadata per <c>DocBody</c>).
/// Refuses signed inputs by default.
/// </summary>
public static class OfdMultiDocumentTool
{
    /// <summary>Returns the number of <c>DocBody</c> documents inside an OFD package.</summary>
    public static int GetDocumentCount(byte[] ofdBytes)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false), leaveOpen: false);
        return OfdRoot.Parse(pkg.ReadXml("OFD.xml")).Documents.Count;
    }

    /// <summary>Combines multiple unsigned single- or multi-document OFD packages into one multi-document OFD package.</summary>
    public static byte[] CombineAsMultiDocument(IReadOnlyList<byte[]> ofdPackages)
    {
        ArgumentNullException.ThrowIfNull(ofdPackages);
        if (ofdPackages.Count == 0) throw new ArgumentException("At least one OFD package is required.", nameof(ofdPackages));

        var builder = new OfdPackageBuilder();
        var docBodies = new List<XElement>();
        var nextDocIndex = 0;

        foreach (var bytes in ofdPackages)
        {
            ArgumentNullException.ThrowIfNull(bytes);
            using var pkg = OfdPackage.Open(new MemoryStream(bytes, writable: false), leaveOpen: false);
            var root = OfdRoot.Parse(pkg.ReadXml("OFD.xml"));
            if (root.Documents.Any(d => !string.IsNullOrWhiteSpace(d.Signatures)) ||
                pkg.Parts.Any(p => p.EndsWith("Signatures.xml", StringComparison.OrdinalIgnoreCase)))
                throw new NotSupportedException("Multi-document combination refuses signed OFD packages.");

            var rawRoot = pkg.ReadXml("OFD.xml").Root!;
            var rawBodies = rawRoot.Elements(OfdXml.Namespace + "DocBody").ToArray();
            for (var i = 0; i < root.Documents.Count; i++)
            {
                var docMeta = root.Documents[i];
                var oldDocRoot = PackagePath.Resolve("", docMeta.DocumentRoot.TrimStart('/'));
                var oldDir = PackagePath.Directory(oldDocRoot);
                var oldPrefix = string.IsNullOrEmpty(oldDir) ? "" : oldDir + "/";
                var docFileName = string.IsNullOrEmpty(oldDir) ? oldDocRoot : oldDocRoot[(oldDir.Length + 1)..];
                var newDir = $"Doc_{nextDocIndex++}";

                foreach (var part in pkg.Parts)
                {
                    if (part == "OFD.xml") continue;
                    if (!string.IsNullOrEmpty(oldPrefix) && !part.StartsWith(oldPrefix, StringComparison.Ordinal))
                        continue;
                    // For rooted single-doc packages, skip parts belonging to other Doc_k folders.
                    if (string.IsNullOrEmpty(oldPrefix) && part.StartsWith("Doc_", StringComparison.Ordinal))
                        continue;
                    var rel = string.IsNullOrEmpty(oldPrefix) ? part : part[oldPrefix.Length..];
                    builder.AddPart($"{newDir}/{rel}", pkg.ReadPart(part));
                }

                var newBody = new XElement(rawBodies[i]);
                var docRootEl = newBody.Element(OfdXml.Namespace + "DocRoot")!;
                docRootEl.Value = $"{newDir}/{docFileName}";
                var docInfo = newBody.Element(OfdXml.Namespace + "DocInfo");
                if (docInfo is null)
                {
                    docInfo = OfdXml.Element("DocInfo");
                    newBody.AddFirst(docInfo);
                }
                var docIdEl = docInfo.Element(OfdXml.Namespace + "DocID");
                if (docIdEl is null)
                    docInfo.AddFirst(OfdXml.Element("DocID", Guid.NewGuid().ToString("N")));
                else if (string.IsNullOrWhiteSpace(docIdEl.Value))
                    docIdEl.Value = Guid.NewGuid().ToString("N");
                // Ensure unique DocID across combined documents.
                if (docBodies.Any(b => b.Element(OfdXml.Namespace + "DocInfo")?.Element(OfdXml.Namespace + "DocID")?.Value == docIdEl?.Value))
                    docInfo.Element(OfdXml.Namespace + "DocID")!.Value = Guid.NewGuid().ToString("N");

                docBodies.Add(newBody);
            }
        }

        var ofdRoot = OfdXml.Element("OFD",
            new XAttribute("Version", "1.1"),
            new XAttribute("DocType", "OFD"),
            docBodies);
        builder.AddXml("OFD.xml", OfdXml.Document(ofdRoot));
        using var ms = new MemoryStream();
        builder.Write(ms);
        return ms.ToArray();
    }

    /// <summary>Appends an unsigned OFD document as a new isolated <c>Doc_k</c> entry inside <paramref name="baseOfdBytes"/>.</summary>
    public static byte[] AppendDocument(byte[] baseOfdBytes, byte[] additionalOfdBytes)
        => CombineAsMultiDocument([baseOfdBytes, additionalOfdBytes]);

    /// <summary>Splits a multi-document OFD package into standalone single-document OFD byte arrays (each rooted at <c>Doc_0/</c>).</summary>
    public static IReadOnlyList<byte[]> SplitDocuments(byte[] multiDocOfdBytes)
    {
        ArgumentNullException.ThrowIfNull(multiDocOfdBytes);
        using var pkg = OfdPackage.Open(new MemoryStream(multiDocOfdBytes, writable: false), leaveOpen: false);
        var root = OfdRoot.Parse(pkg.ReadXml("OFD.xml"));
        var rawBodies = pkg.ReadXml("OFD.xml").Root!.Elements(OfdXml.Namespace + "DocBody").ToArray();
        var results = new List<byte[]>(root.Documents.Count);

        for (var i = 0; i < root.Documents.Count; i++)
        {
            var docMeta = root.Documents[i];
            var oldDocRoot = PackagePath.Resolve("", docMeta.DocumentRoot.TrimStart('/'));
            var oldDir = PackagePath.Directory(oldDocRoot);
            var oldPrefix = string.IsNullOrEmpty(oldDir) ? "" : oldDir + "/";
            var docFileName = string.IsNullOrEmpty(oldDir) ? oldDocRoot : oldDocRoot[(oldDir.Length + 1)..];

            var single = new OfdPackageBuilder();
            foreach (var part in pkg.Parts)
            {
                if (part == "OFD.xml") continue;
                if (!string.IsNullOrEmpty(oldPrefix))
                {
                    if (!part.StartsWith(oldPrefix, StringComparison.Ordinal)) continue;
                    single.AddPart($"Doc_0/{part[oldPrefix.Length..]}", pkg.ReadPart(part));
                }
                else
                {
                    if (part.StartsWith("Doc_", StringComparison.Ordinal)) continue;
                    single.AddPart($"Doc_0/{part}", pkg.ReadPart(part));
                }
            }

            var newBody = new XElement(rawBodies[i]);
            newBody.Element(OfdXml.Namespace + "DocRoot")!.Value = $"Doc_0/{docFileName}";
            var singleRoot = OfdXml.Element("OFD",
                new XAttribute("Version", root.Version),
                new XAttribute("DocType", root.DocType),
                newBody);
            single.AddXml("OFD.xml", OfdXml.Document(singleRoot));

            using var ms = new MemoryStream();
            single.Write(ms);
            results.Add(ms.ToArray());
        }
        return results.AsReadOnly();
    }
}
