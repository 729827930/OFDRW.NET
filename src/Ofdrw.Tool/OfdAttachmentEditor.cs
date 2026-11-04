using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public sealed record AttachmentEditLimits(int MaxOperations=1024,int MaxParts=10000,long MaxOutputBytes=64*1024*1024,long MaxInputWork=128*1024*1024);

/// <summary>Lossless part-copy editing of attachment references in one unsigned canonical document.
/// Original payloads/indexes remain unlinked in the package when replaced/removed; this is not redaction.
/// Display names need not be unique and never become filesystem paths. All operations target opaque IDs.</summary>
public sealed class OfdAttachmentEditor
{
    private sealed record Item(OfdAttachment Metadata,byte[]? Data=null);
    private readonly OfdReader reader;
    private readonly AttachmentEditLimits limits;
    private readonly List<Item> items;
    private readonly HashSet<string> reserved;
    private readonly string indexPath,documentPath;
    private readonly long originalBytes;
    private long work;
    private int operations,sequence;
    public OfdAttachmentEditor(OfdReader reader,AttachmentEditLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;this.limits=limits??new();
        reader.RequireNoEntryManifestForEditing();
        if(this.limits.MaxOperations is <1 or >10000||this.limits.MaxParts is <1 or >10000||this.limits.MaxOutputBytes is <1 or >64*1024*1024||this.limits.MaxInputWork is <1 or >128*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(reader.Root.Documents.Count!=1||reader.Root.Version is not("1.0"or"1.1"or"1.2")||reader.Root.DocType!="OFD")throw new NotSupportedException("Attachment editing requires one supported OFD document body.");
        var root=Canonical("OFD.xml").Root!;
        if(root.Descendants().Any(e=>e.Name.LocalName=="Signatures"))throw new NotSupportedException("Attachment editing refuses declared signatures; no signature validity is preserved.");
        if(root.Elements().Any(e=>e.Name!=OfdXml.Namespace+"DocBody")||root.Elements().Single().Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("DocInfo"or"DocRoot")))throw new NotSupportedException("Unsupported OFD root semantics for attachment editing.");
        documentPath=reader.GetDocumentPath();var doc=Canonical(documentPath).Root!;
        if(doc.Attributes().Any(a=>!a.IsNamespaceDeclaration)||doc.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("CommonData"or"Permissions"or"VPreferences"or"Pages"or"Outlines"or"Bookmarks"or"Annotations"or"Attachments"or"CustomTags")))throw new NotSupportedException("Attachment editing refuses unported document permissions/actions/structure.");
        foreach(var name in new[]{"CommonData","Permissions","VPreferences","Pages","Outlines","Bookmarks","Annotations","Attachments","CustomTags"})
            if(doc.Elements(OfdXml.Namespace+name).Skip(1).Any())throw new InvalidDataException("Duplicate attachment-editor document child: "+name);
        reader.RequireUnrestrictedPermissions(0,"Attachment editing");_=reader.GetNavigation();reader.ValidateAllLinks();
        // These are passive index declarations. Payload/schema XML is never executed or
        // compiled here, and unchanged parts are copied byte-for-byte at Build.
        if(reader.GetCustomTags().Any(t=>t.PartPath==documentPath||t.SchemaPartPath==documentPath))
            throw new NotSupportedException("Attachment editing refuses custom XML payload/schema aliases of the Document.xml part it rewrites.");
        var list=reader.GetAttachments();
        if(list.Any(a=>a.PartPath==documentPath))throw new NotSupportedException("Attachment payload aliases the Document.xml part that this editor must rewrite; lossless editing is unsupported.");
        if(reader.GetDocument().Attachments is{}pointer)Canonical(PackagePath.Resolve(PackagePath.Directory(documentPath),pointer.Trim()));
        items=list.Select(a=>new Item(a.Metadata with{FileLocation=a.PartPath==null?null:"/"+a.PartPath})).ToList();
        originalBytes=reader.Parts.Sum(reader.GetPartLength);if(originalBytes>this.limits.MaxOutputBytes||reader.Parts.Count>this.limits.MaxParts)throw new InvalidDataException("Attachment source exceeds output package budget.");
        reserved=reader.Parts.ToHashSet(StringComparer.Ordinal);indexPath=Available((PackagePath.Directory(documentPath)is{}d&&d.Length>0?d+"/":"")+"Attachments/OfdrwNet-Index.xml");reserved.Add(indexPath);
    }
    private XDocument Canonical(string path)
    {using var stream=new MemoryStream(reader.ReadPart(path),false);var xml=OfdXml.Load(stream);if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Attachment editing requires canonical2016 XML parts.");return xml;}
    private string Available(string basis){var value=basis;for(var i=1;reserved.Contains(value);i++)value=basis+"-"+i;return value;}
    private int Find(string id){var index=items.FindIndex(i=>i.Metadata.Id==id);return index>=0?index:throw new KeyNotFoundException("Attachment ID not found.");}
    private void Charge(long bytes=0)
    {if(operations>=limits.MaxOperations||bytes>limits.MaxInputWork-work)throw new InvalidDataException("Attachment editor cumulative operation/input-work budget exceeded.");operations++;work+=bytes;}
    private static void Input(OfdAttachment metadata)
    {ArgumentNullException.ThrowIfNull(metadata);metadata.Validate();if(metadata.FileLocation!=null||metadata.SizeKiB!=null)throw new ArgumentException("Editor assigns FileLoc and Size from actual payload; omit them in metadata.");}
    private void Budget(IReadOnlyList<Item> proposed)
    {
        var xml=AttachmentList.ToXml(proposed.Select(i=>i.Metadata));_=AttachmentList.Parse(xml);
        var payloads=new Dictionary<string,long>(StringComparer.Ordinal);
        foreach(var item in proposed)if(item.Metadata.FileLocation is{}path){var canonical=PackagePath.Resolve("",path);payloads[canonical]=item.Data?.LongLength??reader.GetPartLength(canonical);}
        if(payloads.Values.Any(n=>n>16*1024*1024)||payloads.Values.Sum()>32*1024*1024)throw new InvalidDataException("Attachment payload per-part/aggregate budget exceeded.");
        var assets=proposed.Where(i=>i.Data!=null).ToArray();var size=OfdXml.Serialize(xml).LongLength;
        if(reader.Parts.Count+assets.Length+(proposed.Count>0?1:0)>limits.MaxParts||originalBytes+assets.Sum(i=>i.Data!.LongLength)+size+4096>limits.MaxOutputBytes)throw new InvalidDataException("Attachment output part/byte budget exceeded.");
    }
    public OfdAttachmentEditor Add(OfdAttachment metadata,ReadOnlySpan<byte> payload)
    {
        Input(metadata);if(items.Any(i=>i.Metadata.Id==metadata.Id))throw new InvalidDataException("Attachment ID already exists.");return Put(-1,metadata,payload);
    }
    /// <summary>Replaces the complete metadata and payload at the same list position/ID. Duplicate names are allowed.</summary>
    public OfdAttachmentEditor Replace(OfdAttachment metadata,ReadOnlySpan<byte> payload)
    {Input(metadata);return Put(Find(metadata.Id),metadata,payload);}
    private OfdAttachmentEditor Put(int index,OfdAttachment metadata,ReadOnlySpan<byte> payload)
    {
        Charge(payload.Length);if(payload.Length>16*1024*1024)throw new InvalidDataException("Attachment payload exceeds16MiB.");
        var path=Available(PackagePath.Directory(indexPath)+"/Payload-"+(sequence+1)+".bin");var item=new Item(metadata with{FileLocation="/"+path,SizeKiB=payload.Length/1024d},payload.ToArray());
        var proposed=items.ToList();if(index<0)proposed.Add(item);else proposed[index]=item;Budget(proposed);
        if(index<0)items.Add(item);else items[index]=item;sequence++;reserved.Add(path);return this;
    }
    public OfdAttachmentEditor UpdateMetadata(OfdAttachment metadata)
    {
        Input(metadata);var index=Find(metadata.Id);Charge();var old=items[index];var item=old with{Metadata=metadata with{FileLocation=old.Metadata.FileLocation,SizeKiB=old.Metadata.SizeKiB}};
        var proposed=items.ToList();proposed[index]=item;Budget(proposed);items[index]=item;return this;
    }
    public OfdAttachmentEditor Remove(string id){var index=Find(id);Charge();items.RemoveAt(index);return this;}
    public OfdPackageBuilder Build()
    {
        Charge(originalBytes);Budget(items);var document=Canonical(documentPath);document.Root!.Elements(OfdXml.Namespace+"Attachments").Remove();
        if(items.Count>0)
        {
            var node=OfdXml.Element("Attachments","/"+indexPath);var custom=document.Root.Element(OfdXml.Namespace+"CustomTags");
            if(custom==null)document.Root.Add(node);else custom.AddBeforeSelf(node);
        }
        var result=new OfdPackageBuilder();long bytes=0;
        foreach(var part in reader.Parts)
        {
            var data=part==documentPath?OfdXml.Serialize(document):reader.ReadPart(part,limits.MaxOutputBytes-bytes);bytes+=data.LongLength;if(bytes>limits.MaxOutputBytes)throw new InvalidDataException("Attachment output byte budget exceeded.");result.AddPart(part,data);
        }
        void Add(string path,byte[] data){if(data.LongLength>limits.MaxOutputBytes-bytes)throw new InvalidDataException("Actual attachment output byte budget exceeded.");bytes+=data.LongLength;result.AddPart(path,data);}
        if(items.Count>0)Add(indexPath,OfdXml.Serialize(AttachmentList.ToXml(items.Select(i=>i.Metadata))));
        foreach(var item in items.Where(i=>i.Data!=null))Add(PackagePath.Resolve("",item.Metadata.FileLocation!),item.Data!);
        using var stream=new MemoryStream();result.Write(stream);stream.Position=0;using var fresh=OfdReader.Open(stream);
        _=fresh.GetAttachments();_=fresh.GetNavigation();fresh.ValidateAllLinks();_=fresh.GetCustomTags();return result;
    }
}
