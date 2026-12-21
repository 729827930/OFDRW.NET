using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>
/// Fluent mutable DOM element wrapper mirroring Java dom4j-style access over bounded OFD XML.
/// Tracks mutations back to the owning <see cref="OfdMutableXmlPart"/> while preserving unknown/extension nodes.
/// </summary>
public sealed class OfdDomElement
{
    private readonly OfdMutableXmlPart owner;
    public XElement Raw { get; }

    internal OfdDomElement(OfdMutableXmlPart owner, XElement raw)
    {
        this.owner = owner;
        Raw = raw;
    }

    public string LocalName => Raw.Name.LocalName;
    public XNamespace Namespace => Raw.Name.Namespace;
    public string Text => Raw.Value;

    public string? GetAttribute(string name, XNamespace? ns = null)
        => Raw.Attribute(ns is null ? name : ns + name)?.Value;

    public OfdDomElement SetAttribute(string name, string value, XNamespace? ns = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);
        XmlConvert.VerifyXmlChars(value);
        var xname = ns is null ? (XName)name : ns + name;
        var existing = Raw.Attribute(xname);
        if (existing is null || existing.Value != value)
        {
            Raw.SetAttributeValue(xname, value);
            owner.MarkDirty();
        }
        return this;
    }

    public OfdDomElement RemoveAttribute(string name, XNamespace? ns = null)
    {
        var xname = ns is null ? (XName)name : ns + name;
        var existing = Raw.Attribute(xname);
        if (existing is not null)
        {
            existing.Remove();
            owner.MarkDirty();
        }
        return this;
    }

    public OfdDomElement SetText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        XmlConvert.VerifyXmlChars(value);
        if (Raw.HasElements || Raw.Value != value)
        {
            Raw.Value = value;
            owner.MarkDirty();
        }
        return this;
    }

    public OfdDomElement? Element(string localName, XNamespace? ns = null)
    {
        var target = (ns ?? OfdXml.Namespace) + localName;
        var child = Raw.Element(target);
        return child is null ? null : new OfdDomElement(owner, child);
    }

    public IReadOnlyList<OfdDomElement> Elements(string? localName = null, XNamespace? ns = null)
    {
        var query = localName is null
            ? Raw.Elements()
            : Raw.Elements((ns ?? OfdXml.Namespace) + localName);
        return query.Select(e => new OfdDomElement(owner, e)).ToArray();
    }

    public OfdDomElement AddChild(string localName, string? text = null, XNamespace? ns = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        var el = new XElement((ns ?? OfdXml.Namespace) + localName);
        if (text is not null)
        {
            XmlConvert.VerifyXmlChars(text);
            el.Value = text;
        }
        Raw.Add(el);
        owner.MarkDirty();
        return new OfdDomElement(owner, el);
    }

    public OfdDomElement AddRawChild(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        _ = XmlSnapshot.Measure(element, 100_000, 8 * 1024 * 1024);
        Raw.Add(new XElement(element));
        owner.MarkDirty();
        return this;
    }

    public bool RemoveChild(string localName, XNamespace? ns = null)
    {
        var el = Raw.Element((ns ?? OfdXml.Namespace) + localName);
        if (el is null) return false;
        el.Remove();
        owner.MarkDirty();
        return true;
    }

    public void Remove()
    {
        if (Raw.Parent is null) throw new InvalidOperationException("Cannot remove root XML element.");
        Raw.Remove();
        owner.MarkDirty();
    }
}

/// <summary>
/// Safe mutable XML document wrapper parsed through <see cref="OfdXml.Load"/>
/// (mandatory DTD prohibition, depth limit, character budget). Tracks <see cref="IsDirty"/>
/// so unchanged parts can retain their original serialized bytes verbatim.
/// </summary>
public sealed class OfdMutableXmlPart
{
    public string PartPath { get; }
    public XDocument Document { get; }
    public OfdDomElement Root { get; }
    public bool IsDirty { get; private set; }

    private OfdMutableXmlPart(string partPath, XDocument document)
    {
        PartPath = partPath;
        Document = document;
        Root = new OfdDomElement(this, document.Root ?? throw new InvalidDataException("XML part missing root element."));
    }

    public static OfdMutableXmlPart Parse(string partPath, ReadOnlySpan<byte> xmlBytes, long maxCharacters = OfdXml.DefaultMaxCharacters, int maxDepth = OfdXml.DefaultMaxDepth)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partPath);
        using var ms = new MemoryStream(xmlBytes.ToArray(), writable: false);
        var doc = OfdXml.Load(ms, maxCharacters, maxDepth);
        return new OfdMutableXmlPart(partPath, doc);
    }

    public static OfdMutableXmlPart Parse(string partPath, string xml, long maxCharacters = OfdXml.DefaultMaxCharacters, int maxDepth = OfdXml.DefaultMaxDepth)
        => Parse(partPath, Encoding.UTF8.GetBytes(xml), maxCharacters, maxDepth);

    internal void MarkDirty() => IsDirty = true;

    public byte[] ToXmlBytes()
    {
        _ = XmlSnapshot.Measure(Document, 100_000, 16 * 1024 * 1024);
        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,
            CloseOutput = false
        }))
        {
            Document.Save(writer);
        }
        return ms.ToArray();
    }
}
