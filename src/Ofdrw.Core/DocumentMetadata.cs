using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

public sealed record DocumentCustomData(string Name,string Value);

public sealed partial record DocumentInfo
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? Subject {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? Abstract {get;init;}
    private IReadOnlyList<string>? keywords;
    private IReadOnlyList<DocumentCustomData>? customData;
    /// <summary>Exact ordered Keyword text, including empty/duplicate/whitespace values. Null means no container.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Keywords {get=>keywords;init=>keywords=DocumentMetadata.SnapshotKeywords(value);}
    /// <summary>Exact ordered Name/value entries; duplicate names are retained. Null means no container.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DocumentCustomData>? CustomData {get=>customData;init=>customData=DocumentMetadata.SnapshotCustomData(value);}
    public string? GetCustomDataValue(string name)
    {ArgumentNullException.ThrowIfNull(name);return CustomData?.FirstOrDefault(d=>string.Equals(d.Name,name,StringComparison.Ordinal))?.Value;}
}

/// <summary>Bounded plain document metadata, never markup, resource paths or executable data.</summary>
public static class DocumentMetadata
{
    public const int MaxExtendedCharacters=32768,MaxKeywords=128,MaxCustomData=64;
    public static bool HasExtended(DocumentInfo info)=>info.Subject!=null||info.Abstract!=null||info.Keywords!=null||info.CustomData!=null||info.DocUsage!=null;
    private static void Text(string? text,int maximum,string label,bool required=false)
    {
        if(text is null){if(required)throw new ArgumentException(label+" cannot be null.");return;}
        if(text.Length>maximum||required&&string.IsNullOrWhiteSpace(text))throw new InvalidDataException(label+" exceeds its length/empty-value bound.");
        try{XmlConvert.VerifyXmlChars(text);}catch(XmlException e){throw new InvalidDataException("Invalid XML/Unicode metadata text: "+label,e);}
    }
    internal static IReadOnlyList<string>? SnapshotKeywords(IReadOnlyList<string>? input)
    {
        if(input is null)return null;var n=input.Count;if(n<0||n>MaxKeywords)throw new InvalidDataException("Document keyword count exceeds128.");
        var copy=new string[n];long chars=0;
        for(var i=0;i<n;i++){var item=input[i]??throw new ArgumentException("Null Keyword.");Text(item,4096,"Keyword");chars+=item.Length;if(chars>MaxExtendedCharacters)throw new InvalidDataException("Keyword character budget exceeded.");copy[i]=item;}
        return Array.AsReadOnly(copy);
    }
    internal static IReadOnlyList<DocumentCustomData>? SnapshotCustomData(IReadOnlyList<DocumentCustomData>? input)
    {
        if(input is null)return null;var n=input.Count;if(n<0||n>MaxCustomData)throw new InvalidDataException("Document custom-data count exceeds64.");
        var copy=new DocumentCustomData[n];long chars=0;
        for(var i=0;i<n;i++)
        {var item=input[i]??throw new ArgumentException("Null CustomData.");Text(item.Name,256,"CustomData Name",true);Text(item.Value,4096,"CustomData value");if(item.Value is null)throw new ArgumentException("CustomData value cannot be null.");chars+=(long)item.Name.Length+item.Value.Length;if(chars>MaxExtendedCharacters)throw new InvalidDataException("Custom-data character budget exceeded.");copy[i]=item;}
        return Array.AsReadOnly(copy);
    }
    public static long ExtendedCharacterCount(DocumentInfo info)
    {ArgumentNullException.ThrowIfNull(info);return (long)(info.Subject?.Length??0)+(info.Abstract?.Length??0)+(info.DocUsage?.Length??0)+(info.Keywords?.Sum(s=>(long)s.Length)??0)+(info.CustomData?.Sum(d=>(long)d.Name.Length+d.Value.Length)??0);}
    public static void ValidateExtended(DocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);Text(info.Subject,4096,"Subject");Text(info.Abstract,16384,"Abstract");Text(info.DocUsage,256,"DocUsage");
        if(ExtendedCharacterCount(info)>MaxExtendedCharacters)throw new InvalidDataException("Document extended metadata exceeds32768characters.");
    }
    public static void ValidateForEdit(DocumentInfo info,int maximumCharacters=32768)
    {
        if(maximumCharacters<=0)throw new ArgumentOutOfRangeException(nameof(maximumCharacters));ValidateExtended(info);var count=ExtendedCharacterCount(info);
        foreach(var text in new[]{info.Title,info.Author,info.Creator,info.CreatorVersion}){Text(text,int.MaxValue,"Editable metadata scalar");count+=text?.Length??0;}
        if(count>maximumCharacters)throw new InvalidDataException("Complete edited metadata character limit exceeded.");
    }
    private static void Shape(XElement e,string attributes,string children)
    {
        var attrs=attributes.Split(' ',StringSplitOptions.RemoveEmptyEntries);var names=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(e.Name.Namespace!=OfdXml.Namespace||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!names.Contains(c.Name.LocalName)))throw new NotSupportedException("Unsupported extended metadata markup on "+e.Name.LocalName);
        if(children.Length>0&&e.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new InvalidDataException("Unexpected text in metadata container.");
    }
    internal static DocumentInfo ParseExtended(XElement root,DocumentInfo basis)
    {
        if(root.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new InvalidDataException("Unexpected text directly in DocInfo container.");
        if(root.Elements().Any(e=>e.Name.LocalName=="DocUsage"&&e.Name!=OfdXml.Namespace+"DocUsage"))throw new NotSupportedException("Foreign DocUsage namespace.");
        XElement? One(string name){var all=root.Elements(OfdXml.Namespace+name).Take(2).ToArray();if(all.Length>1)throw new InvalidDataException("Duplicate metadata "+name);return all.SingleOrDefault();}
        string? Scalar(string name){var e=One(name);if(e is null)return null;Shape(e,"","");return e.Value;}
        IReadOnlyList<string>? words=null;var kw=One("Keywords");
        if(kw!=null){Shape(kw,"","Keyword");var entries=kw.Elements().Take(MaxKeywords+1).ToArray();if(entries.Length>MaxKeywords)throw new InvalidDataException("Document keyword count exceeds128.");foreach(var e in entries)Shape(e,"","");words=entries.Select(e=>e.Value).ToArray();}
        IReadOnlyList<DocumentCustomData>? custom=null;var cd=One("CustomDatas");
        if(cd!=null){Shape(cd,"","CustomData");var entries=cd.Elements().Take(MaxCustomData+1).ToArray();if(entries.Length>MaxCustomData)throw new InvalidDataException("Document custom-data count exceeds64.");foreach(var e in entries)Shape(e,"Name","");custom=entries.Select(e=>new DocumentCustomData(e.RequireAttribute("Name"),e.Value)).ToArray();}
        var result=basis with{Subject=Scalar("Subject"),Abstract=Scalar("Abstract"),DocUsage=Scalar("DocUsage"),Keywords=words,CustomData=custom};ValidateExtended(result);return result;
    }
}
