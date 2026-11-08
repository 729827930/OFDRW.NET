using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
internal static class SignatureReferenceCommands
{
    public static int Run(string[] args)
    {
        if(args[0]=="compare-reference-digests")
        {
            if(args.Length!=3)throw new ArgumentException("compare-reference-digests input.ofd untrusted-references.xml");using var xml=File.OpenRead(args[2]);if(xml.Length>1024*1024)throw new InvalidDataException("Reference manifest exceeds1MiB.");var refs=OfdSignatureReferences.Parse(OfdXml.Load(xml).Root??throw new InvalidDataException("Missing References root."));using var source=OfdReader.Open(args[1]);var report=ReferenceDigestComparer.CompareManifest(source,refs);Print(report);return report.AllListedDigestsMatch?0:2;
        }
        if(args.Length is not(2 or 3))throw new ArgumentException("inspect-signatures|inspect-signature-chains|compare-signature-reference-digests input.ofd [one-based-document-number]");var doc=args.Length==3?int.Parse(args[2],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture)-1:0;if(doc<0)throw new ArgumentOutOfRangeException(nameof(args));using var reader=OfdReader.Open(args[1]);
        if(args[0]=="inspect-signature-chains"){var report=reader.ReadSignatureDiagnostics(doc);Print(report);return 0;}
        if(args[0]=="inspect-signatures")
        {var values=reader.ReadSignatureMetadata(doc);Print(new{Scope="Signature metadata only. XML declarations only; no SignedValue payload, certificate/key-store operations or digest/signature/trust verification.",CryptographicSignatureStatus="NOT_VERIFIED",DocumentNumber=doc+1,Signatures=values.Select(v=>new{v.Entry,v.IndexPart,v.DescriptionPart,v.SignedValuePart,v.SignedValueDeclaredBytes,v.Description.ProviderName,v.Description.SignatureMethod,v.Description.SignatureDateTime,v.Description.UninterpretedSignedInfoFields,v.Description.ExtraSummaries,v.Description.References.CheckMethod,v.Description.References.References})});return 0;}
        var result=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,doc);Print(result);return result.AllListedDigestsMatch?0:2;
    }
    private static void Print(object value)
    {var text=JsonSerializer.Serialize(value,new JsonSerializerOptions{WriteIndented=true,MaxDepth=32,Converters={new JsonStringEnumConverter()}});if(Encoding.UTF8.GetByteCount(text)>4*1024*1024)throw new InvalidDataException("Digest inspection/report JSON exceeds4MiB.");Console.WriteLine(text);}
}
