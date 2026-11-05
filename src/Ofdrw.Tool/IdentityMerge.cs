using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

/// <summary>Zero-based first contributing source/document and original/output bookmark names.</summary>
public sealed record MergedBookmarkIdentity(int SourceIndex,int DocumentIndex,string OriginalName,string OutputName);
/// <summary>Completed package and detached, read-only identity mappings; no reader ownership.</summary>
public sealed record IdentityMergeResult(OfdPackageBuilder Package,IReadOnlyList<MergedBookmarkIdentity> Bookmarks,IReadOnlyList<MergedAttachmentIdentity> Attachments);

public static partial class OfdMerger
{
    /// <summary>Explicit scoped identities for dossier merges. Every enabled identity is renamed,
    /// including initially unique names, using first contributing selection and declaration order.
    /// Outline bookmark references are rewritten. Object links retain resolved destinations through
    /// the existing direct-destination rebinding. Repeated pages target the first retained occurrence.
    /// Display titles and opaque attachment bytes are preserved. No arbitrary payload reference
    /// rewriting, external actions, signed-document validity or missing-target repair is implied.
    /// Default Build and BuildWithAttachmentNamespaces retain bookmark collision refusal.</summary>
    public static IdentityMergeResult BuildWithIdentityNamespaces(IEnumerable<MergeSource> sources,
        bool namespaceBookmarks=true,bool namespaceAttachments=false,DocumentInfo? metadata=null,MergeLimits? limits=null)
    {
        if(metadata!=null)DocumentMetadata.ValidateForEdit(metadata);
        var merger=new Merge(limits??new(),namespaceAttachments,namespaceBookmarks);
        var package=merger.Build(sources,null,editedMetadata:metadata);
        return new(package,Array.AsReadOnly(merger.BookmarkIdentities.ToArray()),Array.AsReadOnly(merger.AttachmentIdentities.ToArray()));
    }
}
