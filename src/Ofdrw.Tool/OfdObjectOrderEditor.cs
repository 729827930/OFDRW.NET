using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>One physical Layer/PageBlock's immediate ordered children; templates are excluded.</summary>
public sealed record ObjectOrderContainer(OfdId Id, string Kind, IReadOnlyList<OfdId> Children);

/// <summary>Reorders complete sibling lists in supported unsigned host pages.
/// IDs, parentage, coordinates, resources, actions and other package parts are preserved.
/// XML/source-text and PDF painting order follow the requested order; this is not a reading-order or redaction API.
/// Eligibility, part reads and changed-XML inputs are reserved before work; failed requests consume the budget.
/// This bounded input counter is not a complete reader-I/O or memory-allocation measurement.</summary>
public sealed class OfdObjectOrderEditor
{
    private readonly OfdReader reader;
    private sealed record Change(XDocument Xml, long Bytes);
    private readonly Dictionary<string, Change> changes = new(StringComparer.Ordinal);
    private HashSet<string>? resourceParts;
    private HashSet<string>? resourcePayloads;
    private readonly Dictionary<string, int> hostUses;
    private readonly HashSet<string> templateParts;
    private long work;
    private int operations;
    public const int MaxChildren = 4096, MaxOperations = 1024;
    private const long MaxWork = 128L * 1024 * 1024, MaxPackage = 64L * 1024 * 1024;

    public OfdObjectOrderEditor(OfdReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader); this.reader = reader;
        var inputBytes = reader.Parts.Sum(reader.GetPartLength);
        if (inputBytes > MaxPackage) throw new InvalidDataException("Object-order source exceeds64MiB.");
        ChargeBytes(inputBytes); // Reserve eligibility input before the shared readers inspect it.
        _ = new OfdNavigationEditor(reader); // Same unsigned, canonical, single-body and permission boundary.
        if (reader.GetPageCount() > 4096 || reader.GetDocument().Templates.Count > 1024)
            throw new NotSupportedException("Object-order editing is bounded to4096pages and1024template definitions.");
        hostUses = Enumerable.Range(1, reader.GetPageCount()).Select(n => reader.GetPagePath(n))
            .GroupBy(p => p, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        templateParts = reader.GetDocument().Templates.Select(t => reader.GetTemplatePath(t.Id)).ToHashSet(StringComparer.Ordinal);
        reader.ValidateAllLinks();
    }
    private void BeginOperation()
    {
        if (operations >= MaxOperations)
            throw new InvalidDataException("Object-order editor operation/input-work budget exceeded.");
        operations++;
    }
    private void ChargeBytes(long bytes)
    {
        if (bytes < 0 || bytes > MaxWork - work)
            throw new InvalidDataException("Object-order editor operation/input-work budget exceeded.");
        work += bytes;
    }
    private XDocument Raw(string path)
    {
        ChargeBytes(reader.GetPartLength(path)); // A failed parse still consumes its attempted input.
        using var input = new MemoryStream(reader.ReadPart(path), false);
        var xml = OfdXml.Load(input);
        if (xml.Root?.Name.Namespace != OfdXml.Namespace)
            throw new NotSupportedException("Object-order editing requires original canonical2016 XML.");
        return xml;
    }
    private void InspectResourceAliases()
    {
        if (resourceParts != null) return;
        var inspected = ResourcePartInspector.Inspect(reader, Raw);
        resourceParts = inspected.Parts; resourcePayloads = inspected.Payloads;
    }
    private (string Path, XDocument Xml, long Bytes) Page(int pageNumber)
    {
        var path = reader.GetPagePath(pageNumber);
        if (hostUses[path] != 1 || templateParts.Contains(path))
            throw new NotSupportedException("Object-order editing refuses aliased host pages and host/template roles.");
        if (reader.GetAttachments().Any(a => a.PartPath == path) ||
            reader.GetCustomTags().Any(t => t.PartPath == path || t.SchemaPartPath == path))
            throw new NotSupportedException("Object-order editing cannot rewrite a page aliased as opaque attachment/custom XML data.");
        InspectResourceAliases();
        if (resourceParts!.Contains(path) || resourcePayloads!.Contains(path))
            throw new NotSupportedException("Object-order editing cannot rewrite a page aliased as a resource descriptor or binary payload.");
        XDocument xml; long bytes;
        if (changes.TryGetValue(path, out var previous))
        {
            bytes = previous.Bytes; ChargeBytes(bytes); xml = new XDocument(previous.Xml);
        }
        else { bytes = reader.GetPartLength(path); xml = Raw(path); }
        var root = OfdXml.RequireRoot(xml, "Page");
        if (root.Attributes().Any(a => !a.IsNamespaceDeclaration) || root.Elements().Any(e => e.Name.Namespace != OfdXml.Namespace ||
            e.Name.LocalName is not ("Area" or "Template" or "PageRes" or "Content")))
            throw new NotSupportedException("Object-order editing refuses unported page extensions/actions.");
        if (root.Element(OfdXml.Namespace + "Content")?.Elements().Any(e => e.Name != OfdXml.Namespace + "Layer") == true)
            throw new NotSupportedException("Object-order editing requires canonical Content/Layer structure.");
        _ = PageBlockTree.Measure(root, requireIds: true, strictLeaves: true);
        var containers = SceneContainers(root).ToArray(); var scene = containers.ToHashSet();
        if (root.Descendants().Where(Container).Any(e => !scene.Contains(e)))
            throw new NotSupportedException("Object-order editing refuses containers outside Content/Layer/PageBlock paths.");
        var ids = new HashSet<OfdId>();
        foreach (var parent in containers)
        {
            if (!ids.Add(OfdId.Parse(parent.RequireAttribute("ID")))) throw new InvalidDataException("Duplicate physical container/graphic ID.");
            foreach (var leaf in parent.Elements().Where(e => e.Name != OfdXml.Namespace + "PageBlock"))
                if (!ids.Add(OfdId.Parse(leaf.RequireAttribute("ID")))) throw new InvalidDataException("Duplicate physical container/graphic ID.");
        }
        return (path, xml, bytes);
    }
    private static bool Container(XElement e) => e.Name.Namespace == OfdXml.Namespace && e.Name.LocalName is "Layer" or "PageBlock";
    private static IEnumerable<XElement> SceneContainers(XElement page)
    {
        foreach (var layer in page.Element(OfdXml.Namespace + "Content")?.Elements(OfdXml.Namespace + "Layer") ?? [])
        {
            yield return layer;
            var pending = new Stack<XElement>(layer.Elements(OfdXml.Namespace + "PageBlock").Reverse());
            while (pending.TryPop(out var block))
            {
                yield return block;
                foreach (var child in block.Elements(OfdXml.Namespace + "PageBlock").Reverse()) pending.Push(child);
            }
        }
    }

    public IReadOnlyList<ObjectOrderContainer> GetContainers(int pageNumber)
    {
        BeginOperation(); var (_, xml, _) = Page(pageNumber);
        return Array.AsReadOnly(SceneContainers(xml.Root!).Select(e => new ObjectOrderContainer(
            OfdId.Parse(e.RequireAttribute("ID")), e.Name.LocalName,
            Array.AsReadOnly(e.Elements().Select(c => OfdId.Parse(c.RequireAttribute("ID"))).ToArray()))).ToArray());
    }
    /// <summary>Replace the entire immediate sibling order, back-to-front. No cross-container moves or ID additions/removals.</summary>
    public OfdObjectOrderEditor Reorder(int pageNumber, OfdId containerId, IReadOnlyList<OfdId> children)
    {
        BeginOperation();
        containerId.Validate(); ArgumentNullException.ThrowIfNull(children);
        var count = children.Count;
        if (count > MaxChildren) throw new InvalidDataException("Object-order sibling list exceeds4096.");
        var (path, xml, inputBytes) = Page(pageNumber);
        var parent = SceneContainers(xml.Root!).SingleOrDefault(e => OfdId.Parse(e.RequireAttribute("ID")) == containerId)
            ?? throw new KeyNotFoundException("Selected Layer/PageBlock ID is absent from the host page.");
        var originals = parent.Elements().ToArray();
        if (count != originals.Length) throw new ArgumentException("Object order must include every immediate child exactly once.", nameof(children));
        var objects = originals.ToDictionary(e => OfdId.Parse(e.RequireAttribute("ID")));
        var selected = new HashSet<OfdId>(); var items = new XElement[count];
        for (var i = 0; i < count; i++)
        {
            var id = children[i]; id.Validate();
            if (!selected.Add(id) || !objects.TryGetValue(id, out var item))
                throw new ArgumentException("Object order contains duplicate, foreign or non-immediate IDs.", nameof(children));
            items[i] = item;
        }
        ChargeBytes(inputBytes); // Reserve the sibling snapshots before cloning any of them.
        var reordered = items.Select(item => new XElement(item)).ToArray();
        // Replace graphic slots only; surrounding XML comments/whitespace do not migrate into a different object.
        for (var i = 0; i < count; i++) originals[i].ReplaceWith(reordered[i]);
        ChargeBytes(inputBytes); // Serialization traverses one bounded page input.
        var serialized = OfdXml.Serialize(xml);
        if (serialized.LongLength > MaxPackage) throw new InvalidDataException("Ordered page exceeds64MiB.");
        changes[path] = new(xml, serialized.LongLength); return this;
    }
    public OfdPackageBuilder Build()
    {
        BeginOperation();
        var expectedBytes = reader.Parts.Sum(p => changes.TryGetValue(p, out var changed) ? changed.Bytes : reader.GetPartLength(p));
        if (expectedBytes > MaxPackage) throw new InvalidDataException("Object-order output exceeds64MiB.");
        ChargeBytes(checked(2 * expectedBytes)); // Copy plus fresh-output validation, reserved before either.
        var result = new OfdPackageBuilder(); long bytes = 0;
        foreach (var path in reader.Parts)
        {
            var data = changes.TryGetValue(path, out var changed) ? OfdXml.Serialize(changed.Xml) : reader.ReadPart(path, MaxPackage - bytes);
            bytes += data.LongLength;
            if (bytes > MaxPackage) throw new InvalidDataException("Object-order output exceeds64MiB.");
            result.AddPart(path, data);
        }
        using var stream = new MemoryStream(); result.Write(stream); stream.Position = 0;
        using var fresh = OfdReader.Open(stream);
        fresh.ValidateAllLinks(); _ = fresh.GetNavigation(); _ = fresh.GetAttachments(); _ = fresh.GetCustomTags(); _ = fresh.GetAnnotationAppearances();
        return result;
    }
}
