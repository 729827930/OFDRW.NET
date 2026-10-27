using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

public sealed record ResolvedResource(ResourceDescriptor Descriptor, string DescriptorPath, string? DataPath);

/// <summary>Document/page-scoped descriptor index and bounded binary loading. No image or font decoding.</summary>
public sealed class ResourceCatalog
{
    private readonly Dictionary<OfdId, ResolvedResource> resources = [];
    private readonly ResourceCatalog? basis;
    private readonly Func<string, byte[]> readPart;
    public IReadOnlyList<ResolvedResource> Resources => Array.AsReadOnly(
        (basis?.Resources.Where(r => !resources.ContainsKey(r.Descriptor.Id)) ?? []).Concat(resources.Values).ToArray());

    internal ResourceCatalog(IEnumerable<string> paths, Func<string, ResourceDocument> loadDocument, Func<string, byte[]> readPart, ResourceCatalog? basis = null)
    {
        this.basis = basis;
        this.readPart = readPart;
        foreach (var path in paths)
        {
            var document = loadDocument(path);
            var directory = PackagePath.Directory(path);
            var dataDirectory = PackagePath.ResolveDirectory(directory, document.BaseLocation);
            foreach (var descriptor in document.Resources)
            {
                var dataPath = descriptor.DataFile is null ? null : PackagePath.Resolve(dataDirectory, descriptor.DataFile);
                // Upstream loads public then document descriptors, with later entries replacing earlier entries.
                resources[descriptor.Id] = new(descriptor, path, dataPath);
            }
        }
    }

    public ResolvedResource Get(OfdId id)
    {
        id.Validate();
        if (resources.TryGetValue(id, out var resource)) return resource;
        return basis?.Get(id) ?? throw new KeyNotFoundException($"Resource {id} was not found in this scope.");
    }
    public FontResource GetFont(OfdId id) => Get(id).Descriptor.Font ?? throw new InvalidDataException($"Resource {id} is not a font.");
    public MediaResource GetMedia(OfdId id) => Get(id).Descriptor.Media ?? throw new InvalidDataException($"Resource {id} is not multimedia.");
    public byte[] ReadData(OfdId id) => readPart(Get(id).DataPath ?? throw new InvalidOperationException($"Resource {id} references no embedded binary data."));
    public byte[] ReadFontData(OfdId id) { _ = GetFont(id); return ReadData(id); }
    public byte[] ReadImageData(OfdId id)
    {
        if (!string.Equals(GetMedia(id).Type, "Image", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Resource {id} is not an image.");
        return ReadData(id);
    }

    /// <summary>Merges the selected upstream DrawParam inheritance fields, rejecting cycles/missing parents.</summary>
    public XElement ResolveDrawingParameters(OfdId id)
    {
        var chain = new List<XElement>();
        var visited = new HashSet<OfdId>();
        while (true)
        {
            if (!visited.Add(id)) throw new InvalidDataException("Cyclic DrawParam Relative reference.");
            if (chain.Count >= 128) throw new InvalidDataException("DrawParam inheritance depth limit exceeded.");
            var resource = Get(id).Descriptor;
            if (resource.Kind != ResourceKind.DrawParam) throw new InvalidDataException($"Resource {id} is not a DrawParam.");
            var xml = resource.ToXml();
            chain.Add(xml);
            if (xml.Attribute("Relative") is not { } relative) break;
            id = OfdId.Parse(relative.Value);
        }
        var result = new XElement(chain[0]);
        foreach (var parent in chain.Skip(1))
        {
            foreach (var name in new[] { "LineWidth", "Join", "Cap", "DashOffset", "DashPattern", "MiterLimit" })
                if (result.Attribute(name) is null && parent.Attribute(name) is { } attribute) result.Add(new XAttribute(attribute));
            foreach (var name in new[] { "FillColor", "StrokeColor" })
                if (result.Element(OfdXml.Namespace + name) is null && parent.Element(OfdXml.Namespace + name) is { } element) result.Add(new XElement(element));
        }
        result.Attribute("Relative")?.Remove();
        return result;
    }
}

/// <summary>A layer's origin is retained so page-specific resource IDs remain in the correct scope.</summary>
public sealed record SceneLayer(string PagePath, bool IsTemplate, PageLayer Layer, ResourceCatalog Resources);
