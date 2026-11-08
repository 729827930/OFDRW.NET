using System.Globalization;
using Ofdrw.Core;

namespace Ofdrw.Reader;

public enum SignatureDiagnosticSeverity { Warning, Information }

/// <summary>One bounded structural observation about declared signature metadata. Never a
/// cryptographic/trust/authenticity verdict; SignedValue payload content is not opened.</summary>
public sealed record SignatureDiagnosticIssue(SignatureDiagnosticSeverity Severity,string Code,string Message,string? SignatureId);

/// <summary>One declared signature with its resolved Relative base chain depth. The opaque
/// SignedValue payload is represented only by its declared byte length.</summary>
public sealed record SignatureChainNode(string Id,OfdSignatureType Type,string? Relative,string? BaseId,int ChainDepth,
    string DescriptionPart,string SignedValuePart,long SignedValueDeclaredBytes,string ProviderName,string? SignatureMethod,
    string? SignatureDateTime,string? CheckMethod,int ReferenceCount,bool HasOpaqueSignedInfoFields)
{
    /// <summary>Bounded names/namespaces/counts of uninterpreted SignedInfo fields; values and external targets are never exposed.</summary>
    public IReadOnlyList<SignatureExtraSummary> ExtraSummaries {get;init;}=Array.Empty<SignatureExtraSummary>();
}

public sealed record SignatureChainLimits(int MaxChainDepth=16,int MaxIssues=128);

public sealed record SignatureChainReport(string Scope,string CryptographicSignatureStatus,int DocumentNumber,bool StructuralChecksCompleted,
    int Signatures,int Roots,int MaxChainDepth,IReadOnlyList<SignatureChainNode> Nodes,IReadOnlyList<SignatureDiagnosticIssue> Issues);

public sealed partial class OfdReader
{
    /// <summary>Read-only diagnostic of declared signature index/description metadata and resolved
    /// Relative base chains. No digest, signature, seal, timestamp, certificate, trust or signer
    /// verdict; the opaque SignedValue payload is never opened. Missing/self/cyclic Relative
    /// references and chains deeper than the pinned limit refuse instead of being silently dropped.</summary>
    public SignatureChainReport ReadSignatureDiagnostics(int documentIndex=0,SignatureReadLimits? readLimits=null,SignatureChainLimits? limits=null)
    {
        limits??=new();if(limits.MaxChainDepth is <1 or >64||limits.MaxIssues is <1 or >1024)throw new ArgumentOutOfRangeException(nameof(limits));
        var metadata=ReadSignatureMetadata(documentIndex,readLimits);
        if(metadata.Count==0)
            return new("Structural signature declaration diagnostics only; no SignedValue payload, digest, signature, seal, timestamp, certificate, trust or signer verdict.",
                "NOT_VERIFIED",documentIndex+1,true,0,0,0,Array.AsReadOnly(Array.Empty<SignatureChainNode>()),Array.AsReadOnly(Array.Empty<SignatureDiagnosticIssue>()));
        var byId=new Dictionary<string,SignatureMetadata>(StringComparer.Ordinal);
        foreach(var item in metadata)byId.Add(item.Entry.Id,item);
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
            if(depth>limits.MaxChainDepth)throw new InvalidDataException("Signature Relative chain depth exceeds the configured limit.");
            visiting.Remove(id);depths.Add(id,depth);return depth;
        }
        foreach(var id in byId.Keys)Depth(id);
        var issues=new List<SignatureDiagnosticIssue>();
        void Issue(SignatureDiagnosticSeverity severity,string code,string message,string? id)
        {
            if(issues.Count>=limits.MaxIssues)throw new InvalidDataException("Signature diagnostic issue budget exceeded.");
            issues.Add(new(severity,code,message,id));
        }
        var nodes=new List<SignatureChainNode>(metadata.Count);
        foreach(var item in metadata)
        {
            var description=item.Description;var id=item.Entry.Id;var relative=item.Entry.Relative;
            if(description.SignatureMethod is null)Issue(SignatureDiagnosticSeverity.Warning,"SIGNATURE_METHOD_UNDECLARED","SignatureMethod is not declared; no algorithm is assumed or executed.",id);
            if(description.SignatureDateTime is null)Issue(SignatureDiagnosticSeverity.Warning,"SIGNATURE_DATE_UNDECLARED","SignatureDateTime is not declared; no timestamp validity is inferred.",id);
            else if(!DateTimeOffset.TryParse(description.SignatureDateTime,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out _))Issue(SignatureDiagnosticSeverity.Warning,"SIGNATURE_DATE_UNPARSEABLE","SignatureDateTime is not a parseable timestamp; it is reported only.",id);
            if(description.References.CheckMethod is null)Issue(SignatureDiagnosticSeverity.Warning,"DIGEST_METHOD_UNDECLARED","References CheckMethod is not declared; digest comparison is unavailable without an explicit method.",id);
            if(item.SignedValueDeclaredBytes==0)Issue(SignatureDiagnosticSeverity.Warning,"SIGNED_VALUE_EMPTY","Declared SignedValue payload has zero bytes; payload content is never opened.",id);
            if(description.UninterpretedSignedInfoFields.Count>0)Issue(SignatureDiagnosticSeverity.Information,"SIGNED_INFO_OPAQUE_FIELDS","Declared SignedInfo has uninterpreted Seal/StampAnnot/Parameters/Provider.ExtendData fields.",id);
            nodes.Add(new(id,item.Entry.Type,relative,relative,depths[id],item.DescriptionPart,item.SignedValuePart,item.SignedValueDeclaredBytes,
                description.ProviderName,description.SignatureMethod,description.SignatureDateTime,description.References.CheckMethod,description.References.References.Count,
                description.UninterpretedSignedInfoFields.Count>0){ExtraSummaries=description.ExtraSummaries});
        }
        var roots=nodes.Count(n=>n.Relative is null);var maxDepth=nodes.Max(n=>n.ChainDepth);
        return new("Structural signature declaration diagnostics only; no SignedValue payload, digest, signature, seal, timestamp, certificate, trust or signer verdict.",
            "NOT_VERIFIED",documentIndex+1,true,nodes.Count,roots,maxDepth,Array.AsReadOnly(nodes.ToArray()),Array.AsReadOnly(issues.ToArray()));
    }
}
