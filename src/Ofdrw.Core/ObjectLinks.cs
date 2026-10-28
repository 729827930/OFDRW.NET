using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One user CLICK internal Goto on a direct host graphic. Omitted Region means its current-space Boundary.</summary>
public sealed record OfdObjectLink(OfdId ObjectId, Box Boundary, NavigationTarget Target)
{
    public static XElement Actions(NavigationTarget target)
    {
        ArgumentNullException.ThrowIfNull(target); target.Validate();
        return OfdXml.Element("Actions", OfdXml.Element("Action", new XAttribute("Event", "CLICK"),
            OfdXml.Element("Goto", target.Destination is { } d ? d.ToXml() : OfdXml.Element("Bookmark", new XAttribute("Name", target.Bookmark!)))));
    }

    public static NavigationTarget ParseActions(XElement actions)
    {
        OfdNavigation.Check(actions,"Actions","","Action");
        if(actions.Elements().Count()!=1) throw new NotSupportedException("Object links require exactly one CLICK Goto; action sequences are unsupported.");
        var action=actions.Elements().Single(); OfdNavigation.Check(action,"Action","Event","Goto");
        if(action.RequireAttribute("Event")!="CLICK"||action.Elements().Count()!=1) throw new NotSupportedException("Only object CLICK Goto without explicit Region is supported; automatic/external actions are refused.");
        var go=action.RequireElement("Goto"); OfdNavigation.Check(go,"Goto","","Dest Bookmark");
        if(go.Elements().Count()!=1) throw new InvalidDataException("Object Goto must have exactly one target.");
        NavigationTarget target;
        if(go.Element(OfdXml.Namespace+"Dest") is { } destination) target=new(OfdDestination.Parse(destination));
        else {var bookmark=go.RequireElement("Bookmark");OfdNavigation.Check(bookmark,"Bookmark","Name","");target=new(Bookmark:bookmark.RequireAttribute("Name"));}
        target.Validate(); return target;
    }

    public static OfdObjectLink? ParseOwner(XElement graphic)
    {
        var actions=graphic.Elements().Where(e=>e.Name.LocalName=="Actions").ToArray();
        if(actions.Length==0) return null;
        if(actions.Length!=1) throw new InvalidDataException("Duplicate object Actions.");
        if(graphic.Name.Namespace!=OfdXml.Namespace||graphic.Name.LocalName is not("PathObject"or"TextObject"or"ImageObject")) throw new NotSupportedException("Links require a direct host Path/Text/Image object.");
        if(graphic.Element(OfdXml.Namespace+"Clips") is {HasElements:true}) throw new NotSupportedException("Linked objects with explicit drawing Clips require further hit-region semantics.");
        if(graphic.Attribute("Visible") is { } v&&!XmlConvert.ToBoolean(v.Value)) throw new NotSupportedException("Hidden linked objects are unsupported; remove the link explicitly.");
        var boundary=Box.Parse(graphic.RequireAttribute("Boundary")); ValidateBoundary(boundary);
        return new(OfdId.Parse(graphic.RequireAttribute("ID")),boundary,ParseActions(actions[0]));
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
