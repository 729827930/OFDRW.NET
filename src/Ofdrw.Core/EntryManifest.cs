using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Opaque declaration ID and package location, not a digest or an authenticated file.</summary>
public sealed class OfdEntryFile
{
    public string Id {get;}
    public string FileLocation {get;}
    public OfdEntryFile(string id,string fileLocation)
    {OfdEntryManifest.Text(id,128,false);OfdEntryManifest.Text(fileLocation,1024,false);Id=id;FileLocation=fileLocation;}
    public XElement ToXml()=>OfdXml.Element("File",new XAttribute("ID",Id),new XAttribute("FileLoc",FileLocation));
    internal static OfdEntryFile Parse(XElement e)
    {OfdEntryManifest.Check(e,"File","ID FileLoc","");return new(e.RequireAttribute("ID"),e.RequireAttribute("FileLoc"));}
}

/// <summary>Bounded detached OFD2-style declaration from the pinned DocEntries structure.
/// File name is OFDEntries.xml. Dates remain lexical because upstream DATE writer/DATETIME reader
/// disagree. Locations and duplicate IDs remain declarations; no resolution, payload or signature access.</summary>
public sealed class OfdEntryManifest
{
    public const string PartName="OFDEntries.xml";
    public string Id {get;}
    public string SignedValueLocation {get;}
    public string? CreatorName {get;}
    public string? Version {get;}
    public string? CreationDate {get;}
    public IReadOnlyList<OfdEntryFile> Files {get;}
    public OfdEntryManifest(string id,string signedValueLocation,IEnumerable<OfdEntryFile> files,
        string? creatorName=null,string? version=null,string? creationDate=null)
    {
        Text(id,128,false);Text(signedValueLocation,1024,false);if(creatorName!=null)Text(creatorName,256,true);if(version!=null)Text(version,128,true);if(creationDate!=null)Text(creationDate,64,true);ArgumentNullException.ThrowIfNull(files);
        var copy=files.Take(4097).ToArray();if(copy.Length>4096||copy.Any(x=>x==null))throw new InvalidDataException("Entry manifest requires at most4096 nonnull File declarations.");
        long characters=id.Length+signedValueLocation.Length+(creatorName?.Length??0)+(version?.Length??0)+(creationDate?.Length??0);
        foreach(var file in copy){characters+=file.Id.Length+file.FileLocation.Length;if(characters>1024*1024)throw new InvalidDataException("Entry manifest field-character budget exceeds1MiB.");}
        Id=id;SignedValueLocation=signedValueLocation;CreatorName=creatorName;Version=version;CreationDate=creationDate;Files=Array.AsReadOnly(copy);
    }
    internal static void Text(string value,int maximum,bool empty)
    {ArgumentNullException.ThrowIfNull(value);if(value.Length>maximum||!empty&&value.All(c=>c<=0x20))throw new ArgumentException("Entry manifest field is empty or exceeds its bounded length.");XmlConvert.VerifyXmlChars(value);}
    internal static void Check(XElement e,string name,string attributes,string children)
    {
        var allowedAttributes=attributes.Split(' ',StringSplitOptions.RemoveEmptyEntries);var allowedChildren=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(e.Name!=OfdXml.Namespace+name||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!allowedAttributes.Contains(a.Name.LocalName,StringComparer.Ordinal)))||
            e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!allowedChildren.Contains(c.Name.LocalName,StringComparer.Ordinal))||e.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new NotSupportedException("Unsupported entry manifest XML structure: "+name);
    }
    public XDocument ToXml()=>OfdXml.Document(OfdXml.Element("DocEntries",new XAttribute("ID",Id),
        CreatorName==null?null:new XAttribute("CreatorName",CreatorName),Version==null?null:new XAttribute("Version",Version),CreationDate==null?null:new XAttribute("CreationDate",CreationDate),
        OfdXml.Element("SignedValueLoc",SignedValueLocation),OfdXml.Element("FileList",Files.Select(f=>f.ToXml()))));
    public static OfdEntryManifest Parse(XDocument xml)
    {
        ArgumentNullException.ThrowIfNull(xml);_=XmlSnapshot.Measure(xml,16384,1024*1024,8);var root=OfdXml.RequireRoot(xml,"DocEntries");Check(root,"DocEntries","ID CreatorName Version CreationDate","SignedValueLoc FileList");
        var signatures=root.Elements(OfdXml.Namespace+"SignedValueLoc").ToArray();var lists=root.Elements(OfdXml.Namespace+"FileList").ToArray();
        if(signatures.Length!=1||lists.Length!=1)throw new InvalidDataException("Entry manifest requires one SignedValueLoc and one FileList.");
        var signature=signatures[0];if(signature.HasElements||signature.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("SignedValueLoc must be plain location text.");
        Check(lists[0],"FileList","","File");
        return new(root.RequireAttribute("ID"),signature.Value.Trim(' ','\t','\r','\n'),lists[0].Elements().Select(OfdEntryFile.Parse),(string?)root.Attribute("CreatorName"),(string?)root.Attribute("Version"),(string?)root.Attribute("CreationDate"));
    }
}
