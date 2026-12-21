using System.Globalization;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One file entry inside an OFD <c>DocVersion.xml</c> manifest (GB/T 33190-2016 §18).</summary>
public sealed record OfdDocVersionFile(string Id, string Location);

/// <summary>Parsed/writable OFD <c>DocVersion.xml</c> model (GB/T 33190-2016 §18).</summary>
public sealed record OfdDocVersion(
    string Id,
    string? Version,
    string? Name,
    string? CreationDate,
    IReadOnlyList<OfdDocVersionFile> Files,
    string DocRoot)
{
    public static OfdDocVersion Parse(XDocument doc)
    {
        var root = OfdXml.RequireRoot(doc, "DocVersion");
        var id = root.RequireAttribute("ID");
        var version = (string?)root.Attribute("Version");
        var name = (string?)root.Attribute("Name");
        var creationDate = (string?)root.Attribute("CreationDate");
        var filesEl = root.Element(OfdXml.Namespace + "FileList");
        var files = new List<OfdDocVersionFile>();
        if (filesEl is not null)
        {
            foreach (var f in filesEl.Elements(OfdXml.Namespace + "File"))
                files.Add(new OfdDocVersionFile(f.RequireAttribute("ID"), f.Value));
        }
        var docRootEl = root.Element(OfdXml.Namespace + "DocRoot")
            ?? throw new InvalidDataException("DocVersion.xml missing required DocRoot element.");
        return new OfdDocVersion(id, version, name, creationDate, files.AsReadOnly(), docRootEl.Value);
    }

    public XDocument ToXml()
    {
        var root = OfdXml.Element("DocVersion", new XAttribute("ID", Id));
        if (Version is not null) root.SetAttributeValue("Version", Version);
        if (Name is not null) root.SetAttributeValue("Name", Name);
        if (CreationDate is not null) root.SetAttributeValue("CreationDate", CreationDate);
        var fileList = OfdXml.Element("FileList");
        foreach (var f in Files)
            fileList.Add(OfdXml.Element("File", new XAttribute("ID", f.Id), f.Location));
        root.Add(fileList);
        root.Add(OfdXml.Element("DocRoot", DocRoot));
        return OfdXml.Document(root);
    }
}

/// <summary>One property entry inside an external <c>Extensions.xml</c> record (GB/T 33190-2016 §17).</summary>
public sealed record OfdExtensionProperty(string Name, string Value, string? Type = null);

/// <summary>One extension record inside an external <c>Extensions.xml</c> document.</summary>
public sealed record OfdExtensionEntry(
    string AppName,
    string RefId,
    IReadOnlyList<OfdExtensionProperty> Properties,
    string? Company = null,
    string? AppVersion = null,
    string? Date = null,
    string? Data = null,
    string? ExtendData = null);

/// <summary>External <c>Extensions.xml</c> container (GB/T 33190-2016 §17).</summary>
public sealed record OfdExternalExtensions(IReadOnlyList<OfdExtensionEntry> Entries)
{
    public static OfdExternalExtensions Parse(XDocument doc)
    {
        var root = OfdXml.RequireRoot(doc, "Extensions");
        var list = new List<OfdExtensionEntry>();
        foreach (var e in root.Elements(OfdXml.Namespace + "Extension"))
        {
            var props = new List<OfdExtensionProperty>();
            foreach (var p in e.Elements(OfdXml.Namespace + "Property"))
                props.Add(new OfdExtensionProperty(p.RequireAttribute("Name"), p.Value, (string?)p.Attribute("Type")));
            list.Add(new OfdExtensionEntry(
                e.RequireAttribute("AppName"),
                e.RequireAttribute("RefId"),
                props.AsReadOnly(),
                (string?)e.Attribute("Company"),
                (string?)e.Attribute("AppVersion"),
                (string?)e.Attribute("Date"),
                e.Element(OfdXml.Namespace + "Data")?.Value,
                e.Element(OfdXml.Namespace + "ExtendData")?.Value));
        }
        return new OfdExternalExtensions(list.AsReadOnly());
    }

    public XDocument ToXml()
    {
        var root = OfdXml.Element("Extensions");
        foreach (var entry in Entries)
        {
            var e = OfdXml.Element("Extension",
                new XAttribute("AppName", entry.AppName),
                new XAttribute("RefId", entry.RefId));
            if (entry.Company is not null) e.SetAttributeValue("Company", entry.Company);
            if (entry.AppVersion is not null) e.SetAttributeValue("AppVersion", entry.AppVersion);
            if (entry.Date is not null) e.SetAttributeValue("Date", entry.Date);
            foreach (var p in entry.Properties)
            {
                var pe = OfdXml.Element("Property", new XAttribute("Name", p.Name), p.Value);
                if (p.Type is not null) pe.SetAttributeValue("Type", p.Type);
                e.Add(pe);
            }
            if (entry.Data is not null) e.Add(OfdXml.Element("Data", entry.Data));
            if (entry.ExtendData is not null) e.Add(OfdXml.Element("ExtendData", entry.ExtendData));
            root.Add(e);
        }
        return OfdXml.Document(root);
    }
}

/// <summary>OFD <c>MultiMedia</c> resource descriptor supporting Image, Audio, and Video types (GB/T 33190-2016 §7.8).</summary>
public sealed record OfdMultiMediaResource(OfdId Id, string Type, string MediaFile, string? Format = null)
{
    public static OfdMultiMediaResource Parse(XElement el)
    {
        if (el.Name != OfdXml.Namespace + "MultiMedia")
            throw new InvalidDataException("Expected OFD MultiMedia element.");
        var id = OfdId.Parse(el.RequireAttribute("ID"));
        var type = el.RequireAttribute("Type");
        if (type is not ("Image" or "Audio" or "Video"))
            throw new InvalidDataException($"Unsupported MultiMedia Type '{type}'.");
        var file = el.Element(OfdXml.Namespace + "MediaFile")?.Value
            ?? throw new InvalidDataException("MultiMedia missing MediaFile.");
        return new OfdMultiMediaResource(id, type, file, (string?)el.Attribute("Format"));
    }

    public XElement ToXml()
    {
        Id.Validate();
        var el = OfdXml.Element("MultiMedia",
            new XAttribute("ID", Id),
            new XAttribute("Type", Type),
            OfdXml.Element("MediaFile", MediaFile));
        if (Format is not null) el.SetAttributeValue("Format", Format);
        return el;
    }
}

/// <summary>Additional OFD TextObject typography attributes (GB/T 33190-2016 §11.3).</summary>
public sealed record OfdTextStyleExtras(int? Weight = null, bool? Italic = null, bool? Cover = null)
{
    public void ApplyTo(XElement textObjectElement)
    {
        if (Weight is { } w) textObjectElement.SetAttributeValue("Weight", w.ToString(CultureInfo.InvariantCulture));
        if (Italic is { } it) textObjectElement.SetAttributeValue("Italic", it ? "true" : "false");
        if (Cover is { } cv) textObjectElement.SetAttributeValue("Cover", cv ? "true" : "false");
    }

    public static OfdTextStyleExtras Parse(XElement el) => new(
        el.Attribute("Weight") is { } wa ? int.Parse(wa.Value, CultureInfo.InvariantCulture) : null,
        el.Attribute("Italic") is { } ia ? System.Xml.XmlConvert.ToBoolean(ia.Value) : null,
        el.Attribute("Cover") is { } ca ? System.Xml.XmlConvert.ToBoolean(ca.Value) : null);
}

/// <summary>OFD ImageObject <c>Border</c> descriptor (GB/T 33190-2016 §10).</summary>
public sealed record OfdImageBorder(
    double LineWidth = 0.353,
    double? HorizontalCornerRadius = null,
    double? VerticalCornerRadius = null,
    RgbColor? BorderColor = null)
{
    public XElement ToXml()
    {
        var el = OfdXml.Element("Border", new XAttribute("LineWidth", OfdXml.Number(LineWidth)));
        if (HorizontalCornerRadius is { } hx) el.SetAttributeValue("HorizonalCornerRadius", OfdXml.Number(hx));
        if (VerticalCornerRadius is { } vy) el.SetAttributeValue("VerticalCornerRadius", OfdXml.Number(vy));
        if (BorderColor is not null) el.Add(BorderColor.ToElement("BorderColor"));
        return el;
    }

    public static OfdImageBorder Parse(XElement el)
    {
        if (el.Name != OfdXml.Namespace + "Border") throw new InvalidDataException("Expected OFD Border element.");
        var lw = el.Attribute("LineWidth") is { } a ? OfdXml.ParseNumber(a.Value) : 0.353;
        var hx = el.Attribute("HorizonalCornerRadius") is { } h ? OfdXml.ParseNumber(h.Value) : (double?)null;
        var vy = el.Attribute("VerticalCornerRadius") is { } v ? OfdXml.ParseNumber(v.Value) : (double?)null;
        RgbColor? col = null;
        if (el.Element(OfdXml.Namespace + "BorderColor") is { } bc && bc.Attribute("Value") is { } cv)
        {
            var parts = cv.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3)
                col = new RgbColor(byte.Parse(parts[0], CultureInfo.InvariantCulture), byte.Parse(parts[1], CultureInfo.InvariantCulture), byte.Parse(parts[2], CultureInfo.InvariantCulture));
        }
        return new OfdImageBorder(lw, hx, vy, col);
    }
}

/// <summary>One vertex of a Gouraud or LaGouraud triangle mesh shading (GB/T 33190-2016 §8.3.4.4 / §8.3.4.5).</summary>
public sealed record OfdMeshVertex(double X, double Y, RgbColor Color, int? EdgeFlag = null);

/// <summary>OFD <c>GouraudShd</c> triangle mesh gradient model (GB/T 33190-2016 §8.3.4.4).</summary>
public sealed record OfdGouraudShading(
    IReadOnlyList<OfdMeshVertex> Vertices,
    int? Extend = null,
    RgbColor? BackColor = null)
{
    public XElement ToXml()
    {
        var root = OfdXml.Element("GouraudShd");
        if (Extend is { } ext) root.SetAttributeValue("Extend", ext.ToString(CultureInfo.InvariantCulture));
        foreach (var v in Vertices)
        {
            var ve = OfdXml.Element("Vertex",
                new XAttribute("X", OfdXml.Number(v.X)),
                new XAttribute("Y", OfdXml.Number(v.Y)),
                v.Color.ToElement("Color"));
            if (v.EdgeFlag is { } ef) ve.SetAttributeValue("EdgeFlag", ef.ToString(CultureInfo.InvariantCulture));
            root.Add(ve);
        }
        if (BackColor is not null) root.Add(BackColor.ToElement("BackColor"));
        return root;
    }

    public static OfdGouraudShading Parse(XElement el)
    {
        if (el.Name != OfdXml.Namespace + "GouraudShd") throw new InvalidDataException("Expected OFD GouraudShd.");
        var ext = el.Attribute("Extend") is { } e ? int.Parse(e.Value, CultureInfo.InvariantCulture) : (int?)null;
        var verts = el.Elements(OfdXml.Namespace + "Vertex").Select(ParseVertex).ToArray();
        var back = el.Element(OfdXml.Namespace + "BackColor") is { } b ? ParseRgb(b) : null;
        return new OfdGouraudShading(verts, ext, back);
    }

    internal static OfdMeshVertex ParseVertex(XElement v) => new(
        OfdXml.ParseNumber(v.RequireAttribute("X")),
        OfdXml.ParseNumber(v.RequireAttribute("Y")),
        ParseRgb(v.RequireElement("Color")),
        v.Attribute("EdgeFlag") is { } ef ? int.Parse(ef.Value, CultureInfo.InvariantCulture) : null);

    internal static RgbColor ParseRgb(XElement c)
    {
        var parts = c.RequireAttribute("Value").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) throw new InvalidDataException("Invalid mesh Color Value.");
        return new RgbColor(
            byte.Parse(parts[0], CultureInfo.InvariantCulture),
            byte.Parse(parts[1], CultureInfo.InvariantCulture),
            byte.Parse(parts[2], CultureInfo.InvariantCulture));
    }
}

/// <summary>OFD <c>LaGouraudShd</c> lattice Gouraud shading model (GB/T 33190-2016 §8.3.4.5).</summary>
public sealed record OfdLaGouraudShading(
    int VerticesPerRow,
    IReadOnlyList<OfdMeshVertex> Vertices,
    int? Extend = null,
    RgbColor? BackColor = null)
{
    public XElement ToXml()
    {
        var root = OfdXml.Element("LaGouraudShd", new XAttribute("VerticesPerRow", VerticesPerRow.ToString(CultureInfo.InvariantCulture)));
        if (Extend is { } ext) root.SetAttributeValue("Extend", ext.ToString(CultureInfo.InvariantCulture));
        foreach (var v in Vertices)
        {
            root.Add(OfdXml.Element("Vertex",
                new XAttribute("X", OfdXml.Number(v.X)),
                new XAttribute("Y", OfdXml.Number(v.Y)),
                v.Color.ToElement("Color")));
        }
        if (BackColor is not null) root.Add(BackColor.ToElement("BackColor"));
        return root;
    }

    public static OfdLaGouraudShading Parse(XElement el)
    {
        if (el.Name != OfdXml.Namespace + "LaGouraudShd") throw new InvalidDataException("Expected OFD LaGouraudShd.");
        var vpr = int.Parse(el.RequireAttribute("VerticesPerRow"), CultureInfo.InvariantCulture);
        var ext = el.Attribute("Extend") is { } e ? int.Parse(e.Value, CultureInfo.InvariantCulture) : (int?)null;
        var verts = el.Elements(OfdXml.Namespace + "Vertex").Select(OfdGouraudShading.ParseVertex).ToArray();
        var back = el.Element(OfdXml.Namespace + "BackColor") is { } b ? OfdGouraudShading.ParseRgb(b) : null;
        return new OfdLaGouraudShading(vpr, verts, ext, back);
    }
}
