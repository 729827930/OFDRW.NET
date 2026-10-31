using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
namespace Ofdrw.Reader;

public sealed record SignatureReadLimits(int MaxSignatures=64,int MaxReferencesPerSignature=4096,int MaxReferences=8192,long MaxXmlPartBytes=2*1024*1024,long MaxXmlBytes=16*1024*1024);
public sealed record SignatureMetadata(OfdSignatureEntry Entry,string IndexPart,string DescriptionPart,string SignedValuePart,long SignedValueDeclaredBytes,OfdSignatureDescription Description);

public sealed partial class OfdReader
{
    /// <summary>Reads bounded untrusted XML declarations only; does not open a declared
    /// SignedValue payload or access certificate/key stores. Opaque XML can contain
    /// arbitrary embedded data. No signature, seal, timestamp, chain or digest verdict.</summary>
    public IReadOnlyList<SignatureMetadata> ReadSignatureMetadata(int documentIndex=0,SignatureReadLimits? limits=null)
    {
        limits??=new();if(limits.MaxSignatures is <1 or >128||limits.MaxReferencesPerSignature is <1 or >4096||limits.MaxReferences is <1 or >16384||limits.MaxXmlPartBytes is <1 or >4*1024*1024||limits.MaxXmlBytes is <1 or >32*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(documentIndex<0||documentIndex>=Root.Documents.Count)throw new ArgumentOutOfRangeException(nameof(documentIndex));long bytes=0;var nodes=0;var xmlPaths=new HashSet<string>(StringComparer.Ordinal);
        XElement Xml(string path)
        {
            if(!path.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Metadata inspection reads XML-named declaration parts only.");var n=GetPartLength(path);if(n>limits.MaxXmlPartBytes||n>limits.MaxXmlBytes-bytes)throw new InvalidDataException("Signature XML input budget exceeded.");bytes+=n;using var input=new MemoryStream(ReadPart(path,Math.Min(limits.MaxXmlPartBytes,limits.MaxXmlBytes-bytes+n)),false);var root=OfdXml.Load(input).Root??throw new InvalidDataException("Missing signature XML root.");if(root.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Signature metadata requires canonical2016 XML without normalization.");var cost=XmlSnapshot.Measure(root,100000,4*1024*1024,64);if(cost.Nodes>100000-nodes)throw new InvalidDataException("Aggregate signature XML node budget exceeded.");nodes+=cost.Nodes;xmlPaths.Add(path);return root;
        }
        static string Location(string directory,string raw)
        {if(raw.Length is <1 or >1024||raw!=raw.Trim()||raw.EndsWith('/'))throw new InvalidDataException("Invalid bounded signature package location.");return PackagePath.Resolve(directory,raw);}
        var root=Xml("OFD.xml");if(root.Name.LocalName!="OFD"||root.Elements().Any(e=>e.Name!=OfdXml.Namespace+"DocBody"))throw new NotSupportedException("Unsupported signature entry package root.");var body=root.Elements().ElementAt(documentIndex);var fields=body.Elements().Where(e=>e.Name.LocalName=="Signatures").Take(2).ToArray();if(fields.Length>1||fields.Any(e=>e.Name!=OfdXml.Namespace+"Signatures"||e.HasElements||e.Attributes().Any(a=>!a.IsNamespaceDeclaration)))throw new InvalidDataException("Ambiguous signature index declaration.");
        if(fields.Length==0)return Array.Empty<SignatureMetadata>();var path=Location("",fields[0].Value);var index=OfdSignatureIndex.Parse(Xml(path),limits.MaxSignatures);var entries=new List<SignatureMetadata>();var descriptions=index.Entries.Select(e=>Location(PackagePath.Directory(path),e.BaseLocation)).ToHashSet(StringComparer.Ordinal);if(descriptions.Count!=index.Entries.Count||descriptions.Any(p=>xmlPaths.Contains(p)))throw new InvalidDataException("Signature description alias/duplicate.");var values=new HashSet<string>(StringComparer.Ordinal);var refs=0;
        foreach(var entry in index.Entries)
        {
            var part=Location(PackagePath.Directory(path),entry.BaseLocation);if(values.Contains(part)||xmlPaths.Contains(part))throw new InvalidDataException("Signature description alias/duplicate.");var description=OfdSignatureDescription.Parse(Xml(part),limits.MaxReferencesPerSignature);if(description.References.References.Count>limits.MaxReferences-refs)throw new InvalidDataException("Aggregate signature reference limit exceeded.");refs+=description.References.References.Count;
            var value=Location(PackagePath.Directory(part),description.SignedValue);if(xmlPaths.Contains(value)||descriptions.Contains(value)||!values.Add(value))throw new InvalidDataException("SignedValue aliases metadata or another declared signature value.");var length=GetPartLength(value);if(length>16*1024*1024)throw new InvalidDataException("Opaque SignedValue declared size limit exceeded.");entries.Add(new(entry,path,part,value,length,description));
        }
        if(entries.Any(e=>descriptions.Contains(e.SignedValuePart)||values.Contains(e.DescriptionPart)))throw new InvalidDataException("Signature value/description alias.");return Array.AsReadOnly(entries.ToArray());
    }
}
