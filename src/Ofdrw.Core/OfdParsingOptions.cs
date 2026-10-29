using System.Globalization;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Per-reader, exact compatibility rules; XML security limits remain independent and mandatory.</summary>
public sealed record OfdParsingOptions
{
    public bool AllowNonPaddedDates { get; init; } = true;
    public bool AllowLegacyNamespace { get; init; }
    public bool AllowAnonymousPageBlocks { get; init; } = true;
    public static OfdParsingOptions Strict => new() { AllowNonPaddedDates = false, AllowAnonymousPageBlocks = false };
    public const string LegacyNamespace = "http://www.ofdspec.org";

    public XDocument NormalizeNamespaces(XDocument document)
    {
        var copy = new XDocument(document);
        if (!AllowLegacyNamespace) return copy;
        var elements = copy.Root?.DescendantsAndSelf().ToArray() ?? [];
        var legacy = elements.Any(e => e.Name.NamespaceName == LegacyNamespace);
        var canonical = elements.Any(e => e.Name.Namespace == OfdXml.Namespace);
        if (legacy && canonical) throw new InvalidDataException("Mixed canonical/legacy OFD namespaces in one XML part are ambiguous.");
        if (copy.Root?.Name.NamespaceName == LegacyNamespace)
            foreach (var element in elements.Where(e => e.Name.NamespaceName == LegacyNamespace)) element.Name = OfdXml.Namespace + element.Name.LocalName;
        return copy;
    }

    internal DateOnly ParseDate(string value)
    {
        var formats = AllowNonPaddedDates ? new[] { "yyyy-MM-dd", "yyyy-M-d", "yyyy-M-dd", "yyyy-MM-d" } : ["yyyy-MM-dd"];
        return DateOnly.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date : throw new FormatException($"Unsupported OFD date: {value}.");
    }
}
