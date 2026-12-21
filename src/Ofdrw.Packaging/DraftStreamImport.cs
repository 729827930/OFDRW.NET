using System.Security.Cryptography;

namespace Ofdrw.Packaging;

/// <summary>Actual raw input bytes committed to one draft part. SHA256 is an identity,
/// not expected-digest verification, file-content validation or authentication.</summary>
public sealed record DraftPartImport(string Location,long Bytes,string Sha256);

public sealed partial class OfdPackageBuilder
{
    private bool draftStreamImportActive;
    private void EnsureDraftMutable()
    {
        if(draftStreamImportActive)throw new InvalidOperationException("Draft mutation from an active input-stream callback is forbidden.");
    }
    public sealed partial class MutableDirectory
    {
        /// <summary>Read a caller-owned stream from its current position to EOF, without
        /// Length, Position, Seek, rewind or disposal. The optional cap narrows the existing
        /// 16MiB/part and 64MiB/draft limits. Reads at most the effective cap plus one byte.
        /// Stage bytes and SHA before committing; metadata/bounds/read failures leave draft
        /// parts unchanged, but cannot undo bytes consumed or external callback side effects.
        /// Memory buffered, synchronous and single-threaded; not a ZIP or OFD graph validator.</summary>
        public DraftPartImport PutPartFromStream(string name,Stream input,long? maxBytes=null)
        {
            owner.EnsureDraftMutable();ArgumentNullException.ThrowIfNull(input);
            if(maxBytes<0)throw new ArgumentOutOfRangeException(nameof(maxBytes));
            _=Current();var path=Child(name);_=owner.DraftIndex(path,0);
            var otherBytes=owner.parts.Where(p=>p.Key!=path).Sum(p=>(long)p.Value.Length);
            var cap=Math.Min(maxBytes??DraftPartBytes,Math.Min(DraftPartBytes,DraftTotalBytes-otherBytes));
            owner.draftStreamImportActive=true;
            byte[] bytes;string digest;
            try
            {
                if(!input.CanRead)throw new ArgumentException("A readable caller-owned stream is required.",nameof(input));
                using var pending=new MemoryStream();using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer=new byte[81920];long total=0;
                while(true)
                {
                    var requested=(int)Math.Min(buffer.Length,cap-total+1);var n=input.Read(buffer,0,requested);
                    if(n<0||n>requested)throw new InvalidDataException("Input stream returned an invalid read count.");
                    if(n==0)break;
                    if(n>cap-total)throw new InvalidDataException("Draft stream input exceeds caller/part/aggregate byte budget.");
                    pending.Write(buffer,0,n);sha.AppendData(buffer,0,n);total+=n;
                }
                bytes=pending.ToArray();digest=Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
            }
            finally{owner.draftStreamImportActive=false;}
            _=owner.DraftIndex(path,bytes.Length);var report=new DraftPartImport(path,bytes.LongLength,digest);
            owner.parts[path]=bytes;return report;
        }
    }
}
