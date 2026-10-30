using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>OFD namespace and bounded XML IO, adapted from Const/OFDElement/SAXReaderFactory.</summary>
public static class OfdXml
{
    public static readonly XNamespace Namespace = "http://www.ofdspec.org/2016";
    public const long DefaultMaxCharacters = 16 * 1024 * 1024;
    public const int DefaultMaxDepth = 256;

    public static XElement Element(string name, params object?[] content) => new(Namespace + name, content);

    public static XDocument Document(XElement root)
    {
        var copy = new XElement(root);
        copy.SetAttributeValue(XNamespace.Xmlns + "ofd", Namespace.NamespaceName);
        return new XDocument(new XDeclaration("1.0", "utf-8", null), copy);
    }

    public static XDocument Load(Stream stream, long maxCharacters = DefaultMaxCharacters, int maxDepth = DefaultMaxDepth)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharacters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = maxCharacters,
            CloseInput = false
        });
        using var bounded = new DepthLimitedXmlReader(reader, maxDepth);
        return XDocument.Load(bounded, LoadOptions.PreserveWhitespace);
    }

    public static XDocument Parse(string xml, long maxCharacters = DefaultMaxCharacters)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return Load(stream, maxCharacters);
    }

    public static byte[] Serialize(XDocument document)
    {
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false, true),
            Indent = false,
            NewLineHandling = NewLineHandling.Entitize,
            CloseOutput = false
        })) document.Save(writer);
        return stream.ToArray();
    }

    public static XElement RequireRoot(XDocument document, string name)
    {
        var root = document.Root;
        if (root?.Name != Namespace + name)
            throw new InvalidDataException($"Expected OFD {name} root in namespace {Namespace}.");
        return root;
    }

    /// <summary>Plain compact XML with semantic CR preserved as character references.
    /// The historical no-CR representation is retained byte-for-byte.</summary>
    public static string CompactText(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if(!element.DescendantNodesAndSelf().OfType<XText>().Any(t=>t.Value.Contains('\r')))
            return element.ToString(SaveOptions.DisableFormatting);
        var text=new StringBuilder();
        using(var writer=XmlWriter.Create(text,new XmlWriterSettings{OmitXmlDeclaration=true,Indent=false,NewLineHandling=NewLineHandling.Entitize}))element.WriteTo(writer);
        return text.ToString();
    }

    public static XElement RequireElement(this XElement parent, string name) =>
        parent.Element(Namespace + name) ?? throw new InvalidDataException($"Missing {parent.Name.LocalName}/{name}.");

    public static string RequireAttribute(this XElement element, string name) =>
        (string?)element.Attribute(name) is { Length: > 0 } value ? value :
            throw new InvalidDataException($"Missing {element.Name.LocalName}/@{name}.");

    public static string RequiredText(this XElement parent, string name)
    {
        var value = parent.RequireElement(name).Value.Trim();
        return value.Length > 0 ? value : throw new InvalidDataException($"Empty {name}.");
    }

    public static string Number(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value), "OFD numbers must be finite.");
        if (value == 0) return "0";
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        var exponentIndex = text.IndexOf('E');
        if (exponentIndex < 0) return text;
        var negative = text[0] == '-';
        var mantissa = text[(negative ? 1 : 0)..exponentIndex];
        var exponent = int.Parse(text[(exponentIndex + 1)..], CultureInfo.InvariantCulture);
        var point = mantissa.IndexOf('.');
        var digits = mantissa.Replace(".", "", StringComparison.Ordinal);
        var decimalPosition = (point < 0 ? mantissa.Length : point) + exponent;
        var expanded = decimalPosition <= 0 ? "0." + new string('0', -decimalPosition) + digits
            : decimalPosition >= digits.Length ? digits + new string('0', decimalPosition - digits.Length)
            : digits.Insert(decimalPosition, ".");
        return negative ? "-" + expanded : expanded;
    }

    public static double ParseNumber(string value)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
            throw new FormatException($"Invalid OFD number: {value}.");
        return number;
    }
}
