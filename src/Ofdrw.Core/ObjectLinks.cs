using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One object CLICK internal Goto; omitted Region uses Boundary, explicit Region is an object-local rectangle with identity graphic CTM.</summary>
public sealed record OfdObjectLink(OfdId ObjectId, Box Boundary, NavigationTarget Target, OfdLinkRegion? Region=null)
{
    public Box HitBox=>Region?.ToPageBox(Boundary)??Boundary;
    public static XElement Actions(NavigationTarget target,OfdLinkRegion? region=null)
    {
        ArgumentNullException.ThrowIfNull(target); target.Validate();
        return OfdXml.Element("Actions", OfdXml.Element("Action", new XAttribute("Event", "CLICK"),
            region?.ToXml(), OfdXml.Element("Goto", target.Destination is { } d ? d.ToXml() : OfdXml.Element("Bookmark", new XAttribute("Name", target.Bookmark!)))));
    }

    public static NavigationTarget ParseActions(XElement actions)=>ReadActions(actions).Target;
    private static (NavigationTarget Target,OfdLinkRegion? Region) ReadActions(XElement actions)
    {
        OfdNavigation.Check(actions,"Actions","","Action");
        if(actions.Elements().Count()!=1) throw new NotSupportedException("Object links require exactly one CLICK Goto; action sequences are unsupported.");
        var action=actions.Elements().Single(); OfdNavigation.Check(action,"Action","Event","Region Goto");
        if(action.RequireAttribute("Event")!="CLICK"||action.Elements(OfdXml.Namespace+"Goto").Count()!=1||action.Elements(OfdXml.Namespace+"Region").Count()>1) throw new NotSupportedException("Only one object CLICK Goto is supported; automatic/external actions are refused.");
        var go=action.RequireElement("Goto"); OfdNavigation.Check(go,"Goto","","Dest Bookmark");
        if(go.Elements().Count()!=1) throw new InvalidDataException("Object Goto must have exactly one target.");
        NavigationTarget target;
        if(go.Element(OfdXml.Namespace+"Dest") is { } destination) target=new(OfdDestination.Parse(destination));
        else {var bookmark=go.RequireElement("Bookmark");OfdNavigation.Check(bookmark,"Bookmark","Name","");target=new(Bookmark:bookmark.RequireAttribute("Name"));}
        target.Validate(); return (target,action.Element(OfdXml.Namespace+"Region") is{}region?OfdLinkRegion.Parse(region):null);
    }

    private sealed record ActionParts(NavigationTarget? Target,string? Uri,string? Base);
    private static ActionParts ReadHostAction(XElement action)
    {
        OfdNavigation.Check(action,"Action","Event","Region Goto URI");
        if(action.RequireAttribute("Event")!="CLICK")throw new NotSupportedException("Only CLICK object actions are supported; automatic events are refused.");
        if(action.Elements(OfdXml.Namespace+"Region").Count()>1)throw new InvalidDataException("Duplicate object action Region.");
        var go=action.Elements(OfdXml.Namespace+"Goto").ToArray();var uri=action.Elements(OfdXml.Namespace+"URI").ToArray();
        if(go.Length+uri.Length!=1)throw new NotSupportedException("Object links require exactly one CLICK Goto or URI; automatic/combined/multiple actions are refused.");
        if(go.Length==1)
        {
            OfdNavigation.Check(go[0],"Goto","","Dest Bookmark");
            if(go[0].Elements().Count()!=1)throw new InvalidDataException("Object Goto must have exactly one target.");
            NavigationTarget target;
            if(go[0].Element(OfdXml.Namespace+"Dest") is{}destination)target=new(OfdDestination.Parse(destination));
            else {var bookmark=go[0].RequireElement("Bookmark");OfdNavigation.Check(bookmark,"Bookmark","Name","");target=new(Bookmark:bookmark.RequireAttribute("Name"));}
            target.Validate();return new(target,null,null);
        }
        OfdNavigation.Check(uri[0],"URI","URI Base","");
        var value=uri[0].RequireAttribute("URI");var baseUri=(string?)uri[0].Attribute("Base");
        OfdExternalLink.Validate(value,baseUri);
        return new(null,value,baseUri);
    }

    public static OfdObjectLink? ParseOwner(XElement graphic)
    {
        var(parts,boundary,region)=ParseOwnerParts(graphic);
        if(parts.Uri is not null)throw new NotSupportedException("External URI object links are not internal Goto links; use the external-link reader APIs.");
        var target=parts.Target??throw new NotSupportedException("Unknown action owner.");
        return new(OfdId.Parse(graphic.RequireAttribute("ID")),boundary,target,region);
    }

    /// <summary>Reads a supported external URI owner or returns null for no Actions/Goto owners.
    /// Malformed, combined and unsupported actions still refuse explicitly.</summary>
    public static OfdExternalLink? ParseExternalOwner(XElement graphic)
    {
        var(parts,boundary,region)=ParseOwnerParts(graphic);
        var id=OfdId.Parse(graphic.RequireAttribute("ID"));
        return parts.Uri is null?null:new(id,boundary,parts.Uri,parts.Base,region);
    }

    private static (ActionParts Parts,Box Boundary,OfdLinkRegion? Region) ParseOwnerParts(XElement graphic)
    {
        var actions=graphic.Elements().Where(e=>e.Name.LocalName=="Actions").ToArray();
        if(actions.Length==0)throw new InvalidDataException("Expected an object Actions element.");
        ValidateHost(graphic);
        var boundary=Box.Parse(graphic.RequireAttribute("Boundary")); ValidateBoundary(boundary);
        OfdNavigation.Check(actions[0],"Actions","","Action");
        if(actions[0].Elements().Count()!=1)throw new NotSupportedException("Object links require exactly one CLICK action; action sequences are unsupported.");
        var action=actions[0].Elements().Single();
        var parts=ReadHostAction(action);
        var region=action.Element(OfdXml.Namespace+"Region") is{}regionElement?OfdLinkRegion.Parse(regionElement):null;
        region?.ValidateOwner(boundary,OwnerCtm(graphic));
        return(parts,boundary,region);
    }

    private static void ValidateHost(XElement graphic)
    {
        if(graphic.Name.Namespace!=OfdXml.Namespace||graphic.Name.LocalName is not("PathObject"or"TextObject"or"ImageObject")) throw new NotSupportedException("Links require a direct host Path/Text/Image object.");
        if(graphic.Elements().Where(e=>e.Name.LocalName=="Actions").Count()!=1) throw new InvalidDataException("Duplicate object Actions.");
        var clips=graphic.Elements().Where(e=>e.Name.LocalName=="Clips").Take(2).ToArray();
        if(clips.Length>1||clips.Any(c=>c.HasElements))throw new NotSupportedException("Linked objects with duplicate or nonempty drawing Clips require further hit-region semantics.");
        foreach(var clip in clips){OfdNavigation.Check(clip,"Clips","TransFlag","");if(clip.Attribute("TransFlag")is{}flag)_=XmlConvert.ToBoolean(flag.Value);}
        if(graphic.Attribute("Visible") is { } v&&!XmlConvert.ToBoolean(v.Value)) throw new NotSupportedException("Hidden linked objects are unsupported; remove the link explicitly.");
        _=Box.Parse(graphic.RequireAttribute("Boundary"));
    }

    private static AffineMatrix OwnerCtm(XElement graphic)=>graphic.Attribute("CTM")is{}ctm?AffineMatrix.Parse(ctm.Value):AffineMatrix.Identity;

    private static void ValidateRegionContainers(XElement root,XElement owner)
    {
        if(root.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Explicit Region requires an untransformed page container.");
        for(var parent=owner.Parent;parent!=root;parent=parent!.Parent)
        {
            var allowed=parent!.Name.LocalName switch{"PageBlock"=>"ID","Layer"=>"ID Type DrawParam",_=>""};
            if(parent.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!allowed.Split(' ').Contains(a.Name.LocalName))))throw new NotSupportedException("Explicit Region containers have unsupported coordinates or properties.");
        }
    }

    private static bool IsUnsupportedActionName(string name)=>name is "GotoA"or"Sound"or"Movie"or"PO"or"DO";

    internal static (IReadOnlyList<OfdObjectLink> Internal,IReadOnlyList<OfdExternalLink> External,IReadOnlyList<OfdUnsupportedAction> Unsupported) ParsePageLinks(XDocument xml)
    {
        var root=OfdXml.RequireRoot(xml,"Page");
        var internalLinks=new List<OfdObjectLink>();var externalLinks=new List<OfdExternalLink>();var unsupported=new List<OfdUnsupportedAction>();
        long text=0;var ids=new HashSet<OfdId>();
        foreach(var actions in root.Descendants().Where(e=>e.Name.LocalName=="Actions"))
        {
            if(internalLinks.Count+externalLinks.Count+unsupported.Count>=256) throw new InvalidDataException("Page object-action count exceeds256.");
            var owner=actions.Parent!;
            for(var parent=owner.Parent;parent!=root;parent=parent?.Parent)
                if(parent==null||parent.Name.Namespace!=OfdXml.Namespace||parent.Name.LocalName is not("PageBlock"or"Layer"or"Content")) throw new NotSupportedException("Actions are supported only on direct host graphics; page-open actions and nested action structures are refused.");
            ValidateHost(owner);
            var id=OfdId.Parse(owner.RequireAttribute("ID"));if(!ids.Add(id))throw new InvalidDataException("Duplicate linked object ID/Actions.");
            var boundary=Box.Parse(owner.RequireAttribute("Boundary"));ValidateBoundary(boundary);
            OfdNavigation.Check(actions,"Actions","","Action");
            if(actions.Elements().Count()!=1)throw new NotSupportedException("Object links require exactly one CLICK action; action sequences are unsupported.");
            var action=actions.Elements().Single();
            if(action.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName!="Event")))throw new NotSupportedException("Unsupported Action attributes.");
            if(action.Attribute("Event")is not{}eventAttribute)throw new InvalidDataException("Object Action requires an Event attribute.");
            var eventName=eventAttribute.Value;if(eventName.Length is <1 or >32||eventName.Any(c=>c is <' ' or >'~'))throw new InvalidDataException("Object Action Event length/characters are invalid.");
            if(!eventName.Equals("CLICK",StringComparison.Ordinal)){unsupported.Add(new(id,owner.Name.LocalName,$"Event:{eventName}",eventName));continue;}
            var children=action.Elements().Where(e=>e.Name!=OfdXml.Namespace+"Region").ToArray();
            if(children.Length==0)throw new InvalidDataException("CLICK action requires exactly one action element.");
            if(children.Length>1)throw new NotSupportedException("Object links require exactly one CLICK action; combined/multiple actions are refused.");
            var child=children[0];if(child.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Object action elements must use the OFD namespace.");
            var regionElement=action.Element(OfdXml.Namespace+"Region");
            if(regionElement!=null&&action.Elements(OfdXml.Namespace+"Region").Count()>1)throw new InvalidDataException("Duplicate object action Region.");
            var region=regionElement is null?null:OfdLinkRegion.Parse(regionElement);
            region?.ValidateOwner(boundary,OwnerCtm(owner));
            if(region!=null)ValidateRegionContainers(root,owner);
            switch(child.Name.LocalName)
            {
                case"Goto":
                {
                    var parts=ReadHostAction(action);text+=parts.Target!.Bookmark?.Length??0;internalLinks.Add(new(id,boundary,parts.Target!,region));break;
                }
                case"URI":
                {
                    var parts=ReadHostAction(action);text+=(parts.Uri?.Length??0)+(parts.Base?.Length??0);externalLinks.Add(new(id,boundary,parts.Uri!,parts.Base,region));break;
                }
                default:
                    unsupported.Add(new(id,owner.Name.LocalName,IsUnsupportedActionName(child.Name.LocalName)?child.Name.LocalName:$"Unknown({child.Name.LocalName})",eventName));break;
            }
            if(text>65536) throw new InvalidDataException("Page object-link text exceeds64KiB.");
        }
        return(Array.AsReadOnly(internalLinks.ToArray()),Array.AsReadOnly(externalLinks.ToArray()),Array.AsReadOnly(unsupported.ToArray()));
    }

    public static IReadOnlyList<OfdObjectLink> ParsePage(XDocument xml)=>ParsePageLinks(xml).Internal;
    public static IReadOnlyList<OfdExternalLink> ParseExternalPage(XDocument xml)=>ParsePageLinks(xml).External;
    public static IReadOnlyList<OfdUnsupportedAction> ParseUnsupportedPage(XDocument xml)=>ParsePageLinks(xml).Unsupported;

    public static void ValidateBoundary(Box box)
    {
        box.Validate(); if(box.Width<.01||box.Height<.01||new[]{box.X,box.Y,box.X+box.Width,box.Y+box.Height}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e9)) throw new NotSupportedException("Object-link Boundary is outside supported finite bounds.");
    }
    public static void ValidateViewport(Box box,PageArea area)
    {
        ValidateBoundary(box);
        static bool Contains(Box outer,Box inner)=>inner.X>=outer.X&&inner.Y>=outer.Y&&inner.X+inner.Width<=outer.X+outer.Width&&inner.Y+inner.Height<=outer.Y+outer.Height;
        if(!Contains(area.EffectiveBox??Box.A4,box)||area.ApplicationBox is { } application&&!Contains(application,box)) throw new NotSupportedException("Object-link rectangle is outside the physical/application viewport; partial hit-region clipping is unsupported.");
    }
    public static bool Rectilinear(AffineMatrix matrix)=>matrix.B==0&&matrix.C==0||matrix.A==0&&matrix.D==0;
}
