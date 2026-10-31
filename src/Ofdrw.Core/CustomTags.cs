using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Uninterpreted detached custom-tag declaration. TypeID is a type label,
/// not a unique object ID; repeated labels and ordered entries are permitted.</summary>
public sealed class OfdCustomTag
{
    public string TypeId{get;}
    public string? NameSpace{get;}
    public string FileLocation{get;}
    public string? SchemaLocation{get;}
    public OfdCustomTag(string typeId,string fileLocation,string? nameSpace=null,string? schemaLocation=null)
    {
        Text(typeId,256,false);Text(fileLocation,1024,false);if(nameSpace!=null)Text(nameSpace,2048,true);if(schemaLocation!=null)Text(schemaLocation,1024,false);
        TypeId=typeId;FileLocation=fileLocation;NameSpace=nameSpace;SchemaLocation=schemaLocation;
    }
    private static void Text(string value,int max,bool empty)
    {
        ArgumentNullException.ThrowIfNull(value);if(value.Length>max||!empty&&value.All(c=>c<=0x20))throw new ArgumentException("Custom tag text is empty or exceeds its field budget.");XmlConvert.VerifyXmlChars(value);
    }
    public XElement ToXml()=>OfdXml.Element("CustomTag",new XAttribute("TypeID",TypeId),NameSpace==null?null:new XAttribute("NameSpace",NameSpace),SchemaLocation==null?null:OfdXml.Element("SchemaLoc",SchemaLocation),OfdXml.Element("FileLoc",FileLocation));
    internal static OfdCustomTag Parse(XElement xml)
    {
        if(xml.Name!=OfdXml.Namespace+"CustomTag"||xml.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not("TypeID"or"NameSpace")))||xml.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new NotSupportedException("Unsupported CustomTag declaration.");
        foreach(var c in xml.Elements())if(c.Name.Namespace!=OfdXml.Namespace||c.Name.LocalName is not("SchemaLoc"or"FileLoc")||c.HasElements||c.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Unsupported CustomTag location.");
        var files=xml.Elements(OfdXml.Namespace+"FileLoc").ToArray();var schemas=xml.Elements(OfdXml.Namespace+"SchemaLoc").ToArray();if(files.Length!=1||schemas.Length>1)throw new InvalidDataException("CustomTag requires one FileLoc and at most one SchemaLoc.");
        return new(xml.RequireAttribute("TypeID"),files[0].Value.Trim(' ','\t','\r','\n'),(string?)xml.Attribute("NameSpace"),schemas.Length==0?null:schemas[0].Value.Trim(' ','\t','\r','\n'));
    }
}

public sealed class OfdCustomTags
{
    public IReadOnlyList<OfdCustomTag> Entries{get;}
    public OfdCustomTags(IEnumerable<OfdCustomTag> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);var list=entries.Take(65).ToArray();if(list.Length>64||list.Any(e=>e==null))throw new InvalidDataException("Custom tag catalog is limited to64 nonnull entries.");Entries=Array.AsReadOnly(list);
    }
    public XDocument ToXml()=>OfdXml.Document(OfdXml.Element("CustomTags",Entries.Select(e=>e.ToXml())));
    public static OfdCustomTags Parse(XDocument xml)
    {
        var root=OfdXml.RequireRoot(xml,"CustomTags");if(root.Attributes().Any(a=>!a.IsNamespaceDeclaration)||root.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new NotSupportedException("Unsupported CustomTags index.");
        if(root.DescendantNodes().Take(4097).Count()>4096)throw new InvalidDataException("Custom tag index node budget exceeded.");return new(root.Elements().Select(OfdCustomTag.Parse));
    }
}

/// <summary>Owned raw XML bytes. No XSD validation, external resolution or ID interpretation.</summary>
public sealed class CustomTagContent
{
    private readonly byte[] data;
    private readonly byte[]? schema;
    public string TypeId{get;}
    public string? NameSpace{get;}
    public int DataLength=>data.Length;
    public int SchemaLength=>schema?.Length??0;
    public CustomTagContent(string typeId,byte[] xml,string? nameSpace=null,byte[]? schemaXml=null)
    {
        _=new OfdCustomTag(typeId,"content.xml",nameSpace,schemaXml==null?null:"schema.xsd");ArgumentNullException.ThrowIfNull(xml);if(xml.Length is <1 or >2*1024*1024||schemaXml?.Length is <1 or >256*1024)throw new InvalidDataException("Custom XML part size outside supported budget.");data=xml.ToArray();schema=schemaXml?.ToArray();ValidateXml(data);if(schema!=null)ValidateXml(schema,true);
        TypeId=typeId;NameSpace=nameSpace;
    }
    public byte[] GetData()=>data.ToArray();
    public byte[]? GetSchema()=>schema?.ToArray();
    public static XDocument ValidateXml(byte[] bytes,bool schema=false)
    {
        ArgumentNullException.ThrowIfNull(bytes);var limit=schema?256*1024:2*1024*1024;if(bytes.Length==0||bytes.Length>limit)throw new InvalidDataException("Custom XML part size outside supported budget.");
        using var stream=new MemoryStream(bytes,false);var xml=OfdXml.Load(stream,limit,32);if(xml.Root==null||xml.DescendantNodes().Take(20001).Count()>20000)throw new InvalidDataException("Custom XML node budget exceeded.");return xml;
    }
}
