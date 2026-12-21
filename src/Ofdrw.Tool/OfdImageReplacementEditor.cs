using System.Security.Cryptography;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public sealed record ImageResourceDeclaration(string ResourcePart,OfdId Id,string Type,string? Format,string DataPath);
public sealed record ImageResourceChange(string ResourcePart,OfdId Id,string PreviousDataPath,string DataPath,string Format,int Width,int Height,int Bytes,string SHA256);
public sealed record ImageReplacementLimits(int MaxChanges=32,int MaxOperations=128,int MaxImageBytes=8*1024*1024,int MaxPixels=4*1024*1024,int MaxDecodeAttempts=16,long MaxInputWork=256L*1024*1024,long MaxPackageBytes=64L*1024*1024,int MaxParts=10000);

/// <summary>Explicit replacement of one declared Image resource, affecting every use of that declaration.
/// A fresh payload path isolates other declarations sharing the old bytes. Geometry and other parts stay
/// unchanged; old payloads are retained, so this is not redaction. No image discovery or network access.</summary>
public sealed class OfdImageReplacementEditor
{
    private readonly OfdReader reader;private readonly ImageReplacementLimits limits;
    private readonly Dictionary<string,XDocument> xmls=new(StringComparer.Ordinal);
    private readonly Dictionary<string,byte[]> encoded=new(StringComparer.Ordinal),payloads=new(StringComparer.Ordinal);
    private readonly Dictionary<(string,OfdId),ImageResourceChange> changes=[];
    private readonly ResourcePartInspection resources;private readonly HashSet<string> reserved,otherRoles=new(StringComparer.Ordinal){"OFD.xml"};
    private long work;private int operations,decodes;
    public OfdImageReplacementEditor(OfdReader reader,ImageReplacementLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;this.limits=limits??new();var l=this.limits;
        if(l.MaxChanges is<1 or>32||l.MaxOperations is<1 or>256||l.MaxImageBytes is<1 or>8*1024*1024||l.MaxPixels is<1 or>4*1024*1024||l.MaxDecodeAttempts is<1 or>32||l.MaxInputWork is<1 or>512L*1024*1024||l.MaxPackageBytes is<1 or>64L*1024*1024||l.MaxParts is<1 or>10000)throw new ArgumentOutOfRangeException(nameof(limits));
        var bytes=reader.Parts.Sum(reader.GetPartLength);if(bytes>l.MaxPackageBytes||reader.Parts.Count>l.MaxParts)throw new InvalidDataException("Image edit source package budget exceeded.");Charge(bytes);
        _=new OfdNavigationEditor(reader); // canonical unsigned unrestricted single-document admission
        if(reader.GetPageCount()>2048||reader.GetDocument().Templates.Count>1024)throw new InvalidDataException("Image edit page/template bound exceeded.");
        otherRoles.Add(reader.GetDocumentPath());for(var n=1;n<=reader.GetPageCount();n++)otherRoles.Add(reader.GetPagePath(n));
        foreach(var t in reader.GetDocument().Templates)otherRoles.Add(reader.GetTemplatePath(t.Id));
        foreach(var a in reader.GetAttachments())if(a.PartPath is{}p)otherRoles.Add(p);
        foreach(var t in reader.GetCustomTags()){otherRoles.Add(t.PartPath);if(t.SchemaPartPath is{}p)otherRoles.Add(p);}
        if(reader.GetDocument().Annotations is{}ann)
        {
            var index=PackagePath.Resolve(PackagePath.Directory(reader.GetDocumentPath()),ann.Trim());otherRoles.Add(index);
            foreach(var page in OfdXml.RequireRoot(Read(index),"Annotations").Elements())
            {
                var files=page.Elements(OfdXml.Namespace+"FileLoc").ToArray();
                if(page.Name!=OfdXml.Namespace+"Page"||files.Length!=1||page.Elements().Count()!=1)throw new NotSupportedException("Ambiguous annotation index during image editing.");
                otherRoles.Add(PackagePath.Resolve(PackagePath.Directory(index),files[0].Value.Trim()));
            }
        }
        resources=ResourcePartInspector.Inspect(reader,Read);otherRoles.UnionWith(resources.Payloads);
        reserved=reader.Parts.Concat(otherRoles).Concat(resources.Parts).ToHashSet(StringComparer.Ordinal);
    }
    private void Begin(){if(operations>=limits.MaxOperations)throw new InvalidDataException("Image edit operation budget exceeded.");operations++;}
    private void Charge(long cost){if(cost<0||cost>limits.MaxInputWork-work)throw new InvalidDataException("Image edit cumulative input/copy budget exceeded.");work+=cost;}
    private XDocument Read(string path)
    {
        if(xmls.TryGetValue(path,out var xml))return xml;
        Charge(reader.GetPartLength(path));using var s=new MemoryStream(reader.ReadPart(path),false);xml=OfdXml.Load(s);
        if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Image editing requires canonical2016 XML.");xmls.Add(path,xml);return xml;
    }
    private static IEnumerable<XElement> Rows(XDocument xml)=>OfdXml.RequireRoot(xml,"Res").Elements(OfdXml.Namespace+"MultiMedias").Elements(OfdXml.Namespace+"MultiMedia");
    private long Length(string path)=>encoded.TryGetValue(path,out var b)?b.LongLength:reader.GetPartLength(path);
    private static string DataPath(string path,XDocument xml,XElement row)=>PackagePath.Resolve(PackagePath.ResolveDirectory(PackagePath.Directory(path),(string?)xml.Root!.Attribute("BaseLoc")??"."),row.RequiredText("MediaFile"));
    public IReadOnlyList<ImageResourceDeclaration> GetDeclarations()
    {
        Begin();Charge(resources.Parts.Sum(Length));var result=new List<ImageResourceDeclaration>();
        foreach(var path in resources.Parts.Order(StringComparer.Ordinal))foreach(var row in Rows(xmls[path]))
        {if(result.Count>=10000)throw new InvalidDataException("Image declaration count exceeded.");result.Add(new(path,OfdId.Parse(row.RequireAttribute("ID")),row.RequireAttribute("Type"),(string?)row.Attribute("Format"),DataPath(path,xmls[path],row)));}
        return result.AsReadOnly();
    }
    public IReadOnlyList<ImageResourceChange> Changes=>Array.AsReadOnly(changes.Values.ToArray());
    /// <summary>Expected old canonical payload path is an ordinal precondition, not a digest or authenticity check.
    /// Input is fully decoded within existing PNG/JPEG subsets before commit; geometry is never resized.
    /// Failed attempts consume operation/input/decode allowances but leave prior accepted changes intact.</summary>
    public OfdImageReplacementEditor Replace(string resourcePart,OfdId id,string expectedDataPath,ReadOnlySpan<byte> image)
    {
        Begin();id.Validate();ArgumentNullException.ThrowIfNull(resourcePart);ArgumentNullException.ThrowIfNull(expectedDataPath);
        if(PackagePath.Resolve("",resourcePart)!=resourcePart||PackagePath.Resolve("",expectedDataPath)!=expectedDataPath)throw new ArgumentException("Use exact canonical paths returned by declaration inspection.");
        if(!resources.Parts.Contains(resourcePart))throw new KeyNotFoundException("Undeclared resource part.");
        if(otherRoles.Contains(resourcePart))throw new NotSupportedException("Resource XML aliases another document or payload role.");
        if(changes.Count>=limits.MaxChanges||changes.ContainsKey((resourcePart,id)))throw new InvalidDataException("Image change limit or duplicate selected declaration.");
        var xml=xmls[resourcePart];var rows=Rows(xml).Where(e=>OfdId.Parse(e.RequireAttribute("ID"))==id).ToArray();if(rows.Length!=1)throw new KeyNotFoundException("Missing or ambiguous image declaration.");var row=rows[0];
        if(row.RequireAttribute("Type")!="Image"||row.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not("ID"or"Type"or"Format")))||row.Elements().Count()!=1||row.Elements().Single().Name!=OfdXml.Namespace+"MediaFile"||row.Elements().Single().HasAttributes||row.Elements().Single().HasElements||row.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Only a plain Image/MediaFile declaration can be replaced.");
        var old=DataPath(resourcePart,xml,row);if(old!=expectedDataPath)throw new ArgumentException("Expected source image path does not match declaration.");
        if(image.Length<1||image.Length>limits.MaxImageBytes)throw new InvalidDataException("Replacement image byte limit exceeded.");Charge(3L*image.Length);
        if(decodes>=limits.MaxDecodeAttempts)throw new InvalidDataException("Replacement image decode-attempt limit exceeded.");decodes++;
        string format;int width,height;
        if(image.StartsWith(new byte[]{255,216}))
        {var d=Ofdrw.Imaging.JpegDecoder.Decode(image,new(MaxBytes:limits.MaxImageBytes,MaxPixels:limits.MaxPixels,MaxCoefficientBytes:32*1024*1024,MaxWork:32*1024*1024));format="JPEG";width=d.Width;height=d.Height;}
        else{var d=Ofdrw.Imaging.PngImage.Decode(image,limits.MaxPixels);format="PNG";width=d.Width;height=d.Height;}
        var bytes=image.ToArray();var hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();var dir=PackagePath.Directory(reader.GetDocumentPath());var stem=(dir.Length==0?"":dir+"/")+"Res/OfdrwNet-Image-"+hash;var suffix=format=="PNG"?".png":".jpg";var path=stem+suffix;
        for(var i=1;reserved.Contains(path);i++)path=stem+"-"+i.ToString(System.Globalization.CultureInfo.InvariantCulture)+suffix;
        var cost=XmlSnapshot.Measure(xml,100000,1024*1024);Charge(cost.Characters*12);var proposed=new XDocument(xml);var selected=Rows(proposed).Single(e=>OfdId.Parse(e.RequireAttribute("ID"))==id);selected.SetAttributeValue("Format",format);selected.Element(OfdXml.Namespace+"MediaFile")!.Value="/"+path;
        var data=OfdXml.Serialize(proposed);if(data.Length>8*1024*1024)throw new InvalidDataException("Replacement resource XML exceeds8MiB.");Charge(data.Length);
        var total=reader.Parts.Sum(p=>p==resourcePart?data.LongLength:Length(p))+payloads.Values.Sum(p=>(long)p.Length)+bytes.LongLength;
        if(total>limits.MaxPackageBytes||reader.Parts.Count+payloads.Count+1>limits.MaxParts)throw new InvalidDataException("Replacement output package bound exceeded.");
        xmls[resourcePart]=proposed;encoded[resourcePart]=data;payloads.Add(path,bytes);reserved.Add(path);changes.Add((resourcePart,id),new(resourcePart,id,old,path,format,width,height,bytes.Length,hash));return this;
    }
    public OfdPackageBuilder Build()
    {
        Begin();var total=reader.Parts.Sum(Length)+payloads.Values.Sum(v=>(long)v.Length);if(total>limits.MaxPackageBytes)throw new InvalidDataException("Replacement output package bound exceeded.");Charge(2*total);
        var result=new OfdPackageBuilder();foreach(var path in reader.Parts)result.AddPart(path,encoded.TryGetValue(path,out var data)?data:reader.ReadPart(path));foreach(var p in payloads)result.AddPart(p.Key,p.Value);
        using var stream=new MemoryStream();result.Write(stream);stream.Position=0;using var fresh=OfdReader.Open(stream);
        foreach(var c in changes.Values)
        {
            Charge(Length(c.ResourcePart)+c.Bytes);var xml=fresh.ReadXmlPart(c.ResourcePart);var row=Rows(xml).Single(e=>OfdId.Parse(e.RequireAttribute("ID"))==c.Id);
            if(DataPath(c.ResourcePart,xml,row)!=c.DataPath||row.RequireAttribute("Format")!=c.Format||Convert.ToHexString(SHA256.HashData(fresh.ReadPart(c.DataPath))).ToLowerInvariant()!=c.SHA256)throw new InvalidDataException("Completed image binding mismatch.");
        }
        return result;
    }
}
