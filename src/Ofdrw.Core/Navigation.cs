using System.Xml;
using System.Xml.Linq;
using System.Text.Json.Serialization;

namespace Ofdrw.Core;

public enum DestinationKind { Fit, XYZ, FitH, FitV, FitR }
/// <summary>Direct page target in world mm. XYZ requires both axes. FitH Top and FitV Left default to0 per OFD, not PDF retained position.</summary>
public sealed record OfdDestination(OfdId PageId,DestinationKind Kind=DestinationKind.Fit,double? Left=null,double? Top=null,double? Zoom=null)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public double? Right { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public double? Bottom { get; init; }
    public void Validate()
    {
        PageId.Validate();if(!Enum.IsDefined(Kind))throw new NotSupportedException("Unsupported navigation destination type.");
        if(Kind==DestinationKind.FitR)
        {
            if(Zoom!=null)throw new NotSupportedException("FitR does not accept Zoom.");
            foreach(var value in new[]{Left??0,Top??0,Right??0,Bottom??0})if(!double.IsFinite(value)||Math.Abs(value)>1e9)throw new InvalidDataException("FitR coordinates must be finite and bounded.");
            if((Right??0)<=(Left??0)||(Bottom??0)<=(Top??0))throw new NotSupportedException("FitR requires a positive-area rectangle; no clamping/reordering is performed.");return;
        }
        if(Right!=null||Bottom!=null)throw new NotSupportedException("Right/Bottom are supported only by FitR.");
        if(Kind==DestinationKind.Fit){if(Left!=null||Top!=null||Zoom!=null)throw new NotSupportedException("Fit destinations cannot carry XYZ coordinates in this subset.");return;}
        if(Kind is DestinationKind.FitH or DestinationKind.FitV)
        {
            if(Zoom!=null||Kind==DestinationKind.FitH&&Left!=null||Kind==DestinationKind.FitV&&Top!=null)throw new NotSupportedException("FitH accepts only Top and FitV only Left; ancillary coordinates/zoom are unsupported.");
            var axis=Kind==DestinationKind.FitH?Top??0:Left??0;
            if(!double.IsFinite(axis)||Math.Abs(axis)>1e9)throw new InvalidDataException("Navigation axis must be finite and bounded.");return;
        }
        if(Left==null||Top==null)throw new NotSupportedException("XYZ requires explicit Left and Top; partial axis retention is unsupported.");
        foreach(var value in new[]{Left,Top})if(!double.IsFinite(value!.Value)||Math.Abs(value.Value)>1e9)throw new InvalidDataException("Navigation coordinates must be finite and bounded.");
        if(Zoom is{}z&&(!double.IsFinite(z)||z!=0&&(z<.1||z>64)))throw new InvalidDataException("Navigation Zoom must be0or0.1..64.");
    }
    public XElement ToXml(){Validate();return OfdXml.Element("Dest",new XAttribute("Type",Kind),new XAttribute("PageID",PageId),Left==null?null:OfdXml.Element("Left",OfdXml.Number(Left.Value)),Right==null?null:OfdXml.Element("Right",OfdXml.Number(Right.Value)),Top==null?null:OfdXml.Element("Top",OfdXml.Number(Top.Value)),Bottom==null?null:OfdXml.Element("Bottom",OfdXml.Number(Bottom.Value)),Zoom==null?null:OfdXml.Element("Zoom",OfdXml.Number(Zoom.Value)));}
    internal static OfdDestination Parse(XElement e)
    {
        OfdNavigation.Check(e,"Dest","Type PageID","Left Right Top Bottom Zoom");foreach(var name in new[]{"Left","Right","Top","Bottom","Zoom"})OfdNavigation.Unique(e,name);
        var type=e.RequireAttribute("Type").Trim();var kind=type.Equals("Fit",StringComparison.OrdinalIgnoreCase)?DestinationKind.Fit:type.Equals("XYZ",StringComparison.OrdinalIgnoreCase)?DestinationKind.XYZ:type.Equals("FitH",StringComparison.OrdinalIgnoreCase)?DestinationKind.FitH:type.Equals("FitV",StringComparison.OrdinalIgnoreCase)?DestinationKind.FitV:type.Equals("FitR",StringComparison.OrdinalIgnoreCase)?DestinationKind.FitR:throw new NotSupportedException("Only Fit, complete XYZ and bounded FitH/FitV/FitR internal destinations are supported.");
        if(kind==DestinationKind.FitR&&e.RequireAttribute("Type").Any(c=>c>0x20&&char.IsWhiteSpace(c)))throw new FormatException("Non-ASCII whitespace in FitR type.");
        double? Value(string name)
        {
            var item=e.Element(OfdXml.Namespace+name);if(item==null)return null;OfdNavigation.Check(item,name,"","",true);
            if(kind==DestinationKind.FitH&&name=="Top"||kind==DestinationKind.FitV&&name=="Left"||kind==DestinationKind.FitR&&name!="Zoom")
            {
                var text=item.Value;var start=0;var end=text.Length;
                while(start<end&&text[start]<=0x20)start++;while(end>start&&text[end-1]<=0x20)end--;
                if(start==end)return 0;
                // Java String.trim/Double.parseDouble do not trim NBSP or other Unicode spaces.
                if(text.Any(c=>c>0x20&&char.IsWhiteSpace(c)))throw new FormatException("Non-ASCII whitespace in destination axis.");
                return OfdXml.ParseNumber(text[start..end]);
            }
            return OfdXml.ParseNumber(item.Value.Trim());
        }
        var result=new OfdDestination(OfdId.Parse(e.RequireAttribute("PageID")),kind,Value("Left"),Value("Top"),Value("Zoom")){Right=Value("Right"),Bottom=Value("Bottom")};result.Validate();return result;
    }
}
public sealed record OfdBookmark(string Name,OfdDestination Destination);
public sealed record NavigationTarget(OfdDestination? Destination=null,string? Bookmark=null)
{
    public void Validate(){if((Destination==null)==(Bookmark==null))throw new InvalidDataException("Goto must have exactly one direct destination or bookmark name.");Destination?.Validate();if(Bookmark!=null)OfdNavigation.Text(Bookmark,256);}
}
public sealed class OfdOutline
{
    public string Title{get;}public NavigationTarget? Target{get;}public bool Expanded{get;}public int? AdvisoryCount{get;}public IReadOnlyList<OfdOutline> Children{get;}
    public OfdOutline(string title,NavigationTarget? target=null,IEnumerable<OfdOutline>? children=null,bool expanded=true,int? advisoryCount=null)
    {OfdNavigation.Text(title,1024);target?.Validate();if(advisoryCount<0)throw new InvalidDataException("Outline Count cannot be negative.");var values=children?.Take(513).ToArray()??[];if(values.Length>512||values.Any(x=>x==null))throw new InvalidDataException("Outline child budget/null entry.");Title=title;Target=target;Expanded=expanded;AdvisoryCount=advisoryCount;Children=Array.AsReadOnly(values);}
}
/// <summary>Immutable bounded document navigation; no external/automatic actions or page link regions.</summary>
public sealed class OfdNavigation
{
    public static OfdNavigation Empty{get;}=new();
    public IReadOnlyList<OfdBookmark> Bookmarks{get;}public IReadOnlyList<OfdOutline> Outlines{get;}
    public bool HasContent=>Bookmarks.Count>0||Outlines.Count>0;
    public OfdNavigation(IEnumerable<OfdBookmark>? bookmarks=null,IEnumerable<OfdOutline>? outlines=null)
    {
        var bs=bookmarks?.Take(257).ToArray()??[];var os=outlines?.Take(513).ToArray()??[];if(bs.Length>256||os.Length>512)throw new InvalidDataException("Navigation bookmark/outline budget exceeded.");
        long characters=0;var names=new HashSet<string>(StringComparer.Ordinal);foreach(var b in bs){if(b==null||b.Destination==null)throw new InvalidDataException("Null bookmark/destination.");Text(b.Name,256);b.Destination.Validate();if(!names.Add(b.Name))throw new InvalidDataException("Duplicate bookmark Name.");characters+=b.Name.Length;}
        var count=0;void Visit(OfdOutline node,int depth){if(node==null||depth>16||++count>512)throw new InvalidDataException("Navigation outline occurrence/depth budget exceeded.");characters+=node.Title.Length;if(node.Target?.Bookmark is{}name){if(!names.Contains(name))throw new InvalidDataException("Outline references an undeclared bookmark.");characters+=name.Length;}foreach(var child in node.Children)Visit(child,depth+1);}
        foreach(var node in os)Visit(node,1);if(characters>65536)throw new InvalidDataException("Navigation text budget exceeds64KiB.");Bookmarks=Array.AsReadOnly(bs);Outlines=Array.AsReadOnly(os);
    }
    public OfdDestination Resolve(NavigationTarget target)=>target.Destination??Bookmarks.Single(b=>b.Name==target.Bookmark).Destination;
    public IEnumerable<OfdDestination> Destinations()
    {foreach(var b in Bookmarks)yield return b.Destination;IEnumerable<OfdDestination> Walk(IEnumerable<OfdOutline> nodes){foreach(var n in nodes){if(n.Target is{}t)yield return Resolve(t);foreach(var d in Walk(n.Children))yield return d;}}foreach(var d in Walk(Outlines))yield return d;}
    public OfdNavigation Map(Func<OfdDestination,OfdDestination> map)
    {OfdOutline Copy(OfdOutline n)=>new(n.Title,n.Target?.Destination is{}d?new(map(d)):n.Target,n.Children.Select(Copy),n.Expanded,n.AdvisoryCount);return new(Bookmarks.Select(b=>b with{Destination=map(b.Destination)}),Outlines.Select(Copy));}
    public IEnumerable<XElement> ToElements()
    {
        XElement Node(OfdOutline n)=>OfdXml.Element("OutlineElem",new XAttribute("Title",n.Title),new XAttribute("Expanded",n.Expanded),n.AdvisoryCount is{}c?new XAttribute("Count",c):null,
            n.Target is{}t?OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),OfdXml.Element("Goto",t.Destination is{}d?d.ToXml():OfdXml.Element("Bookmark",new XAttribute("Name",t.Bookmark!))))):null,n.Children.Select(Node));
        if(Outlines.Count>0)yield return OfdXml.Element("Outlines",Outlines.Select(Node));
        if(Bookmarks.Count>0)yield return OfdXml.Element("Bookmarks",Bookmarks.Select(b=>OfdXml.Element("Bookmark",new XAttribute("Name",b.Name),b.Destination.ToXml())));
    }
    public static OfdNavigation ParseDocument(XDocument xml)
    {
        var root=OfdXml.RequireRoot(xml,"Document");Unique(root,"Bookmarks");Unique(root,"Outlines");var books=new List<OfdBookmark>();var outlines=new List<OfdOutline>();
        if(root.Element(OfdXml.Namespace+"Bookmarks")is{}bs){Check(bs,"Bookmarks","","Bookmark");if(bs.Elements().Take(257).Count()>256)throw new InvalidDataException("Bookmark count exceeds256.");foreach(var b in bs.Elements()){Check(b,"Bookmark","Name","Dest");Unique(b,"Dest");books.Add(new(b.RequireAttribute("Name"),OfdDestination.Parse(b.RequireElement("Dest"))));}}
        var count=0;OfdOutline Node(XElement n,int depth)
        {
            if(depth>16||++count>512)throw new InvalidDataException("Outline occurrence/depth budget exceeded.");Check(n,"OutlineElem","Title Count Expanded","Actions OutlineElem");Unique(n,"Actions");NavigationTarget? target=null;
            if(n.Element(OfdXml.Namespace+"Actions")is{}actions)
            {
                Check(actions,"Actions","","Action");if(actions.Elements().Count()!=1)throw new NotSupportedException("Outline requires exactly one CLICK Goto action.");var action=actions.Elements().Single();Check(action,"Action","Event","Goto");if(!action.RequireAttribute("Event").Equals("CLICK",StringComparison.OrdinalIgnoreCase)||action.Elements().Count()!=1)throw new NotSupportedException("Only user CLICK Goto is supported; no automatic/region actions.");var go=action.RequireElement("Goto");Check(go,"Goto","","Dest Bookmark");if(go.Elements().Count()!=1)throw new InvalidDataException("Goto has ambiguous/missing target.");if(go.Element(OfdXml.Namespace+"Dest")is{}d)target=new(OfdDestination.Parse(d));else{var b=go.RequireElement("Bookmark");Check(b,"Bookmark","Name","");target=new(Bookmark:b.RequireAttribute("Name"));}
            }
            return new(n.RequireAttribute("Title"),target,n.Elements(OfdXml.Namespace+"OutlineElem").Select(c=>Node(c,depth+1)),n.Attribute("Expanded")is{}expanded?XmlConvert.ToBoolean(expanded.Value):true,n.Attribute("Count")is{}value?int.Parse(value.Value,System.Globalization.CultureInfo.InvariantCulture):null);
        }
        if(root.Element(OfdXml.Namespace+"Outlines")is{}os){Check(os,"Outlines","","OutlineElem");foreach(var node in os.Elements())outlines.Add(Node(node,1));}return new(books,outlines);
    }
    public static void ValidateDestination(OfdDestination destination,PageArea area)
    {
        destination.Validate();var box=area.EffectiveBox??Box.A4;box.Validate();if(destination.Kind==DestinationKind.Fit)return;
        if(destination.Kind==DestinationKind.FitR)
        {
            bool ContainsRectangle(Box b)=>(destination.Left??0)>=b.X&&(destination.Top??0)>=b.Y&&(destination.Right??0)<=b.X+b.Width&&(destination.Bottom??0)<=b.Y+b.Height;
            if(!ContainsRectangle(box)||area.ApplicationBox is{}rectangleApplication&&!ContainsRectangle(rectangleApplication))throw new NotSupportedException("FitR rectangle lies outside physical/application viewport; partial clipping is unsupported.");return;
        }
        if(destination.Kind is DestinationKind.FitH or DestinationKind.FitV)
        {
            var horizontal=destination.Kind==DestinationKind.FitH;var coordinate=horizontal?destination.Top??0:destination.Left??0;
            bool AxisContains(Box b)=>horizontal?coordinate>=b.Y&&coordinate<=b.Y+b.Height:coordinate>=b.X&&coordinate<=b.X+b.Width;
            if(!AxisContains(box)||area.ApplicationBox is{}axisApplication&&!AxisContains(axisApplication))throw new NotSupportedException("FitH/FitV axis lies outside the supported page physical/application viewport; no clamping is performed.");return;
        }
        bool Contains(Box b)=>destination.Left>=b.X&&destination.Left<=b.X+b.Width&&destination.Top>=b.Y&&destination.Top<=b.Y+b.Height;
        if(!Contains(box)||area.ApplicationBox is{}application&&!Contains(application))throw new NotSupportedException("XYZ destination lies outside the supported page physical/application viewport; no clamping is performed.");
    }
    internal static void Text(string value,int max){if(string.IsNullOrWhiteSpace(value)||value.Length>max||value.Any(char.IsControl))throw new InvalidDataException("Navigation text is empty/excessive or contains controls.");XmlConvert.VerifyXmlChars(value);}
    internal static void Unique(XElement e,string name){if(e.Elements(OfdXml.Namespace+name).Skip(1).Any())throw new InvalidDataException("Duplicate navigation "+name+".");}
    internal static void Check(XElement e,string name,string attrs,string children,bool text=false)
    {if(e.Name!=OfdXml.Namespace+name||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Split(' ').Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!children.Split(' ').Contains(c.Name.LocalName)))throw new NotSupportedException("Unsupported navigation XML property/child.");if(!text&&e.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new InvalidDataException("Unexpected navigation mixed text.");}
}
