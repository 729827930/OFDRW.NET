namespace Ofdrw.Packaging;

/// <summary>Canonical removed file and explicit-directory paths, sorted ordinally.
/// BytesRemoved counts uncompressed file bytes, not disk space or memory reclaimed.
/// Inferred directories have no ZIP entry and are not listed separately.</summary>
public sealed record DraftDirectoryRemoval(string Location,IReadOnlyList<string> RemovedParts,
    IReadOnlyList<string> RemovedExplicitDirectories,long BytesRemoved);

public sealed partial class OfdPackageBuilder
{
    public sealed partial class MutableDirectory
    {
        /// <summary>Remove one existing direct child directory and its whole subtree from
        /// this bounded in-memory draft. A missing child (including a file name) throws.
        /// No root deletion, filesystem deletion, automatic OFD reference repair, secure
        /// erasure or cache flushing. Existing XML sessions detect removed/replaced sources
        /// and must explicitly discard stale models. Other parts retain their original bytes.
        /// All validation and report allocation precede mutation; single-threaded use only.</summary>
        public DraftDirectoryRemoval RemoveDirectory(string name)
        {
            owner.EnsureDraftMutable();var node=Current();var path=Child(name);
            if(!node.Directories.Contains(name))throw new DirectoryNotFoundException("Draft child directory not found: "+path);
            var prefix=path+"/";
            var files=owner.parts.Keys.Where(p=>p.StartsWith(prefix,StringComparison.Ordinal)).ToArray();
            var directories=owner.explicitDirectories.Where(p=>p==path||p.StartsWith(prefix,StringComparison.Ordinal)).ToArray();
            var bytes=files.Sum(p=>(long)owner.parts[p].Length);
            var report=new DraftDirectoryRemoval(path,Array.AsReadOnly(files),Array.AsReadOnly(directories),bytes);
            // Current() has validated the whole draft. Removing entries cannot increase
            // any byte/name/node budget or create a file/directory collision.
            // No callbacks, allocations or XML serialization occur after this point.
            foreach(var file in files)owner.parts.Remove(file);
            foreach(var directory in directories)owner.explicitDirectories.Remove(directory);
            return report;
        }
    }
}
