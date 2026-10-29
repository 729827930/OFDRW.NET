using System.Xml.Linq;

namespace Ofdrw.Core;

public sealed record PageStructureStatistics(int Blocks, int Objects, int Depth, int XmlNodes, long Characters);

/// <summary>One ordered structural entry. A block adds no coordinates, style or transparency state.</summary>
public sealed class PageBlockEntry
{
    public PageBlock? Block { get; }
    public GraphicObject? Object { get; }
    public string Kind => Block is null ? Object!.Kind : "PageBlock";
    internal PageBlockEntry(PageBlock block) => Block = block;
    internal PageBlockEntry(GraphicObject graphic) => Object = graphic;
    public XElement ToXml() => Block?.ToXml() ?? Object!.ToXml();
}

/// <summary>Immutable ordered transparent container. Typed parsing/writing requires the standard ID.
/// Page inspection can retain anonymous legacy blocks only under its explicit compatibility policy.</summary>
public sealed class PageBlock
{
    private readonly XElement xml;
    public OfdId? Id { get; }
    public IReadOnlyList<PageBlockEntry> Entries { get; }
    public IEnumerable<GraphicObject> Objects => PageBlockTree.Leaves(Entries);
    public XElement ToXml() => new(xml);
    internal PageBlock(XElement owned)
    {
        xml = owned; Id = owned.Attribute("ID") is { } id ? OfdId.Parse(id.Value) : null;
        Entries = PageBlockTree.Entries(owned);
    }
    public static PageBlock Parse(XElement source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Name != OfdXml.Namespace + "PageBlock") throw new InvalidDataException("Expected PageBlock.");
        _ = PageBlockTree.Measure(source, requireIds:true, strictLeaves:true);
        return new(new XElement(source));
    }
    public static PageBlock Create(OfdId id, IEnumerable<XElement> content)
    {
        id.Validate(); ArgumentNullException.ThrowIfNull(content);
        var root = OfdXml.Element("PageBlock", new XAttribute("ID", id));
        // Preflight each caller-owned tree before cloning. Recheck combined
        // depth/IDs/cost before publishing; the input enumeration itself is bounded.
        var count = 0; long nodes = 1, chars = 128;
        foreach (var item in content)
        {
            if (++count > PageBlockTree.MaxObjects + PageBlockTree.MaxBlocks) throw new InvalidDataException("PageBlock input member limit exceeded.");
            var cost = PageBlockTree.MeasureMember(item);
            nodes += cost.XmlNodes; chars += cost.Characters;
            if (nodes > PageBlockTree.MaxXmlNodes || chars > PageBlockTree.MaxCharacters) throw new InvalidDataException("PageBlock input XML budget exceeded before cloning.");
            root.Add(new XElement(item));
        }
        return Parse(root);
    }
}

/// <summary>Mandatory finite structural budgets, applied before snapshot cloning.
/// Unknown leaves remain visible to raw page inspection; execution/renderers still refuse them.</summary>
public static class PageBlockTree
{
    public const int MaxDepth = 8, MaxBlocks = 1024, MaxObjects = 100000, MaxXmlNodes = 100000;
    public const long MaxCharacters = 8 * 1024 * 1024;

    private static (int Nodes,long Characters) XmlCost(XNode source)
    {
        var nodes = 0;var scheduled=0; long chars = 0;var pending=new Stack<(XNode Node,int Depth)>();
        void Push(XNode node,int depth){if(++scheduled>MaxXmlNodes)throw new InvalidDataException("Page structure XML node admission budget exceeded.");pending.Push((node,depth));}
        Push(source,0);
        while(pending.TryPop(out var current))
        {
            if (++nodes > MaxXmlNodes) throw new InvalidDataException("Page structure XML node budget exceeded.");
            if(current.Depth>OfdXml.DefaultMaxDepth)throw new InvalidDataException("Page structure XML depth budget exceeded before cloning.");
            switch(current.Node)
            {
                case XElement e:
                    chars+=(long)e.Name.LocalName.Length+e.Name.NamespaceName.Length+18;
                    foreach(var a in e.Attributes())chars+=(long)a.Name.LocalName.Length+a.Name.NamespaceName.Length+a.Value.Length+6;
                    foreach(var child in e.Nodes())Push(child,current.Depth+1);break;
                case XDocument d:
                    if(d.Declaration is{}declaration)chars+=(long)(declaration.Version?.Length??0)+(declaration.Encoding?.Length??0)+(declaration.Standalone?.Length??0)+24;
                    foreach(var child in d.Nodes())Push(child,current.Depth);break;
                case XText t:chars+=t.Value.Length;break;
                case XComment c:chars+=(long)c.Value.Length+7;break;
                case XProcessingInstruction pi:chars+=(long)pi.Target.Length+pi.Data.Length+5;break;
                default:throw new NotSupportedException("Unsupported page XML node kind.");
            }
            if (chars > MaxCharacters) throw new InvalidDataException("Page structure XML character budget exceeded.");
        }
        return (nodes,chars);
    }
    internal static PageStructureStatistics MeasureMember(XElement source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Name == OfdXml.Namespace + "PageBlock") return Measure(source,true,true);
        if (source.Name.Namespace != OfdXml.Namespace || source.Name.LocalName is not ("PathObject" or "TextObject" or "ImageObject" or "CompositeObject")) throw new NotSupportedException("PageBlock writer supports only graphic leaves and nested PageBlocks.");
        _ = OfdId.Parse(source.RequireAttribute("ID")); var cost = XmlCost(source);
        return new(0,1,0,cost.Nodes,cost.Characters);
    }
    public static PageStructureStatistics MeasurePage(XDocument document,bool requireIds=false)
    {
        var cost=XmlCost(document);var structure=Measure(OfdXml.RequireRoot(document,"Page"),requireIds);
        return structure with{XmlNodes=cost.Nodes,Characters=cost.Characters};
    }
    public static void PreflightXml(XDocument document) { ArgumentNullException.ThrowIfNull(document);_=XmlCost(document); }
    public static PageStructureStatistics Measure(XElement source, bool requireIds = false, bool strictLeaves = false)
    {
        ArgumentNullException.ThrowIfNull(source); var cost = XmlCost(source);
        if(source.Name==OfdXml.Namespace+"Page")
        {
            var contents=source.Elements(OfdXml.Namespace+"Content").Take(2).ToArray();
            if(contents.Length>1)throw new InvalidDataException("Duplicate page Content.");
            if(contents.FirstOrDefault()is{}content&&content.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Unsupported page Content attributes.");
        }
        var blocks = 0; var objects = 0; var maxDepth = 0; var ids = new HashSet<OfdId>();
        var stack = new Stack<(XElement Element,int Depth)>();
        if (source.Name == OfdXml.Namespace + "PageBlock") stack.Push((source,1));
        else
        {
            var layers = source.Name == OfdXml.Namespace + "Layer" ? new[]{source} : source.Element(OfdXml.Namespace + "Content")?.Elements(OfdXml.Namespace + "Layer") ?? [];
            var layerCount=0;
            foreach (var layer in layers)
            {
                if(++layerCount>4096)throw new InvalidDataException("Physical page layer budget exceeds4096 before cloning.");
                if(layer.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.NamespaceName.Length!=0||a.Name.LocalName is not("ID"or"Type"or"DrawParam"))))throw new NotSupportedException("Unsupported Layer attributes; parent transforms/styles cannot be discarded.");
                foreach (var item in layer.Elements().Reverse()) stack.Push((item,0));
            }
        }
        while (stack.TryPop(out var current))
        {
            var (e,depth) = current;
            if (e.Name == OfdXml.Namespace + "PageBlock")
            {
                if (depth == 0) depth = 1;
                if (++blocks > MaxBlocks || depth > MaxDepth) throw new InvalidDataException("PageBlock count/depth exceeds1024/8.");
                maxDepth = Math.Max(maxDepth,depth);
                foreach (var a in e.Attributes()) if (!a.IsNamespaceDeclaration && a.Name != "ID") throw new NotSupportedException("PageBlock attributes other than ID are unsupported; group transform/style/opacity cannot be ignored.");
                if (e.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value))) throw new InvalidDataException("PageBlock cannot contain direct text.");
                if (e.Attribute("ID") is { } id) { var value = OfdId.Parse(id.Value); if (!ids.Add(value)) throw new InvalidDataException("Duplicate PageBlock/graphic ID."); }
                else if (requireIds) throw new InvalidDataException("Standard PageBlock requires ID; anonymous compatibility is disabled.");
                foreach (var child in e.Elements().Reverse()) stack.Push((child, child.Name == OfdXml.Namespace + "PageBlock" ? depth+1 : depth));
            }
            else
            {
                if (++objects > MaxObjects) throw new InvalidDataException("Page structure object budget exceeded.");
                if (strictLeaves && (e.Name.Namespace != OfdXml.Namespace || e.Name.LocalName is not ("PathObject" or "TextObject" or "ImageObject" or "CompositeObject"))) throw new NotSupportedException("Unsupported PageBlock graphic kind.");
                if (strictLeaves) { var id = OfdId.Parse(e.RequireAttribute("ID")); if (!ids.Add(id)) throw new InvalidDataException("Duplicate PageBlock/graphic ID."); }
            }
        }
        if(blocks>0)
        {
            var physicalIds=new HashSet<OfdId>();
            foreach(var e in source.DescendantsAndSelf())
                if(e.Name.Namespace==OfdXml.Namespace&&e.Name.LocalName is "Layer"or"PageBlock"or"PathObject"or"TextObject"or"ImageObject"or"CompositeObject")
                    if(e.Attribute("ID")is{}id&&!physicalIds.Add(OfdId.Parse(id.Value)))throw new InvalidDataException("PageBlock physical tree has duplicate container/graphic IDs.");
        }
        return new(blocks,objects,maxDepth,cost.Nodes,cost.Characters);
    }
    internal static IReadOnlyList<PageBlockEntry> Entries(XElement owned) => Array.AsReadOnly(owned.Elements().Select(e=>e.Name == OfdXml.Namespace + "PageBlock" ? new PageBlockEntry(new PageBlock(e)) : new PageBlockEntry(new GraphicObject(e))).ToArray());
    public static IEnumerable<GraphicObject> Leaves(IEnumerable<PageBlockEntry> entries)
    {
        foreach (var entry in entries)
            if (entry.Block is { } block) { foreach (var leaf in Leaves(block.Entries)) yield return leaf; }
            else yield return entry.Object!;
    }
}
