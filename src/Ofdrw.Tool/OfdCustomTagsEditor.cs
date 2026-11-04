using System.Security.Cryptography;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Surgical unsigned, unrestricted single-document custom XML updates.
/// No page/object IDs change. Old unreferenced index/payloads remain, not redaction.</summary>
public sealed class OfdCustomTagsEditor
{
    private readonly OfdReader reader;
    private readonly string documentPath;
    public OfdCustomTagsEditor(OfdReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;
        reader.RequireNoEntryManifestForEditing();
        if(reader.Root.Documents.Count!=1||reader.Root.Version is not("1.0"or"1.1"or"1.2")||reader.Root.DocType!="OFD"||reader.Root.Documents.Any(d=>d.Signatures!=null))throw new NotSupportedException("Custom XML editing requires one supported unsigned document.");
        reader.RequireUnrestrictedPermissions(0,"Custom XML editing");documentPath=reader.GetDocumentPath();var xml=Canonical(documentPath);var root=xml.Root!;
        if(root.Attributes().Any(a=>!a.IsNamespaceDeclaration)||root.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("CommonData"or"Permissions"or"VPreferences"or"Pages"or"Outlines"or"Bookmarks"or"Annotations"or"Attachments"or"CustomTags")))throw new NotSupportedException("Unsupported document semantics for custom XML editing.");
        if(Canonical("OFD.xml").Descendants().Any(e=>e.Name.LocalName=="Signatures"))throw new NotSupportedException("Custom XML editing refuses all signature markers.");
        if(reader.GetAttachments().Any(a=>a.PartPath==documentPath))throw new NotSupportedException("Custom XML editing refuses a Document.xml attachment alias.");
        if(reader.GetCustomTags().Any(t=>t.PartPath==documentPath||t.SchemaPartPath==documentPath))throw new NotSupportedException("Custom XML editing refuses a data/schema alias of Document.xml.");if(reader.Parts.Count>10000||reader.Parts.Sum(reader.GetPartLength)>64*1024*1024)throw new InvalidDataException("Custom XML editing source part/byte budget exceeded.");
    }
    private XDocument Canonical(string path)
    {using var stream=new MemoryStream(reader.ReadPart(path),false);var xml=OfdXml.Load(stream);if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Canonical2016 OFD declarations required.");return xml;}
    public OfdPackageBuilder Build(IEnumerable<CustomTagContent> contents)
    {
        ArgumentNullException.ThrowIfNull(contents);var items=contents.Take(65).ToArray();if(items.Length>64||items.Any(c=>c==null))throw new InvalidDataException("Custom XML catalog requires at most64 nonnull entries.");reader.RequireUnrestrictedPermissions(0,"Custom XML editing");
        long expanded=0;foreach(var c in items){expanded+=(long)c.DataLength+c.SchemaLength;if(expanded>16*1024*1024)throw new InvalidDataException("Custom XML input total exceeds16MiB.");}
        var xml=Canonical(documentPath);var root=xml.Root!;root.Elements(OfdXml.Namespace+"CustomTags").Remove();var parts=new Dictionary<string,byte[]>(StringComparer.Ordinal);var directory=PackagePath.Directory(documentPath);var parent=directory.Length==0?"":directory+"/";var occupied=reader.Parts.Where(p=>p.StartsWith(parent,StringComparison.Ordinal)).Select(p=>p[parent.Length..].Split('/')[0]).ToHashSet(StringComparer.Ordinal);string prefix="";
        if(items.Length>0)
        {
            for(var i=0;i<=10000;i++){var name="CustomTags_"+i.ToString("D4",System.Globalization.CultureInfo.InvariantCulture);if(!occupied.Contains(name)){prefix=PackagePath.Resolve(directory,name);break;}}
            if(prefix.Length==0)throw new InvalidDataException("Custom XML output path budget exhausted.");var tags=new List<OfdCustomTag>();var index=prefix+"/CustomTags.xml";
            string Part(byte[] bytes,string role)
            {var path=prefix+"/"+role+"-"+Convert.ToHexString(SHA256.HashData(bytes))+".xml";if(!parts.TryGetValue(path,out var old))parts.Add(path,bytes);else if(!old.AsSpan().SequenceEqual(bytes))throw new InvalidDataException("Conflicting XML payload digest.");return path;}
            foreach(var c in items){var data=Part(c.GetData(),"data");var schema=c.GetSchema()is{}s?Part(s,"schema"):null;tags.Add(new(c.TypeId,"/"+data,c.NameSpace,schema==null?null:"/"+schema));}
            parts.Add(index,OfdXml.Serialize(new OfdCustomTags(tags).ToXml()));root.Add(OfdXml.Element("CustomTags","/"+index));
        }
        if(reader.Parts.Count+parts.Count>10000)throw new InvalidDataException("Custom XML output part budget exceeded.");var result=new OfdPackageBuilder();long size=0;
        void Add(string p,byte[] b){if(b.LongLength>64*1024*1024-size)throw new InvalidDataException("Custom XML output bytes exceed64MiB.");size+=b.LongLength;result.AddPart(p,b);}
        foreach(var p in reader.Parts)Add(p,p==documentPath?OfdXml.Serialize(xml):reader.ReadPart(p,64*1024*1024-size));foreach(var p in parts)Add(p.Key,p.Value);return result;
    }
}
