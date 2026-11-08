using System.Security.Cryptography;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
namespace Ofdrw.Tool;

public sealed record ReferenceDigestLimits(int MaxReferences=8192,long MaxPartBytes=16*1024*1024,long MaxUniqueBytes=64*1024*1024,long MaxWorkBytes=128*1024*1024);
public sealed record ReferenceDigestResult(string? SignatureId,string Part,string ExpectedBase64,string ActualBase64,bool Matches)
{
    /// <summary>Resolved Relative base-chain depth of the declaring signature,0 for root/unsigned manifest.</summary>
    public int ChainDepth {get;init;}
    public string? Relative {get;init;}
}
public sealed record ReferenceDigestReport(string Scope,string CryptographicSignatureStatus,bool AllListedDigestsMatch,int ComparedReferences,int UniqueParts,long UniqueBytes,long ReservedWorkBytes,IReadOnlyList<ReferenceDigestResult> Results)
{
    public int SignatureCount {get;init;}
    public int Roots {get;init;}
    public int MaxChainDepth {get;init;}
}

/// <summary>Compare untrusted declared hashes with raw CRC-checked package bytes.
/// This is NOT signature verification or authentication, even when every digest matches.</summary>
public static class ReferenceDigestComparer
{
    private enum DigestAlgorithm { Sha256, Sm3 }
    public static ReferenceDigestReport CompareManifest(OfdReader reader,OfdSignatureReferences references,ReferenceDigestLimits? limits=null)
    {ArgumentNullException.ThrowIfNull(references);ArgumentNullException.ThrowIfNull(reader);using(var input=new MemoryStream(reader.ReadPart("OFD.xml",2*1024*1024),false))if(OfdXml.Load(input).Descendants().Any(e=>e.Name.LocalName=="Signatures"))throw new NotSupportedException("External manifest comparison is limited to unsigned packages; declared signatures require the separate metadata-only comparison path.");return Compare(reader,[(null,0,null,references)],limits,new HashSet<string>(StringComparer.Ordinal));}
    public static ReferenceDigestReport CompareDeclaredSignatureReferences(OfdReader reader,int documentIndex=0,ReferenceDigestLimits? limits=null,SignatureReadLimits? readLimits=null,SignatureChainLimits? chainLimits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);if(documentIndex<0||documentIndex>=reader.Root.Documents.Count)throw new ArgumentOutOfRangeException(nameof(documentIndex));chainLimits??=new();if(chainLimits.MaxChainDepth is <1 or >64||chainLimits.MaxIssues is <1 or >1024)throw new ArgumentOutOfRangeException(nameof(chainLimits));
        var metadata=reader.ReadSignatureMetadata(documentIndex,readLimits);if(metadata.Count==0)throw new NotSupportedException("No declared signature references; no successful integrity or signature verdict is available.");
        if(reader.Root.Documents.Count>1)
        {
            var selectedPaths=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in metadata){selectedPaths.Add(item.IndexPart);selectedPaths.Add(item.DescriptionPart);selectedPaths.Add(item.SignedValuePart);}
            for(var other=0;other<reader.Root.Documents.Count;other++)
            {
                if(other==documentIndex)continue;var otherMetadata=reader.ReadSignatureMetadata(other,readLimits);
                if(otherMetadata.Any(item=>selectedPaths.Contains(item.IndexPart)||selectedPaths.Contains(item.DescriptionPart)||selectedPaths.Contains(item.SignedValuePart)))
                    throw new NotSupportedException("Cross-document signature part aliasing is unsupported for declared-reference comparison.");
            }
        }
        var byId=new Dictionary<string,SignatureMetadata>(StringComparer.Ordinal);foreach(var item in metadata)byId.Add(item.Entry.Id,item);
        foreach(var item in metadata)
        {
            var relative=item.Entry.Relative;if(relative is null)continue;
            if(relative==item.Entry.Id)throw new NotSupportedException("Signature Relative must not reference itself.");
            if(!byId.ContainsKey(relative))throw new InvalidDataException("Signature Relative references an undeclared signature ID.");
        }
        var depths=new Dictionary<string,int>(StringComparer.Ordinal);var visiting=new HashSet<string>(StringComparer.Ordinal);
        int Depth(string id)
        {
            if(depths.TryGetValue(id,out var cached))return cached;
            if(!visiting.Add(id))throw new NotSupportedException("Signature Relative chain contains a cycle.");
            var relative=byId[id].Entry.Relative;var depth=relative is null?0:Depth(relative)+1;
            if(depth>chainLimits.MaxChainDepth)throw new InvalidDataException("Signature Relative chain depth exceeds the configured limit.");
            visiting.Remove(id);depths.Add(id,depth);return depth;
        }
        foreach(var id in byId.Keys)Depth(id);
        return Compare(reader,metadata.Select(m=>((string?)m.Entry.Id,depths[m.Entry.Id],m.Entry.Relative,m.Description.References)).ToArray(),limits,metadata.Select(m=>m.SignedValuePart).ToHashSet(StringComparer.Ordinal));
    }
    private static ReferenceDigestReport Compare(OfdReader reader,IReadOnlyList<(string? Id,int Depth,string? Relative,OfdSignatureReferences References)> manifests,ReferenceDigestLimits? limits,IReadOnlySet<string> opaqueValues)
    {
        ArgumentNullException.ThrowIfNull(reader);limits??=new();if(limits.MaxReferences is <1 or >16384||limits.MaxPartBytes is <1 or >64*1024*1024||limits.MaxUniqueBytes is <1 or >128*1024*1024||limits.MaxWorkBytes is <1 or >256*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        var rows=new List<(string? Id,int Depth,string? Relative,string Part,string Expected,DigestAlgorithm Algorithm)>();var sizes=new Dictionary<string,long>(StringComparer.Ordinal);var algorithms=new Dictionary<string,HashSet<DigestAlgorithm>>(StringComparer.Ordinal);long work=0,unique=0;
        foreach(var(id,depth,relative,manifest)in manifests)
        {
            var algorithm=manifest.CheckMethod switch{"SHA256"or"SHA-256"=>DigestAlgorithm.Sha256,"SM3"=>DigestAlgorithm.Sm3,_=>throw new NotSupportedException("Digest-only comparison requires explicitly declared SHA256, SHA-256 or SM3; absent/default, aliases and other methods are not assumed.")};var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in manifest.References)
            {
                if(rows.Count>=limits.MaxReferences)throw new InvalidDataException("Digest comparison reference limit exceeded.");var path=PackagePath.Resolve("",entry.FileRef);if(entry.FileRef!="/"+path||!seen.Add(path))throw new InvalidDataException("Digest FileRef must be unique and canonical absolute package path.");
                if(opaqueValues.Contains(path)||new[]{".pfx",".p12",".key",".pem",".cer",".crt",".der"}.Contains(Path.GetExtension(path).ToLowerInvariant()))throw new NotSupportedException("This metadata-only subset never reads a declared SignedValue or certificate/key data for digest comparison.");
                if(Convert.FromBase64String(entry.CheckValueBase64).Length!=32)throw new InvalidDataException(algorithm==DigestAlgorithm.Sha256?"SHA256 CheckValue must contain32bytes.":"SM3 CheckValue must contain32bytes.");var n=reader.GetPartLength(path);if(n>limits.MaxPartBytes||n>limits.MaxWorkBytes-work)throw new InvalidDataException("Digest comparison part/work input budget exceeded.");work+=n;
                if(sizes.TryAdd(path,n)){if(n>limits.MaxUniqueBytes-unique)throw new InvalidDataException("Digest comparison aggregate unique-byte budget exceeded.");unique+=n;algorithms.Add(path,[]);}algorithms[path].Add(algorithm);rows.Add((id,depth,relative,path,entry.CheckValueBase64,algorithm));
            }
        }
        if(rows.Count==0)throw new InvalidDataException("No references to compare.");var hashes=new Dictionary<(string Part,DigestAlgorithm Algorithm),byte[]>();
        foreach(var p in sizes){var bytes=reader.ReadPart(p.Key,limits.MaxPartBytes);if(bytes.LongLength!=p.Value)throw new InvalidDataException("Package part length changed.");foreach(var algorithm in algorithms[p.Key])hashes.Add((p.Key,algorithm),algorithm==DigestAlgorithm.Sha256?SHA256.HashData(bytes):Sm3ReferenceDigest.HashData(bytes));}
        var results=rows.Select(r=>{var hash=hashes[(r.Part,r.Algorithm)];return new ReferenceDigestResult(r.Id,r.Part,r.Expected,Convert.ToBase64String(hash),CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(r.Expected),hash)){ChainDepth=r.Depth,Relative=r.Relative};}).ToArray();
        var declared=manifests.Where(m=>m.Id is not null).ToArray();
        return new("UNAUTHENTICATED raw package reference digest comparison only; does not prove protected coverage, signature, certificate, seal, timestamp, trust or signer identity.","NOT_VERIFIED",results.All(r=>r.Matches),results.Length,sizes.Count,unique,work,Array.AsReadOnly(results))
            {SignatureCount=declared.Length,Roots=declared.Count(m=>m.Depth==0),MaxChainDepth=declared.Length==0?0:declared.Max(m=>m.Depth)};
    }
}
