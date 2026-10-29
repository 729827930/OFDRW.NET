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

    public static OfdObjectLink? ParseOwner(XElement graphic)
    {
        var actions=graphic.Elements().Where(e=>e.Name.LocalName=="Actions").ToArray();
        if(actions.Length==0) return null;
        if(actions.Length!=1) throw new InvalidDataException("Duplicate object Actions.");
        if(graphic.Name.Namespace!=OfdXml.Namespace||graphic.Name.LocalName is not("PathObject"or"TextObject"or"ImageObject")) throw new NotSupportedException("Links require a direct host Path/Text/Image object.");
        var clips=graphic.Elements().Where(e=>e.Name.LocalName=="Clips").Take(2).ToArray();
        if(clips.Length>1||clips.Any(c=>c.HasElements))throw new NotSupportedException("Linked objects with duplicate or nonempty drawing Clips require further hit-region semantics.");
        foreach(var clip in clips){OfdNavigation.Check(clip,"Clips","TransFlag","");if(clip.Attribute("TransFlag")is{}flag)_=XmlConvert.ToBoolean(flag.Value);}
        if(graphic.Attribute("Visible") is { } v&&!XmlConvert.ToBoolean(v.Value)) throw new NotSupportedException("Hidden linked objects are unsupported; remove the link explicitly.");
        var boundary=Box.Parse(graphic.RequireAttribute("Boundary")); ValidateBoundary(boundary);
        var parts=ReadActions(actions[0]);parts.Region?.ValidateOwner(boundary,graphic.Attribute("CTM")is{}ctm?AffineMatrix.Parse(ctm.Value):AffineMatrix.Identity);
        return new(OfdId.Parse(graphic.RequireAttribute("ID")),boundary,parts.Target,parts.Region);
    }

    public static IReadOnlyList<OfdObjectLink> ParsePage(XDocument xml)
    {
        var root=OfdXml.RequireRoot(xml,"Page"); var result=new List<OfdObjectLink>(); long text=0;
        foreach(var actions in root.Descendants().Where(e=>e.Name.LocalName=="Actions"))
        {
            if(result.Count>=256) throw new InvalidDataException("Page object-link count exceeds256.");
            var owner=actions.Parent!;
            for(var parent=owner.Parent;parent!=root;parent=parent?.Parent)
                if(parent==null||parent.Name.Namespace!=OfdXml.Namespace||parent.Name.LocalName is not("PageBlock"or"Layer"or"Content")) throw new NotSupportedException("Actions are supported only on direct host graphics; page-open actions and nested action structures are refused.");
            var link=ParseOwner(owner)??throw new NotSupportedException("Unknown action owner.");
            if(link.Region!=null)
            {
                if(root.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Explicit Region requires an untransformed page container.");
                for(var parent=owner.Parent;parent!=root;parent=parent!.Parent)
                {
                    var allowed=parent!.Name.LocalName switch{"PageBlock"=>"ID","Layer"=>"ID Type DrawParam",_=>""};
                    if(parent.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!allowed.Split(' ').Contains(a.Name.LocalName))))throw new NotSupportedException("Explicit Region containers have unsupported coordinates or properties.");
                }
            }
            text+=link.Target.Bookmark?.Length??0;if(text>65536) throw new InvalidDataException("Page object-link text exceeds64KiB.");
            if(result.Any(l=>l.ObjectId==link.ObjectId)) throw new InvalidDataException("Duplicate linked object ID/Actions.");
            result.Add(link);
        }
        return result.AsReadOnly();
    }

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
