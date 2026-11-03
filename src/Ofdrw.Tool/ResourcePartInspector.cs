using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

internal sealed record ResourcePartInspection(HashSet<string> Parts, HashSet<string> Payloads);

/// <summary>Raw document/page/template resource-reference inspection, including hidden overrides.
/// The caller supplies canonical reads and accounts input before parsing. No font/image decoding.</summary>
internal static class ResourcePartInspector
{
    private const long MaxPackage=64L*1024*1024;
    internal static ResourcePartInspection Inspect(OfdReader reader, Func<string,XDocument> read, int maxParts=4096)
    {
        var paths = new HashSet<string>(reader.GetResourcePaths(), StringComparer.Ordinal);
        void Local(string pagePath, OfdPage page)
        {
            foreach (var location in page.ResourcePaths)
            {
                paths.Add(PackagePath.Resolve(PackagePath.Directory(pagePath), location));
                if (paths.Count > maxParts) throw new InvalidDataException("Resource-part inspection exceeds resource part count limit.");
            }
        }
        for (var n = 1; n <= reader.GetPageCount(); n++) Local(reader.GetPagePath(n), reader.GetPage(n));
        foreach (var template in reader.GetDocument().Templates) Local(reader.GetTemplatePath(template.Id), reader.GetTemplate(template.Id));
        if (paths.Count > maxParts) throw new InvalidDataException("Resource-part inspection exceeds resource part count limit.");
        var payloads = new HashSet<string>(StringComparer.Ordinal); long input = 0;
        foreach (var path in paths)
        {
            input += reader.GetPartLength(path);
            if (input > MaxPackage) throw new InvalidDataException("Resource inspection exceeds64MiB.");
            var xml = read(path);
            var collections = new Dictionary<string, string>(StringComparer.Ordinal)
            { ["Fonts"]="Font", ["MultiMedias"]="MultiMedia", ["DrawParams"]="DrawParam", ["ColorSpaces"]="ColorSpace", ["CompositeGraphicUnits"]="CompositeGraphicUnit" };
            if (xml.Root!.Elements().Any(e => e.Name.Namespace != OfdXml.Namespace || !collections.TryGetValue(e.Name.LocalName, out var child) ||
                e.Elements().Any(v => v.Name != OfdXml.Namespace + child)))
                throw new NotSupportedException("Resource inspection refuses unknown resource collections.");
            foreach (var row in xml.Root.Elements().SelectMany(e => e.Elements()))
            {
                var field = row.Name.LocalName switch { "Font" => "FontFile", "MultiMedia" => "MediaFile", _ => null };
                var fileElements = row.Descendants().Where(e => e.Name.LocalName is "FontFile" or "MediaFile" or "Profile").ToArray();
                if (fileElements.Any(e => e.Parent != row || e.Name.Namespace != OfdXml.Namespace || e.Name.LocalName != field))
                    throw new NotSupportedException("Resource inspection refuses unported resource data-reference fields.");
                if (fileElements.Length > 1)
                    throw new InvalidDataException("Duplicate resource data-reference fields.");
                if (row.Name.LocalName == "MultiMedia" && fileElements.Length != 1)
                    throw new InvalidDataException("Multimedia requires exactly one MediaFile.");
                var profiles = row.Attributes().Where(a => a.Name.LocalName == "Profile").ToArray();
                if (profiles.Length > 1)
                    throw new InvalidDataException("Duplicate resource Profile fields.");
                if (profiles.Any(a => a.Name.NamespaceName.Length != 0 || row.Name.LocalName != "ColorSpace"))
                    throw new NotSupportedException("Unported resource Profile attribute.");
            }
            var resource = ResourceDocument.Parse(xml);
            var directory = PackagePath.ResolveDirectory(PackagePath.Directory(path), resource.BaseLocation);
            foreach (var descriptor in resource.Resources)
                if (descriptor.DataFile is { } file) payloads.Add(PackagePath.Resolve(directory, file));
        }
        return new(paths,payloads);
    }
}
