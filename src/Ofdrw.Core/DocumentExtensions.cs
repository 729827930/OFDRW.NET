using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Read-only summary of one direct Document/Extensions child subtree. Extension semantics are
/// never interpreted, executed or fetched; only bounded size/count metadata is exposed.</summary>
public sealed record OfdExtensionRoot(string Name,string Namespace,int Elements,int Attributes,int TextCharacters);

/// <summary>Bounded passive Document/Extensions container. The custom subtree infoset is preserved
/// (names, namespaces, attributes, ordered children and text) for read-only introspection and detached
/// XML round-trip; byte order/whitespace and application meaning are not preserved or interpreted.
/// Extension children may use any namespace; canonical OFD elements are still treated as opaque data.</summary>
public sealed class OfdExtensions
{
    public const int MaxElements=256;
    public const int MaxAttributes=1024;
    public const int MaxDepth=16;
    public const int MaxTextCharacters=64*1024;
    public const int MaxSerializedCharacters=256*1024;

    private readonly XElement[] roots;
    public IReadOnlyList<OfdExtensionRoot> Roots { get; }
    public int Elements { get; }
    public int Attributes { get; }
    public int TextCharacters { get; }
    public int RootCount => roots.Length;

    private OfdExtensions(XElement[] roots,OfdExtensionRoot[] summaries,int elements,int attributes,int textCharacters)
    {
        this.roots=roots;Roots=Array.AsReadOnly(summaries);Elements=elements;Attributes=attributes;TextCharacters=textCharacters;
    }

    /// <summary>Parses one bounded Extensions container. Comments, processing instructions, non-whitespace
    /// direct text and non-namespace container attributes refuse; malformed subtrees never yield a partial
    /// result. Limits are pinned constants shared by the reader and the archive view.</summary>
    public static OfdExtensions Parse(XElement container)
    {
        ArgumentNullException.ThrowIfNull(container);
        if(container.Name!=OfdXml.Namespace+"Extensions")throw new NotSupportedException("Expected the canonical OFD Extensions container.");
        if(container.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Document Extensions container attributes are unsupported.");
        var children=new List<XElement>();var elements=0;var attributes=0;var text=0;
        foreach(var node in container.Nodes())
        {
            if(node is XElement child)
            {
                var clone=new XElement(child);
                children.Add(clone);
                var summary=Measure(clone);
                elements+=summary.Elements;attributes+=summary.Attributes;text+=summary.TextCharacters;
                if(elements>MaxElements)throw new InvalidDataException("Document Extensions element count exceeds256.");
                if(attributes>MaxAttributes)throw new InvalidDataException("Document Extensions attribute count exceeds1024.");
                if(text>MaxTextCharacters)throw new InvalidDataException("Document Extensions text exceeds64Ki chars.");
                if(clone.ToString(SaveOptions.DisableFormatting).Length>MaxSerializedCharacters)throw new InvalidDataException("Document Extensions serialized size exceeds256Ki chars.");
            }
            else if(node is XText t&&t.Value.All(c=>c is ' ' or '\t' or '\r' or '\n'))continue;
            else throw new NotSupportedException("Document Extensions require element children and whitespace only.");
        }
        if(children.Count==0)throw new InvalidDataException("Document Extensions container must declare at least one extension root.");
        if(elements>MaxElements||attributes>MaxAttributes||text>MaxTextCharacters)throw new InvalidDataException("Document Extensions bounds exceeded before publication.");
        var summaries=new OfdExtensionRoot[children.Count];
        for(var i=0;i<children.Count;i++)summaries[i]=Measure(children[i]);
        return new OfdExtensions(children.ToArray(),summaries,elements,attributes,text);
    }

    public static OfdExtensions? FromDocument(XElement documentRoot)
    {
        ArgumentNullException.ThrowIfNull(documentRoot);
        var containers=documentRoot.Elements(OfdXml.Namespace+"Extensions").Take(2).ToArray();
        if(containers.Length>1)throw new InvalidDataException("Duplicate document Extensions container.");
        return containers.Length==0?null:Parse(containers[0]);
    }

    private static OfdExtensionRoot Measure(XElement root)
    {
        var elements=0;var attributes=0;var text=0;
        void Walk(XElement element,int depth)
        {
            if(depth>MaxDepth)throw new InvalidDataException("Document Extensions depth exceeds16.");
            if(element.Name.LocalName.Length==0)throw new InvalidDataException("Document Extensions element name is empty.");
            if(++elements>MaxElements)throw new InvalidDataException("Document Extensions element count exceeds256.");
            attributes+=element.Attributes().Count(a=>!a.IsNamespaceDeclaration);
            if(attributes>MaxAttributes)throw new InvalidDataException("Document Extensions attribute count exceeds1024.");
            foreach(var node in element.Nodes())
            {
                if(node is XText value){if(value.Value.Length>MaxTextCharacters-text)throw new InvalidDataException("Document Extensions text exceeds64Ki chars.");text+=value.Value.Length;}
                else if(node is XElement child)Walk(child,depth+1);
                else throw new NotSupportedException("Document Extensions require element/text nodes only.");
            }
        }
        Walk(root,1);
        return new(root.Name.LocalName,root.Name.NamespaceName,elements,attributes,text);
    }

    /// <summary>Detached clone of the preserved container; callers cannot mutate reader-owned state.</summary>
    public XElement ToXml()=>OfdXml.Element("Extensions",roots.Select(r=>new XElement(r)).Cast<object>().ToArray());
}
