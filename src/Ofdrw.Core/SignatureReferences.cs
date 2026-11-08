using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Declared digest value only. Neither this value nor its containing XML is authenticated.</summary>
public sealed record OfdDigestReference(string FileRef,string CheckValueBase64);
public enum OfdSignatureType { Seal, Sign }
public sealed record OfdSignatureEntry(string Id,string BaseLocation,OfdSignatureType Type,string? Relative);

/// <summary>Bounded immutable References XML. No digest calculation, authenticity or signature verdict.</summary>
public sealed class OfdSignatureReferences
{
    private readonly XElement snapshot;
    public string? CheckMethod {get;}
    public IReadOnlyList<OfdDigestReference> References {get;}
    private OfdSignatureReferences(XElement root,int maxReferences)
    {
        SignatureXml.Bounds(root,20000,1024*1024,8);SignatureXml.Shape(root,"References","CheckMethod","Reference");
        CheckMethod=(string?)root.Attribute("CheckMethod");if(CheckMethod?.Length>128)throw new InvalidDataException("Digest method text limit exceeded.");
        var result=new List<OfdDigestReference>();foreach(var node in root.Elements())
        {
            if(result.Count>=maxReferences)throw new InvalidDataException("Signature reference count exceeded.");SignatureXml.Shape(node,"Reference","FileRef","CheckValue");
            var file=node.RequireAttribute("FileRef");if(file.Length>1024||!file.StartsWith('/'))throw new NotSupportedException("Reference FileRef must be an absolute package location of at most1024 characters.");
            var value=SignatureXml.One(node,"CheckValue",true)!;SignatureXml.Shape(value,"CheckValue","","",true);
            var raw=SignatureXml.Trim(value.Value);if(raw.Length is <1 or >172||raw.Any(c=>!(c is >= 'A'and<= 'Z'or>= 'a'and<= 'z'or>= '0'and<= '9'or'+'or'/'or'=')))throw new InvalidDataException("CheckValue requires bounded basic Base64 without internal whitespace.");
            if(raw.Length%4==1||raw.Contains('=')&&raw.Length%4!=0)throw new InvalidDataException("Invalid digest Base64 padding.");
            byte[] bytes;try{bytes=Convert.FromBase64String(raw.Contains('=')?raw:raw.PadRight(raw.Length+(4-raw.Length%4)%4,'='));}catch(FormatException e){throw new InvalidDataException("Invalid digest Base64.",e);}
            if(bytes.Length is <1 or >128)throw new InvalidDataException("Digest size outside1..128bytes.");result.Add(new(file,Convert.ToBase64String(bytes)));
        }
        if(result.Count==0)throw new InvalidDataException("References must not be empty.");References=Array.AsReadOnly(result.ToArray());snapshot=new(root);
    }
    public static OfdSignatureReferences Parse(XElement root,int maxReferences=4096)
    {ArgumentNullException.ThrowIfNull(root);if(maxReferences is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(maxReferences));return new(root,maxReferences);}
    public XElement ToXml()=>new(snapshot);
}

/// <summary>Read-only signature list metadata. SignedValue is never opened here.</summary>
public sealed class OfdSignatureIndex
{
    public string? MaxSignId {get;}
    public IReadOnlyList<OfdSignatureEntry> Entries {get;}
    private readonly XElement snapshot;
    private OfdSignatureIndex(XElement root,int maxSignatures)
    {
        SignatureXml.Bounds(root,1024,128*1024,8);SignatureXml.Shape(root,"Signatures","","MaxSignId Signature");var max=SignatureXml.One(root,"MaxSignId",false);if(max!=null){SignatureXml.Shape(max,"MaxSignId","","",true);if(max.Value.Length>64)throw new InvalidDataException("MaxSignId length limit.");MaxSignId=max.Value;}
        var entries=new List<OfdSignatureEntry>();var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var node in root.Elements(OfdXml.Namespace+"Signature"))
        {
            if(entries.Count>=maxSignatures)throw new InvalidDataException("Signature count exceeded.");SignatureXml.Shape(node,"Signature","ID Type BaseLoc Relative","");var id=node.RequireAttribute("ID");if(id.Length>64)throw new InvalidDataException("Signature ID length limit.");XmlConvert.VerifyNCName(id);if(!ids.Add(id))throw new InvalidDataException("Duplicate signature ID.");
            var raw=SignatureXml.Trim((string?)node.Attribute("Type")??"");static string Fold(string s)=>new(s.Select(c=>c switch{'\u0130'or'\u0131'=>'i','\u017f'=>'s','\u212a'=>'k',>= 'A'and<= 'Z'=>(char)(c+32),_=>c}).ToArray());
            var type=Fold(raw)switch{""or"seal"=>OfdSignatureType.Seal,"sign"=>OfdSignatureType.Sign,_=>throw new NotSupportedException("Unknown signature type.")};var relative=(string?)node.Attribute("Relative");if(relative?.Length>64)throw new InvalidDataException("Relative signature ID length limit.");
            entries.Add(new(id,node.RequireAttribute("BaseLoc"),type,relative));
        }
        Entries=Array.AsReadOnly(entries.ToArray());snapshot=new(root);
    }
    public static OfdSignatureIndex Parse(XElement root,int maxSignatures=64)
    {ArgumentNullException.ThrowIfNull(root);if(maxSignatures is <1 or >128)throw new ArgumentOutOfRangeException(nameof(maxSignatures));return new(root,maxSignatures);}
    public XElement ToXml()=>new(snapshot);
}

/// <summary>Bounded structural summary of one element inside an uninterpreted SignedInfo field.
/// Names, namespace, relative depth and counts only; no text values, external targets or semantics.</summary>
public sealed record SignatureExtraSummary(string Field,string Name,string Namespace,int Depth,int Attributes,int TextCharacters);

public sealed class OfdSignatureDescription
{
    private readonly XElement snapshot;
    public string ProviderName {get;}
    public string? SignatureMethod {get;}
    public string? SignatureDateTime {get;}
    public string SignedValue {get;}
    public OfdSignatureReferences References {get;}
    public IReadOnlyList<string> UninterpretedSignedInfoFields {get;}
    /// <summary>Flattened bounded summaries of Seal/StampAnnot/Parameters/Provider.ExtendData elements.
    /// Never interpreted, fetched or verified; values are represented only by lengths.</summary>
    public IReadOnlyList<SignatureExtraSummary> ExtraSummaries {get;}
    private OfdSignatureDescription(XElement root,int maxReferences)
    {
        SignatureXml.Bounds(root,25000,2*1024*1024,16);SignatureXml.Shape(root,"Signature","","SignedInfo SignedValue");var info=SignatureXml.One(root,"SignedInfo",true)!;SignatureXml.Shape(info,"SignedInfo","","Provider SignatureMethod SignatureDateTime References StampAnnot Seal Parameters");
        var provider=SignatureXml.One(info,"Provider",true)!;SignatureXml.Shape(provider,"Provider","ProviderName Version Company ProtocolVer","ExtendData");ProviderName=provider.RequireAttribute("ProviderName");if(SignatureXml.Trim(ProviderName).Length==0||ProviderName.Length>256||provider.Attributes().Any(a=>!a.IsNamespaceDeclaration&&a.Value.Length>256))throw new InvalidDataException("Provider attribute length/value limit.");
        foreach(var n in new[]{"SignatureMethod","SignatureDateTime","Seal","Parameters"})SignatureXml.One(info,n,false);SignatureXml.One(provider,"ExtendData",false);
        string? Text(string name){var n=SignatureXml.One(info,name,false);if(n==null)return null;SignatureXml.Shape(n,name,"","",true);if(n.Value.Length>256)throw new InvalidDataException("Signature scalar metadata too long.");return n.Value;}
        SignatureMethod=Text("SignatureMethod");SignatureDateTime=Text("SignatureDateTime");References=OfdSignatureReferences.Parse(SignatureXml.One(info,"References",true)!,maxReferences);
        var value=SignatureXml.One(root,"SignedValue",true)!;SignatureXml.Shape(value,"SignedValue","","",true);SignedValue=value.Value;
        var extra=new List<SignatureExtraSummary>();var extraNodes=0;
        void Extra(string field,XElement container)
        {
            if(container.ToString(SaveOptions.DisableFormatting).Length>16384)throw new InvalidDataException("Signature uninterpreted field serialized size exceeds16Ki characters.");
            var nodes=0;var attributes=0;var text=0;
            void Walk(XElement element,int depth)
            {
                if(++nodes>256)throw new InvalidDataException("Signature uninterpreted field node limit exceeded.");
                if(depth>8)throw new InvalidDataException("Signature uninterpreted field depth limit exceeded.");
                var count=element.Attributes().Count(a=>!a.IsNamespaceDeclaration);
                attributes+=count;if(attributes>64)throw new InvalidDataException("Signature uninterpreted field attribute limit exceeded.");
                var directText=element.Nodes().OfType<XText>().Sum(t=>t.Value.Length);
                text+=directText;if(text>4096)throw new InvalidDataException("Signature uninterpreted field text limit exceeded.");
                if(++extraNodes>512)throw new InvalidDataException("Signature uninterpreted aggregate node limit exceeded.");
                extra.Add(new(field,element.Name.LocalName,element.Name.NamespaceName,depth,count,directText));
                foreach(var node in element.Nodes())
                    if(node is XComment or XProcessingInstruction)throw new NotSupportedException("Signature uninterpreted fields require element/text nodes only.");
                foreach(var child in element.Elements())Walk(child,depth+1);
            }
            Walk(container,1);
        }
        foreach(var name in new[]{"Seal","StampAnnot","Parameters"})foreach(var field in info.Elements(OfdXml.Namespace+name))Extra(name,field);
        if(provider.Element(OfdXml.Namespace+"ExtendData")is{} extend)Extra("Provider.ExtendData",extend);
        ExtraSummaries=Array.AsReadOnly(extra.ToArray());
        UninterpretedSignedInfoFields=Array.AsReadOnly(info.Elements().Where(n=>n.Name.LocalName is "Seal"or"StampAnnot"or"Parameters").Select(n=>n.Name.LocalName).Concat(provider.HasElements?["Provider.ExtendData"]:Array.Empty<string>()).ToArray());snapshot=new(root);
    }
    public static OfdSignatureDescription Parse(XElement root,int maxReferences=4096)
    {ArgumentNullException.ThrowIfNull(root);if(maxReferences is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(maxReferences));return new(root,maxReferences);}
    public XElement ToXml()=>new(snapshot);
}

internal static class SignatureXml
{
    internal static string Trim(string value){var first=0;var last=value.Length;while(first<last&&value[first]<=32)first++;while(last>first&&value[last-1]<=32)last--;return value[first..last];}
    internal static void Bounds(XElement root,int nodes,long chars,int depth)
    {
        XmlSnapshot.Measure(root,nodes,chars,depth);foreach(var e in root.DescendantsAndSelf())foreach(var a in e.Attributes())XmlConvert.VerifyXmlChars(a.Value);
        foreach(var n in root.DescendantNodes())if(n is XText t)XmlConvert.VerifyXmlChars(t.Value);else if(n is XComment c)XmlConvert.VerifyXmlChars(c.Value);else if(n is XProcessingInstruction p)XmlConvert.VerifyXmlChars(p.Data);
    }
    internal static XElement? One(XElement root,string name,bool required)
    {var all=root.Elements(OfdXml.Namespace+name).Take(2).ToArray();if(all.Length>1||required&&all.Length==0)throw new InvalidDataException("Missing/duplicate signature field: "+name);return all.FirstOrDefault();}
    internal static void Shape(XElement root,string name,string attrs,string children,bool text=false)
    {
        if(root.Name!=OfdXml.Namespace+name||root.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Split(' ').Contains(a.Name.LocalName)))||root.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||!children.Split(' ').Contains(e.Name.LocalName)))throw new NotSupportedException("Unsupported signature metadata field/attribute: "+name);
        if(!text&&root.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new InvalidDataException("Unexpected signature mixed text.");
    }
}
