using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

public sealed record OfdPrintPermission(bool Printable=true,int Copies=-1);
/// <summary>OFD local date-times without timezone or fractional seconds. Reading only;
/// this subset never claims to enforce document validity periods.</summary>
public sealed record OfdValidityPeriod(DateTime? StartDate=null,DateTime? EndDate=null);

/// <summary>Immutable bounded Permissions declaration. Raw field presence/lexical values
/// survive parsing. Effective booleans/Copies follow the pinned Java getters.
/// This metadata is not encryption, authorization, OS capture control or a print counter.</summary>
public sealed class OfdPermissions
{
    private readonly XElement snapshot;
    public bool Edit {get;}
    public bool Annot {get;}
    public bool Export {get;}
    public bool Signature {get;}
    public bool Watermark {get;}
    public bool PrintScreen {get;}
    public OfdPrintPermission? Print {get;}
    public OfdValidityPeriod? ValidPeriod {get;}
    /// <summary>Conservative admission for this port's selected transforms; every ValidPeriod node refuses, even if empty.</summary>
    public bool IsUnrestricted=>Edit&&Annot&&Export&&Signature&&Watermark&&PrintScreen&&
        (Print==null||Print.Printable&&Print.Copies<0)&&ValidPeriod==null;

    public OfdPermissions(bool? edit=null,bool? annot=null,bool? export=null,bool? signature=null,
        bool? watermark=null,bool? printScreen=null,OfdPrintPermission? print=null,OfdValidityPeriod? validPeriod=null)
        :this(Create(edit,annot,export,signature,watermark,printScreen,print,validPeriod)) { }

    private OfdPermissions(XElement element)
    {
        XmlSnapshot.Measure(element,64,8192,4);
        try
        {
            foreach(var e in element.DescendantsAndSelf())foreach(var a in e.Attributes())XmlConvert.VerifyXmlChars(a.Value);
            foreach(var n in element.DescendantNodes())
                if(n is XText t)XmlConvert.VerifyXmlChars(t.Value);else if(n is XComment c)XmlConvert.VerifyXmlChars(c.Value);else if(n is XProcessingInstruction pi)XmlConvert.VerifyXmlChars(pi.Data);
        }
        catch(XmlException error){throw new InvalidDataException("Invalid XML/Unicode Permissions text.",error);}
        Shape(element,"Permissions","","Edit Annot Export Signature Watermark PrintScreen Print ValidPeriod");
        foreach(var n in new[]{"Edit","Annot","Export","Signature","Watermark","PrintScreen","Print","ValidPeriod"})Unique(element,n);
        bool Flag(string name){var e=element.Element(OfdXml.Namespace+name);if(e==null)return true;Shape(e,name,"","",true);return JavaBoolean(e.Value);}
        Edit=Flag("Edit");Annot=Flag("Annot");Export=Flag("Export");Signature=Flag("Signature");Watermark=Flag("Watermark");PrintScreen=Flag("PrintScreen");
        if(element.Element(OfdXml.Namespace+"Print")is{}p)
        {
            Shape(p,"Print","Printable Copies","");var raw=(string?)p.Attribute("Copies");var copies=-1;
            if(raw!=null&&!AsciiEmpty(raw)&&!JavaInteger(raw,out copies))throw new FormatException("Invalid bounded Permissions Print Copies integer.");
            Print=new(JavaBoolean((string?)p.Attribute("Printable")),copies);
        }
        if(element.Element(OfdXml.Namespace+"ValidPeriod")is{}period)
        {
            Shape(period,"ValidPeriod","StartDate EndDate","");
            DateTime? Value(string name)
            {
                var raw=(string?)period.Attribute(name);if(raw==null||AsciiEmpty(raw))return null;
                return DateTime.TryParseExact(raw,"yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out var dt)
                    ?DateTime.SpecifyKind(dt,DateTimeKind.Unspecified):throw new FormatException("Permissions dates require a real local ISO second, without timezone or rollover.");
            }
            var start=Value("StartDate");var end=Value("EndDate");if(start>end)throw new InvalidDataException("Permissions validity period is reversed.");ValidPeriod=new(start,end);
        }
        snapshot=new XElement(element);
    }
    private static void Shape(XElement e,string name,string attributes,string children,bool text=false)
    {
        var attrs=attributes.Split(' ',StringSplitOptions.RemoveEmptyEntries);var names=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(e.Name!=OfdXml.Namespace+name||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!names.Contains(c.Name.LocalName)))throw new NotSupportedException("Unsupported Permissions XML property/child.");
        if(!text&&e.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new InvalidDataException("Unexpected Permissions mixed text.");
    }
    private static void Unique(XElement e,string name){if(e.Elements(OfdXml.Namespace+name).Skip(1).Any())throw new InvalidDataException("Duplicate Permissions "+name);}
    // Integer.parseInt uses Character.digit on UTF-16 chars: BMP decimal digits,
    // optional ASCII sign, no whitespace or supplementary surrogate pairs.
    private static bool JavaInteger(string raw,out int value)
    {
        value=0;if(raw.Length==0)return false;var negative=raw[0]=='-';var index=raw[0] is '+'or'-'?1:0;if(index==raw.Length)return false;
        long number=0;var limit=negative?2147483648L:int.MaxValue;
        for(;index<raw.Length;index++)
        {
            var digit=CharUnicodeInfo.GetDecimalDigitValue(raw[index]);if(digit<0||number>(limit-digit)/10)return false;number=number*10+digit;
        }
        value=negative?(int)-number:(int)number;return true;
    }
    private static bool AsciiEmpty(string value)=>value.All(c=>c<=0x20);
    // Match Boolean.parseBoolean(raw), with Java's separate trim-empty default.
    // In particular 1, NBSP and a space-wrapped true are NOT escalated to true.
    private static bool JavaBoolean(string? value)=>value==null||AsciiEmpty(value)||string.Equals(value,"true",StringComparison.OrdinalIgnoreCase);
    private static XElement Create(bool? edit,bool? annot,bool? export,bool? signature,bool? watermark,bool? printScreen,OfdPrintPermission? print,OfdValidityPeriod? period)
    {
        XElement? Flag(string name,bool? value)=>value is{}v?OfdXml.Element(name,v?"true":"false"):null;
        string? Date(DateTime? value)
        {
            if(value==null)return null;if(value.Value.Kind!=DateTimeKind.Unspecified||value.Value.Ticks%TimeSpan.TicksPerSecond!=0)throw new ArgumentException("Permissions dates require Unspecified local whole seconds.");
            return value.Value.ToString("yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture);
        }
        var start=Date(period?.StartDate);var end=Date(period?.EndDate);
        return OfdXml.Element("Permissions",Flag("Edit",edit),Flag("Annot",annot),Flag("Export",export),Flag("Signature",signature),Flag("Watermark",watermark),Flag("PrintScreen",printScreen),
            print==null?null:OfdXml.Element("Print",new XAttribute("Printable",print.Printable?"true":"false"),new XAttribute("Copies",print.Copies.ToString(CultureInfo.InvariantCulture))),
            period==null?null:OfdXml.Element("ValidPeriod",start==null?null:new XAttribute("StartDate",start),end==null?null:new XAttribute("EndDate",end)));
    }
    public static OfdPermissions Parse(XElement element){ArgumentNullException.ThrowIfNull(element);return new(element);}
    internal static OfdPermissions? ParseDocument(XElement document)
    {
        var all=document.Elements().Where(e=>e.Name.LocalName=="Permissions").Take(2).ToArray();
        if(all.Length>1)throw new InvalidDataException("Duplicate/ambiguous document Permissions.");
        return all.Length==0?null:Parse(all[0]);
    }
    public XElement ToXml()=>new(snapshot);
    public void RequireUnrestricted(string operation)
    {if(!IsUnrestricted)throw new NotSupportedException(operation+" refuses restrictive Permissions or any ValidPeriod; this subset cannot preserve/enforce those constraints in that operation.");}
}
