using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

/// <summary>Zero-based first contributing MergeSource index and document index; IDs are opaque strings.</summary>
public sealed record MergedAttachmentIdentity(int SourceIndex,int DocumentIndex,string OriginalId,string OutputId);

/// <summary>A completed package and detached read-only identity mapping. No source readers are retained.</summary>
public sealed record AttachmentMergeResult(OfdPackageBuilder Package,IReadOnlyList<MergedAttachmentIdentity> Attachments);

public static partial class OfdMerger
{
    /// <summary>Explicitly namespace every attachment ID by first contributing source and attachment order.
    /// Repeated selections of the same reader/document copy its attachments once. Names, metadata and
    /// payload bytes are retained; opaque payload contents are never rewritten or interpreted.
    /// Unsupported actions, signed/protected sources and other merge restrictions still reject.
    /// Optional metadata is an explicit output snapshot with a new derived document identity.
    /// Existing Build methods retain their strict cross-document attachment-ID collision refusal.</summary>
    public static AttachmentMergeResult BuildWithAttachmentNamespaces(IEnumerable<MergeSource> sources,
        DocumentInfo? metadata=null,MergeLimits? limits=null)
    {
        if(metadata!=null)DocumentMetadata.ValidateForEdit(metadata);
        var merger=new Merge(limits??new(),namespaceAttachments:true);
        var package=merger.Build(sources,null,editedMetadata:metadata);
        return new(package,Array.AsReadOnly(merger.AttachmentIdentities.ToArray()));
    }
}
