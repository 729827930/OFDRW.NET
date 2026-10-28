using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Attachment metadata. ID is an opaque string, not a graphical ST_ID. Size is informational KiB.
/// FileLoc is relative to the attachment index. No payload is executed or interpreted.</summary>
public sealed record OfdAttachment(string Id, string Name, string? FileLocation = null, string? Format = null,
    string? CreationDate = null, string? ModificationDate = null, double? SizeKiB = null,
    bool Visible = true, string Usage = "none")
{
    public void Validate(OfdParsingOptions? options = null)
    {
        Text(Id,128,false);Text(Name,1024,false);Text(Format,128,true);Text(Usage,128,false);
        if(SizeKiB is{}size&&(!double.IsFinite(size)||size<0))throw new InvalidDataException("Attachment Size must be finite nonnegative KiB.");
        Date(CreationDate,options??new());Date(ModificationDate,options??new());
        if(FileLocation!=null)Text(FileLocation,2048,false);
    }
    private static void Text(string? value,int max,bool optional)
    {
        if(value==null){if(optional)return;throw new ArgumentException("Required attachment metadata is null.");}
        if(string.IsNullOrWhiteSpace(value)||value.Length>max||value.Any(char.IsControl))throw new InvalidDataException("Attachment metadata is empty, excessive or contains control characters.");
        XmlConvert.VerifyXmlChars(value);
    }
    private static void Date(string? value,OfdParsingOptions options)
    {
        if(value==null)return;
        var formats=new List<string>{"yyyy-MM-dd","yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd HH:mm:ss","yyyy/MM/dd HH:mm:ss"};
        if(options.AllowNonPaddedDates)foreach(var separator in new[]{"-","/"})foreach(var suffix in new[]{"","'T'H:m:s"," H:m:s"})formats.Add("yyyy"+separator+"M"+separator+"d"+suffix);
        if(value.Length>32||!DateTime.TryParseExact(value,formats.ToArray(),CultureInfo.InvariantCulture,DateTimeStyles.None,out _))throw new NotSupportedException("Unsupported attachment local date/time; offsets and fractional seconds are not supported.");
    }
    public XElement ToXml()
    {
        Validate();return OfdXml.Element("Attachment",new XAttribute("ID",Id),new XAttribute("Name",Name),
            Format==null?null:new XAttribute("Format",Format),CreationDate==null?null:new XAttribute("CreationDate",CreationDate),
            ModificationDate==null?null:new XAttribute("ModDate",ModificationDate),SizeKiB==null?null:new XAttribute("Size",OfdXml.Number(SizeKiB.Value)),
            new XAttribute("Visible",Visible),new XAttribute("Usage",Usage),FileLocation==null?null:OfdXml.Element("FileLoc",FileLocation));
    }
    public static OfdAttachment Parse(XElement e,OfdParsingOptions? options=null)
    {
        AttachmentList.Check(e,"Attachment","ID Name Format CreationDate ModDate Size Visible Usage","FileLoc");
        if(e.Elements().Skip(1).Any())throw new InvalidDataException("Duplicate attachment FileLoc.");
        var file=e.Element(OfdXml.Namespace+"FileLoc");if(file!=null)AttachmentList.Check(file,"FileLoc","","");
        var result=new OfdAttachment(e.RequireAttribute("ID"),e.RequireAttribute("Name"),file?.Value.Trim(),(string?)e.Attribute("Format"),
            (string?)e.Attribute("CreationDate"),(string?)e.Attribute("ModDate"),e.Attribute("Size")is{}size?OfdXml.ParseNumber(size.Value):null,
            e.Attribute("Visible")is{}visible?XmlConvert.ToBoolean(visible.Value):true,(string?)e.Attribute("Usage")??"none");result.Validate(options);return result;
    }
}

public static class AttachmentList
{
    public static IReadOnlyList<OfdAttachment> Parse(XDocument xml,OfdParsingOptions? options=null)
    {
        var root=OfdXml.RequireRoot(xml,"Attachments");Check(root,"Attachments","","Attachment");
        if(root.Elements().Take(129).Count()>128)throw new InvalidDataException("Attachment count exceeds128.");
        var values=root.Elements().Select(e=>OfdAttachment.Parse(e,options)).ToArray();
        if(values.Select(a=>a.Id).Distinct(StringComparer.Ordinal).Count()!=values.Length)throw new InvalidDataException("Duplicate attachment ID.");
        if(values.Sum(a=>(long)a.ToXml().ToString(SaveOptions.DisableFormatting).Length)>256*1024)throw new InvalidDataException("Attachment metadata budget exceeded.");
        return Array.AsReadOnly(values);
    }
    public static XDocument ToXml(IEnumerable<OfdAttachment> attachments)=>OfdXml.Document(OfdXml.Element("Attachments",attachments.Select(a=>a.ToXml())));
    internal static void Check(XElement e,string name,string attributes,string children)
    {
        if(e.Name!=OfdXml.Namespace+name||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attributes.Split(' ').Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!children.Split(' ').Contains(c.Name.LocalName)))throw new NotSupportedException("Unsupported attachment XML property/child.");
        if(e.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value))&&name!="FileLoc")throw new InvalidDataException("Unexpected attachment XML mixed text.");
    }
}
