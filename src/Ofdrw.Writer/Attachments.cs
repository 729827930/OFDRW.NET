using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Writer;

/// <summary>Caller-controlled attachment metadata; no inferred clock, file path, ID or payload size.</summary>
public sealed record WriterAttachmentInfo(string Name,string? Format=null,string? CreationDate=null,
    string? ModificationDate=null,bool Visible=true,string Usage="none");
public sealed record AttachmentWriteLimits(int MaxAttachments=128,int MaxPayloadBytes=16*1024*1024,
    long MaxTotalPayloadBytes=32*1024*1024,long MaxInputBytes=128*1024*1024,int MaxOperations=1024,int MaxMetadataCharacters=32768);
public sealed record AttachmentWriteUsage(int Operations,long InputBytes,int Attachments,long PayloadBytes,int MetadataCharacters);

public sealed partial class FixedDocumentBuilder
{
    private sealed record AttachmentItem(OfdAttachment Metadata,byte[] Payload,int Characters);
    private List<AttachmentItem> attachments=[];
    private readonly AttachmentWriteLimits attachmentLimits=new();
    private int attachmentOperations,attachmentCharacters;
    private long attachmentInputBytes,attachmentPayloadBytes;
    public AttachmentWriteUsage AttachmentUsage=>new(attachmentOperations,attachmentInputBytes,attachments.Count,attachmentPayloadBytes,attachmentCharacters);

    /// <summary>Preserves the original two-argument constructor. Limits may only lower the bounded attachment defaults.</summary>
    public FixedDocumentBuilder(DocumentInfo? info,Box? defaultPageBox,AttachmentWriteLimits limits):this(info,defaultPageBox)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if(limits.MaxAttachments is<1 or>128||limits.MaxPayloadBytes is<0 or>16*1024*1024||limits.MaxTotalPayloadBytes is<0 or>32*1024*1024||
            limits.MaxInputBytes is<0 or>128*1024*1024||limits.MaxOperations is<1 or>1024||limits.MaxMetadataCharacters is<1 or>32768)
            throw new ArgumentOutOfRangeException(nameof(limits));
        attachmentLimits=limits;
    }

    /// <summary>Add opaque bytes to a new document. By default remove the FIRST exact ordinal
    /// same-name entry then append a fresh ID, as pinned OFDDoc does. allowDuplicateName appends.
    /// Failed calls consume operation/input admission but do not change IDs, entries or payload state.
    /// Generated per-ID paths never use the display name. No deduplication, execution, signing or redaction.</summary>
    public string AddAttachment(WriterAttachmentInfo metadata,ReadOnlySpan<byte> payload,bool allowDuplicateName=false)
    {
        if(attachmentOperations>=attachmentLimits.MaxOperations)throw new InvalidDataException("Writer attachment operation budget exceeded.");
        attachmentOperations++;
        if(payload.Length>attachmentLimits.MaxInputBytes-attachmentInputBytes)throw new InvalidDataException("Writer attachment cumulative input budget exceeded.");
        attachmentInputBytes+=payload.Length;
        ArgumentNullException.ThrowIfNull(metadata);
        if(payload.Length>attachmentLimits.MaxPayloadBytes)throw new InvalidDataException("Writer attachment payload budget exceeded before copy.");
        var id=PreviewNextId();
        var value=new OfdAttachment(id.ToString(),metadata.Name,Format:metadata.Format,CreationDate:metadata.CreationDate,
            ModificationDate:metadata.ModificationDate,Visible:metadata.Visible,Usage:metadata.Usage);
        value.Validate();
        var removed=allowDuplicateName?-1:attachments.FindIndex(a=>StringComparer.Ordinal.Equals(a.Metadata.Name,value.Name));
        var old=removed<0?null:attachments[removed];
        value=value with{FileLocation=$"/Doc_0/Attachments/Payload-{id}.bin",SizeKiB=payload.Length/1024d};
        // Individual fields were bounded above. Include generated ID/path, escaping and
        // markup in the live index reservation, not just caller-visible text fields.
        var characters=value.ToXml().ToString(System.Xml.Linq.SaveOptions.DisableFormatting).Length;
        var count=attachments.Count+(old==null?1:0);var nextBytes=attachmentPayloadBytes-(old?.Payload.Length??0)+payload.Length;
        var nextCharacters=attachmentCharacters-(old?.Characters??0)+characters;
        if(count>attachmentLimits.MaxAttachments||nextBytes>attachmentLimits.MaxTotalPayloadBytes||nextCharacters>attachmentLimits.MaxMetadataCharacters)
            throw new InvalidDataException("Writer attachment active count/payload/metadata budget exceeded before copy.");
        var next=attachments.ToList();if(removed>=0)next.RemoveAt(removed);
        next.Add(new(value,payload.ToArray(),characters));
        _=NextId();attachments=next;attachmentPayloadBytes=nextBytes;attachmentCharacters=nextCharacters;
        return id.ToString();
    }
    private void AddAttachmentParts(OfdPackageBuilder package)
    {
        if(attachments.Count==0)return;
        package.AddXml("Doc_0/Attachments.xml",AttachmentList.ToXml(attachments.Select(a=>a.Metadata)));
        foreach(var item in attachments)package.AddPart(item.Metadata.FileLocation![1..],item.Payload);
    }
}
