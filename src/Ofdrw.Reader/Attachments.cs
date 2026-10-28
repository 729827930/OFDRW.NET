using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

public sealed record AttachmentEntry(OfdAttachment Metadata,string? PartPath,long? ByteLength);

public sealed partial class OfdReader
{
    private readonly Dictionary<int,IReadOnlyList<AttachmentEntry>> attachments=[];
    private readonly HashSet<string> attachmentPayloads=new(StringComparer.Ordinal);
    private long attachmentBytes,attachmentReadWork;
    private int attachmentCount;

    /// <summary>Strict bounded index, including hidden and metadata-only entries. Does not extract or execute content.
    /// Missing/invalid indexes fail; FileLoc resolves relative to the index, not Document.xml.</summary>
    public IReadOnlyList<AttachmentEntry> GetAttachments(int documentIndex=0)
    {
        EnsureOpen();var doc=GetDocument(documentIndex);if(attachments.TryGetValue(documentIndex,out var cached))return cached;
        var root=ReadXmlPart(GetDocumentPath(documentIndex)).Root!;var pointers=root.Elements(OfdXml.Namespace+"Attachments").ToArray();
        if(pointers.Length>1)throw new InvalidDataException("Duplicate document Attachments pointer.");
        if(pointers.Length==0){var empty=Array.AsReadOnly(Array.Empty<AttachmentEntry>());attachments.Add(documentIndex,empty);return empty;}
        if(pointers[0].Attributes().Any(a=>!a.IsNamespaceDeclaration)||pointers[0].HasElements)throw new NotSupportedException("Unsupported Attachments pointer.");
        var path=PackagePath.Resolve(PackagePath.Directory(GetDocumentPath(documentIndex)),doc.Attachments!.Trim());
        if(GetPartLength(path)>512*1024)throw new InvalidDataException("Attachment index exceeds512KiB.");
        var list=AttachmentList.Parse(ReadXmlPart(path),parsing);if(list.Count>128-attachmentCount)throw new InvalidDataException("Reader aggregate attachment count exceeds128.");
        var entries=new List<AttachmentEntry>();var newPaths=new HashSet<string>(StringComparer.Ordinal);long bytes=0;
        foreach(var a in list)
        {
            string? part=null;long? length=null;
            if(a.FileLocation!=null)
            {
                part=PackagePath.Resolve(PackagePath.Directory(path),a.FileLocation);length=GetPartLength(part);
                if(length>16*1024*1024)throw new InvalidDataException("Attachment payload exceeds16MiB.");
                if(!attachmentPayloads.Contains(part)&&newPaths.Add(part)){bytes+=length.Value;if(bytes>32*1024*1024-attachmentBytes)throw new InvalidDataException("Reader attachment payload total exceeds32MiB.");}
            }
            entries.Add(new(a,part,length));
        }
        attachmentCount+=entries.Count;attachmentBytes+=bytes;attachmentPayloads.UnionWith(newPaths);var result=entries.AsReadOnly();attachments.Add(documentIndex,result);return result;
    }
    /// <summary>Returns a bounded byte snapshot selected by exact opaque ID, never by untrusted display name.
    /// Repeated decompression is charged against a128MiB per-reader work budget.</summary>
    public byte[] ReadAttachment(string id,int documentIndex=0)
    {
        ArgumentNullException.ThrowIfNull(id);var entry=GetAttachments(documentIndex).SingleOrDefault(a=>a.Metadata.Id==id)??throw new KeyNotFoundException("Attachment ID not found.");
        if(entry.PartPath==null)throw new NotSupportedException("Metadata-only attachment has no payload.");
        var size=entry.ByteLength!.Value;if(size>128*1024*1024-attachmentReadWork)throw new InvalidDataException("Attachment cumulative read-work exceeds128MiB.");attachmentReadWork+=size;
        return package.ReadPart(entry.PartPath,16*1024*1024);
    }
}
