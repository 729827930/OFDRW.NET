using System.Globalization;
using System.Xml.Linq;

namespace Ofdrw.Core;

public enum DeviceColorSpace { GRAY, RGB, CMYK }
public readonly record struct Rgba(byte Red, byte Green, byte Blue, byte Alpha = 255);

public sealed class ColorSpaceDefinition
{
    public DeviceColorSpace Type { get; }
    public int BitsPerComponent { get; }
    public IReadOnlyList<IReadOnlyList<int>> Palette { get; }
    public string? Profile { get; }
    public int Components => Type switch { DeviceColorSpace.GRAY => 1, DeviceColorSpace.RGB => 3, _ => 4 };
    public ColorSpaceDefinition(DeviceColorSpace type = DeviceColorSpace.RGB, int bitsPerComponent = 8,
        IEnumerable<IEnumerable<int>>? palette = null, string? profile = null)
    {
        if (!Enum.IsDefined(type) || bitsPerComponent is not (1 or 2 or 4 or 8 or 16)) throw new ArgumentOutOfRangeException(nameof(bitsPerComponent));
        Type = type; BitsPerComponent = bitsPerComponent; Profile = profile;
        Palette = Array.AsReadOnly((palette ?? []).Select(p => (IReadOnlyList<int>)Array.AsReadOnly(p.ToArray())).ToArray());
        foreach (var entry in Palette) ValidateValues(entry);
    }
    public void ValidateValues(IReadOnlyList<int> values)
    {
        if (values.Count != Components || values.Any(v => v < 0 || v > (1 << BitsPerComponent) - 1))
            throw new InvalidDataException("Color channel count/range does not match its color space.");
    }
    public static ColorSpaceDefinition Parse(XElement xml)
    {
        if (xml.Name != OfdXml.Namespace + "ColorSpace") throw new InvalidDataException("Expected OFD ColorSpace.");
        if(xml.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not("ID" or "Type" or "BitsPerComponent" or "Profile")))||xml.Elements().Any(e=>e.Name!=OfdXml.Namespace+"Palette")||xml.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Unsupported ColorSpace property/child.");
        var palettes=xml.Elements(OfdXml.Namespace+"Palette").ToArray();if(palettes.Length>1)throw new InvalidDataException("Duplicate color palette.");
        if(palettes.FirstOrDefault()is{}palette)
        {
            if(palette.Attributes().Any(a=>!a.IsNamespaceDeclaration)||palette.Elements().Any(e=>e.Name!=OfdXml.Namespace+"CV"||e.HasElements||e.Attributes().Any(a=>!a.IsNamespaceDeclaration))||palette.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Unsupported palette entry structure.");
            if(palette.Elements().Count()>65536)throw new InvalidDataException("Color palette count limit exceeded.");
        }
        if (!Enum.TryParse<DeviceColorSpace>(xml.RequireAttribute("Type"), true, out var type) || !Enum.IsDefined(type)) throw new InvalidDataException("Unknown device color space.");
        return new(type, xml.Attribute("BitsPerComponent") is { } bits ? int.Parse(bits.Value, CultureInfo.InvariantCulture) : 8,
            xml.Element(OfdXml.Namespace + "Palette")?.Elements(OfdXml.Namespace + "CV").Select(e => OfdColor.ParseChannels(e.Value)),
            (string?)xml.Attribute("Profile"));
    }
    public XElement ToXml(OfdId id)
    {
        id.Validate();
        return OfdXml.Element("ColorSpace", new XAttribute("ID", id), new XAttribute("Type", Type), new XAttribute("BitsPerComponent", BitsPerComponent),
            Profile is null ? null : new XAttribute("Profile", Profile), Palette.Count == 0 ? null : OfdXml.Element("Palette", Palette.Select(p => OfdXml.Element("CV", string.Join(' ', p)))));
    }
}

/// <summary>Basic channels or palette index only. Gradients/patterns must not silently become solid colors.</summary>
public sealed class OfdColor
{
    private readonly XElement? complex;
    // Metadata belongs to this immutable XML snapshot, never a resource scope.
    // Retain parsed geometry (or its error) once; endpoints still resolve their
    // ColorSpace references at each reader/scene use. Basic colors allocate none.
    private readonly Lazy<AxialShading>? axialMetadata;
    private readonly Lazy<RadialShading>? radialMetadata;
    public bool IsBasic => complex is null;
    public IReadOnlyList<int>? Values { get; }
    public int? Index { get; }
    public OfdId? ColorSpace { get; }
    public byte Alpha { get; }
    public OfdColor(IEnumerable<int>? values = null, int? index = null, OfdId? colorSpace = null, byte alpha = 255)
    {
        Values = values is null ? null : Array.AsReadOnly(values.ToArray());
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
        colorSpace?.Validate(); Index = index; ColorSpace = colorSpace; Alpha = alpha;
    }
    public static OfdColor Parse(XElement element)
    {
        if (element.Name.Namespace != OfdXml.Namespace) throw new InvalidDataException("Expected OFD color element.");
        if (element.Elements().Any()||element.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not("Value" or "Index" or "ColorSpace" or "Alpha")))||!string.IsNullOrWhiteSpace(element.Value)) return new OfdColor(element);
        return new(element.Attribute("Value") is { } values ? ParseChannels(values.Value) : null,
            element.Attribute("Index") is { } index ? int.Parse(index.Value, CultureInfo.InvariantCulture) : null,
            element.Attribute("ColorSpace") is { } space ? OfdId.Parse(space.Value) : null,
            element.Attribute("Alpha") is { } alpha ? byte.Parse(alpha.Value, CultureInfo.InvariantCulture) : (byte)255);
    }
    private OfdColor(XElement element)
    {
        var snapshot = new XElement(element); complex = snapshot;
        Alpha = element.Attribute("Alpha") is { } alpha ? byte.Parse(alpha.Value, CultureInfo.InvariantCulture) : (byte)255;
        ColorSpace = element.Attribute("ColorSpace") is { } space ? OfdId.Parse(space.Value) : null;
        axialMetadata = new(() => AxialShading.ParseColor(snapshot), LazyThreadSafetyMode.ExecutionAndPublication);
        radialMetadata = new(() => RadialShading.ParseColor(snapshot), LazyThreadSafetyMode.ExecutionAndPublication);
    }
    /// <summary>Presence of a declared axial node; ReadAxial validates its bounded structure.</summary>
    public bool HasAxialShading=>complex?.Element(OfdXml.Namespace+"AxialShd")!=null;
    public static OfdColor FromAxial(AxialShading shading,byte alpha=255)
    {ArgumentNullException.ThrowIfNull(shading);return new OfdColor(OfdXml.Element("FillColor",new XAttribute("Alpha",alpha),shading.ToXml()));}
    /// <summary>Presence of a declared radial node, not validation of its structure.</summary>
    public bool HasRadialShading=>complex?.Element(OfdXml.Namespace+"RadialShd")!=null;
    public static OfdColor FromRadial(RadialShading shading,byte alpha=255)
    {ArgumentNullException.ThrowIfNull(shading);return new OfdColor(OfdXml.Element("FillColor",new XAttribute("Alpha",alpha),shading.ToXml()));}
    public bool HasTilingPattern=>complex?.Element(OfdXml.Namespace+"Pattern")!=null;
    public static OfdColor FromPattern(TilingPattern pattern,byte alpha=255)
    {ArgumentNullException.ThrowIfNull(pattern);return new OfdColor(OfdXml.Element("FillColor",new XAttribute("Alpha",alpha),pattern.ToXml()));}
    public TilingPattern ReadPattern()=>complex!=null?TilingPattern.ParseColor(complex):throw new NotSupportedException("This color is basic, not a tiling pattern.");
    public RadialShading ReadRadial()=>complex!=null?radialMetadata!.Value:throw new NotSupportedException("This color is basic, not radial paint.");
    public AxialShading ReadAxial()=>complex!=null?axialMetadata!.Value:throw new NotSupportedException("This color is basic, not axial paint.");
    internal static int[] ParseChannels(string text)
    {
        // Every supported device space has at most four channels; do not split an
        // attacker-controlled multi-megabyte Value into millions of string objects.
        var result=new List<int>(4);var remaining=text.AsSpan();
        while(!remaining.IsEmpty)
        {
            remaining=remaining.TrimStart();if(remaining.IsEmpty)break;if(result.Count==4)throw new InvalidDataException("Color channel count exceeds four.");
            var end=0;while(end<remaining.Length&&!char.IsWhiteSpace(remaining[end]))end++;var token=remaining[..end];var hex=token[0]=='#';
            result.Add(int.Parse(hex?token[1..]:token,hex?NumberStyles.AllowHexSpecifier:NumberStyles.None,CultureInfo.InvariantCulture));remaining=remaining[end..];
        }
        return result.ToArray();
    }
    public Rgba Resolve(ColorSpaceDefinition space, bool approximateDeviceCmyk = false)
    {
        if (!IsBasic) throw new NotSupportedException("Complex or unknown color structure is unsupported; raw color XML is preserved.");
        if (space.Profile is not null) throw new NotSupportedException("ICC profile color conversion is not implemented.");
        var values = Values ?? (Index is { } index ? index < space.Palette.Count ? space.Palette[index] : throw new InvalidDataException("Palette index is out of range.") : new int[space.Components]);
        space.ValidateValues(values);
        var maximum = (1 << space.BitsPerComponent) - 1d;
        byte Scale(double v) => (byte)Math.Round(v * 255, MidpointRounding.AwayFromZero);
        if (space.Type == DeviceColorSpace.GRAY) { var gray = Scale(values[0] / maximum); return new(gray, gray, gray, Alpha); }
        if (space.Type == DeviceColorSpace.RGB) return new(Scale(values[0] / maximum), Scale(values[1] / maximum), Scale(values[2] / maximum), Alpha);
        if (!approximateDeviceCmyk) throw new NotSupportedException("CMYK preview needs explicit approximateDeviceCmyk=true; ICC/print conversion is not implemented.");
        var black = values[3] / maximum;
        return new(Scale((1 - values[0] / maximum) * (1 - black)), Scale((1 - values[1] / maximum) * (1 - black)), Scale((1 - values[2] / maximum) * (1 - black)), Alpha);
    }
    public XElement ToXml(string name)
    {
        if (complex is not null) { var copy = new XElement(complex); copy.Name = OfdXml.Namespace + name; return copy; }
        return OfdXml.Element(name,
        Values is null ? null : new XAttribute("Value", string.Join(' ', Values)), Index is null ? null : new XAttribute("Index", Index),
        ColorSpace is null ? null : new XAttribute("ColorSpace", ColorSpace), new XAttribute("Alpha", Alpha));
    }
}

public sealed record ResolvedGraphicStyle(double LineWidth, string Join, string Cap, double DashOffset,
    IReadOnlyList<double> DashPattern, double MiterLimit, Rgba Fill, Rgba Stroke, bool Visible, byte Alpha);
