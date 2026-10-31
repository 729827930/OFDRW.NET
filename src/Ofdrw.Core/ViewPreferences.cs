using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

public enum OfdPageMode { None, FullScreen, UseOutlines, UseThumbs, UseCustomTags, UseLayers, UseAttatchs, UseBookmarks }
public enum OfdPageLayout { OnePage, OneColumn, TwoPageL, TwoColumnL, TwoPageR, TwoColumnR }
public enum OfdTabDisplay { FileName, DocTitle }
public enum OfdZoomMode { Default, FitHeight, FitWidth, FitRect }

/// <summary>Bounded immutable document initial-view hints. These do not change page
/// geometry or enforce a viewer UI. Only a documented subset maps to PDF.</summary>
public sealed class OfdViewPreferences
{
    private readonly XElement snapshot;
    public OfdPageMode PageMode {get;}
    public OfdPageLayout PageLayout {get;}
    public OfdTabDisplay TabDisplay {get;}
    public bool HideToolbar {get;}
    public bool HideMenubar {get;}
    public bool HideWindowUI {get;}
    /// <summary>Positive finite scale ratio in the supported 0.01..64 range, not percent.</summary>
    public double? Zoom {get;}
    public OfdZoomMode? ZoomMode {get;}
    public OfdViewPreferences(OfdPageMode? pageMode=null,OfdPageLayout? pageLayout=null,OfdTabDisplay? tabDisplay=null,
        bool? hideToolbar=null,bool? hideMenubar=null,bool? hideWindowUI=null,double? zoom=null,OfdZoomMode? zoomMode=null)
        :this(Create(pageMode,pageLayout,tabDisplay,hideToolbar,hideMenubar,hideWindowUI,zoom,zoomMode)){}
    private OfdViewPreferences(XElement element)
    {
        XmlSnapshot.Measure(element,64,8192,4);
        try
        {
            foreach(var e in element.DescendantsAndSelf())foreach(var a in e.Attributes())XmlConvert.VerifyXmlChars(a.Value);
            foreach(var n in element.DescendantNodes())
                if(n is XText t)XmlConvert.VerifyXmlChars(t.Value);else if(n is XComment c)XmlConvert.VerifyXmlChars(c.Value);else if(n is XProcessingInstruction pi)XmlConvert.VerifyXmlChars(pi.Data);
        }
        catch(XmlException e){throw new InvalidDataException("Invalid VPreferences XML/Unicode.",e);}
        var fields="PageMode PageLayout TabDisplay HideToolbar HideMenubar HideWindowUI Zoom ZoomMode".Split(' ');
        if(element.Name!=OfdXml.Namespace+"VPreferences"||element.Attributes().Any(a=>!a.IsNamespaceDeclaration)||element.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||!fields.Contains(e.Name.LocalName)))throw new NotSupportedException("Unsupported VPreferences XML property.");
        if(element.Nodes().OfType<XText>().Any(t=>t.Value.Any(c=>c is not(' 'or'\t'or'\r'or'\n'))))throw new InvalidDataException("Unexpected VPreferences mixed text.");
        foreach(var field in fields)
        {
            var nodes=element.Elements(OfdXml.Namespace+field).Take(2).ToArray();if(nodes.Length>1)throw new InvalidDataException("Duplicate VPreferences "+field);
            if(nodes.Any(e=>e.HasElements||e.Attributes().Any(a=>!a.IsNamespaceDeclaration)))throw new NotSupportedException("Unsupported VPreferences field shape.");
        }
        string? Value(string name)=>(string?)element.Element(OfdXml.Namespace+name);
        PageMode=EnumValue(Value("PageMode"),OfdPageMode.None,true);
        PageLayout=EnumValue(Value("PageLayout"),OfdPageLayout.OneColumn,true);
        TabDisplay=EnumValue(Value("TabDisplay"),OfdTabDisplay.FileName,false);
        bool Flag(string name)=>string.Equals(Value(name),"true",StringComparison.OrdinalIgnoreCase);
        HideToolbar=Flag("HideToolbar");HideMenubar=Flag("HideMenubar");HideWindowUI=Flag("HideWindowUI");
        var zoom=Value("Zoom");var mode=Value("ZoomMode");if(zoom!=null&&mode!=null)throw new InvalidDataException("Ambiguous VPreferences Zoom and ZoomMode.");
        if(zoom!=null)
        {
            if(!double.TryParse(JavaTrim(zoom),NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)||value is <0.01 or >64)throw new NotSupportedException("VPreferences Zoom supports finite decimal ratios 0.01..64 only.");Zoom=value;
        }
        if(mode!=null)
        {
            if(!Enum.GetNames<OfdZoomMode>().Contains(mode))throw new NotSupportedException("Unknown exact VPreferences ZoomMode.");ZoomMode=Enum.Parse<OfdZoomMode>(mode);
        }
        snapshot=new(element);
    }
    private static string JavaTrim(string value)
    {var start=0;var end=value.Length;while(start<end&&value[start]<=0x20)start++;while(end>start&&value[end-1]<=0x20)end--;return value[start..end];}
    // Pinned Java equalsIgnoreCase compared with ASCII enum names. Java's
    // per-char Unicode fold also admits dotted/dotless I, long S and Kelvin K;
    // invariant .NET casing differs. No normalization or multi-char folding.
    private static bool JavaEnumEquals(string name,string value)
    {
        if(name.Length!=value.Length)return false;
        static char Fold(char c)=>c switch{'\u0130'or'\u0131'=>'i','\u017f'=>'s','\u212a'=>'k',>= 'A'and<= 'Z'=>(char)(c+32),_=>c};
        for(var i=0;i<name.Length;i++)if(Fold(name[i])!=Fold(value[i]))return false;return true;
    }
    private static T EnumValue<T>(string? raw,T fallback,bool trim)where T:struct,Enum
    {
        if(raw==null||JavaTrim(raw).Length==0)return fallback;var value=trim?JavaTrim(raw):raw;
        var name=Enum.GetNames<T>().FirstOrDefault(n=>JavaEnumEquals(n,value));return name==null?throw new NotSupportedException("Unknown VPreferences "+typeof(T).Name):Enum.Parse<T>(name);
    }
    private static XElement Create(OfdPageMode? mode,OfdPageLayout? layout,OfdTabDisplay? tab,bool? toolbar,bool? menu,bool? ui,double? zoom,OfdZoomMode? zoomMode)
    {
        string? Name<T>(T? value)where T:struct,Enum=>value is{}v?Enum.IsDefined(v)?v.ToString():throw new ArgumentOutOfRangeException(nameof(value)):null;
        if(zoom!=null&&zoomMode!=null)throw new ArgumentException("Choose Zoom or ZoomMode, not both.");
        XElement? Field(string n,string? value)=>value==null?null:OfdXml.Element(n,value);
        return OfdXml.Element("VPreferences",Field("PageMode",Name(mode)),Field("PageLayout",Name(layout)),Field("TabDisplay",Name(tab)),
            Field("HideToolbar",toolbar?.ToString().ToLowerInvariant()),Field("HideMenubar",menu?.ToString().ToLowerInvariant()),Field("HideWindowUI",ui?.ToString().ToLowerInvariant()),
            Field("Zoom",zoom?.ToString("R",CultureInfo.InvariantCulture)),Field("ZoomMode",Name(zoomMode)));
    }
    public static OfdViewPreferences Parse(XElement element){ArgumentNullException.ThrowIfNull(element);return new(element);}
    internal static OfdViewPreferences? ParseDocument(XElement document)
    {var nodes=document.Elements().Where(e=>e.Name.LocalName=="VPreferences").Take(2).ToArray();return nodes.Length>1?throw new InvalidDataException("Duplicate/ambiguous VPreferences."):nodes.Length==0?null:Parse(nodes[0]);}
    public XElement ToXml()=>new(snapshot);
    /// <summary>Effective equality between present declarations. Absence of the entire declaration is distinct; null and explicit Default zoom are alike.</summary>
    public bool HasSameEffectiveValues(OfdViewPreferences? other)
    {
        if(other==null)return false;return PageMode==other.PageMode&&PageLayout==other.PageLayout&&TabDisplay==other.TabDisplay&&HideToolbar==other.HideToolbar&&HideMenubar==other.HideMenubar&&HideWindowUI==other.HideWindowUI&&Zoom==other.Zoom&&(ZoomMode??OfdZoomMode.Default)==(other.ZoomMode??OfdZoomMode.Default);
    }
}
