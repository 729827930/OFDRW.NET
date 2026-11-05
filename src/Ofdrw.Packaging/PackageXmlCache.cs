using System.Security.Cryptography;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Packaging;

/// <summary>Only changed draft parts are listed. No file I/O or cryptographic authentication.</summary>
public sealed record XmlCacheFlushResult(IReadOnlyList<string> ChangedParts,long BytesCommitted);

public sealed partial class OfdPackageBuilder
{
    /// <summary>Explicit live-XML editing session over existing parts of this bounded draft.
    /// Legacy ReadXml/PutXml remain detached snapshots. Cache flush commits to draft memory;
    /// caller separately Flushes the package. No OFD reference repair or signature preservation.
    /// Use OfdReader.CreatePackageDraft for guarded OFD import. Single-threaded, not thread safe.</summary>
    public XmlCache OpenXmlCache()
    {EnsureDraftMutable();_=DraftIndex();return new(this);}

    /// <summary>Same-path reads return the same XDocument. Unchanged serialized models retain
    /// original bytes, including lexical formatting. Disposal discards pending changes, never flushes.
    /// At most128 cached parts,16MiB serialized cached XML,64MiB cumulative input attempts;
    /// existing4MiB character/100000 node/256 depth and draft byte limits remain active.</summary>
    public sealed class XmlCache:IDisposable
    {
        private const long MaxSerialized=16*1024*1024,MaxInput=64*1024*1024;
        private sealed record Entry(XDocument Document,byte[] ExpectedBytes,byte[] ModelHash,long SerializedBytes);
        private readonly OfdPackageBuilder owner;
        private readonly SortedDictionary<string,Entry> entries=new(StringComparer.Ordinal);
        private long serializedBytes,inputBytes;private bool disposed;
        internal XmlCache(OfdPackageBuilder owner){this.owner=owner;}
        public int CachedPartCount{get{Open();return entries.Count;}}
        /// <summary>Bytes admitted to parsing, including failed parse/serialization attempts; cache hits add none.</summary>
        public long InputBytesRead{get{Open();return inputBytes;}}
        private void Open(){ObjectDisposedException.ThrowIf(disposed,this);owner.EnsureDraftMutable();}
        private static string PathKey(string path)
        {
            ArgumentNullException.ThrowIfNull(path);if(path.Length>4096)throw new InvalidDataException("XML cache part path exceeds4096 characters.");
            for(var i=0;i<path.Length;i++)if(char.IsSurrogate(path[i]))
            {if(!char.IsHighSurrogate(path[i])||i+1==path.Length||!char.IsLowSurrogate(path[++i]))throw new InvalidDataException("XML cache path requires valid UTF-16.");}
            return PackagePath.ValidateEntryName(path);
        }
        private void UnchangedSource(string path,Entry entry)
        {if(!owner.parts.TryGetValue(path,out var current)||!ReferenceEquals(current,entry.ExpectedBytes))throw new InvalidOperationException("Cached XML source was replaced or removed; discard and reopen explicitly: "+path);}
        public XDocument GetXml(string path)
        {
            Open();var key=PathKey(path);
            if(entries.TryGetValue(key,out var existing)){UnchangedSource(key,existing);return existing.Document;}
            _=owner.DraftIndex();if(entries.Count>=128)throw new InvalidDataException("XML cache part count exceeds128.");
            if(!owner.parts.TryGetValue(key,out var bytes))throw new FileNotFoundException("Draft XML part not found.",key);
            if(bytes.Length>MaxInput-inputBytes)throw new InvalidDataException("XML cache cumulative input budget exceeded.");inputBytes+=bytes.Length;
            using var stream=new MemoryStream(bytes,false);var document=OfdXml.Load(stream,4*1024*1024,256);
            var serialized=SerializeDraftXml(document,MaxSerialized-serializedBytes);
            var entry=new Entry(document,bytes,SHA256.HashData(serialized),serialized.LongLength);entries.Add(key,entry);serializedBytes+=serialized.Length;return document;
        }
        /// <summary>Forget one cached model without changing its part. Reopening reads current draft bytes.
        /// Previously returned XDocument references no longer participate in this session.</summary>
        public bool Discard(string path)
        {Open();var key=PathKey(path);if(!entries.Remove(key,out var old))return false;serializedBytes-=old.SerializedBytes;return true;}
        /// <summary>Stage and validate every cached XML before any draft change. A stale source,
        /// malformed XML or exceeded budget leaves all draft parts and cache baselines unchanged.</summary>
        public XmlCacheFlushResult Flush()=>Commit(null);
        /// <summary>Flush exactly one already-cached part. Other pending edits remain uncommitted.</summary>
        public XmlCacheFlushResult FlushPart(string path)=>Commit(PathKey(path));
        /// <summary>Atomically flush cached XML parts in an existing draft directory and all descendants.
        /// Use an empty string for the package root; otherwise use a canonical relative directory path
        /// without a trailing slash. Sibling directories, root metadata and their pending edits are not selected.
        /// Does not discover/parse uncached XML, clear the cache, repair references or write the package.</summary>
        public XmlCacheFlushResult FlushDirectory(string location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return Commit(null,location.Length==0?"":PathKey(location));
        }
        private XmlCacheFlushResult Commit(string? only,string? directory=null)
        {
            Open();var index=owner.DraftIndex();
            if(directory!=null&&!index.ContainsKey(directory))throw new DirectoryNotFoundException("Draft directory not found: "+directory);
            var selected=directory!=null?entries.Where(p=>directory.Length==0||p.Key.StartsWith(directory+"/",StringComparison.Ordinal)).ToArray():
                only==null?entries.ToArray():entries.TryGetValue(only,out var entry)?[new KeyValuePair<string,Entry>(only,entry)]:throw new KeyNotFoundException("XML part is not cached: "+only);
            foreach(var item in selected)UnchangedSource(item.Key,item.Value);
            var staged=new List<(string Path,Entry Old,byte[] Data,byte[] Hash)>();long nextBytes=serializedBytes-selected.Sum(p=>p.Value.SerializedBytes);
            foreach(var item in selected)
            {
                var data=SerializeDraftXml(item.Value.Document,MaxSerialized-nextBytes);nextBytes+=data.Length;var hash=SHA256.HashData(data);
                if(!hash.AsSpan().SequenceEqual(item.Value.ModelHash))staged.Add((item.Key,item.Value,data,hash));
            }
            // Candidate metadata shares immutable existing part arrays; no full binary clone.
            var candidate=new OfdPackageBuilder();foreach(var part in owner.parts)candidate.parts.Add(part.Key,part.Value);
            candidate.explicitDirectories.UnionWith(owner.explicitDirectories);
            foreach(var item in staged)candidate.parts[item.Path]=item.Data;
            _=candidate.DraftIndex();
            // No user callbacks occur here; existing keys are replaced only after all validation.
            var changes=Array.AsReadOnly(staged.Select(s=>s.Path).ToArray());var committed=staged.Sum(s=>(long)s.Data.Length);
            var replacements=staged.Select(s=>(s.Path,Value:new Entry(s.Old.Document,s.Data,s.Hash,s.Data.LongLength))).ToArray();
            var report=new XmlCacheFlushResult(changes,committed);
            foreach(var item in replacements){owner.parts[item.Path]=item.Value.ExpectedBytes;entries[item.Path]=item.Value;}
            serializedBytes=nextBytes;return report;
        }
        public void Dispose(){if(disposed)return;entries.Clear();serializedBytes=0;disposed=true;}
    }
}
