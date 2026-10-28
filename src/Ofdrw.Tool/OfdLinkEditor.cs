using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Set/remove one direct host object's default-Boundary internal CLICK link.
/// Only active changed page parts are rewritten; document identity and all other parts remain byte-exact.</summary>
public sealed class OfdLinkEditor
{
    private readonly OfdReader reader;
    private readonly Dictionary<string,XDocument> changes=new(StringComparer.Ordinal);
    private readonly Dictionary<string,int> changedLinkCounts=new(StringComparer.Ordinal);
    private long work;private int operations;
    public OfdLinkEditor(OfdReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;
        _=new OfdNavigationEditor(reader); // Same canonical single unsigned document/permission and source-byte boundary.
        reader.ValidateAllLinks();
    }
    private void Charge(long bytes)
    {if(operations>=1024||bytes>128*1024*1024-work)throw new InvalidDataException("Link editor operation/input-work limit exceeded.");operations++;work+=bytes;}
    private OfdLinkEditor Apply(int pageNumber,OfdId objectId,NavigationTarget? target)
    {
        objectId.Validate();var path=reader.GetPagePath(pageNumber);
        if(Enumerable.Range(1,reader.GetPageCount()).Count(p=>reader.GetPagePath(p)==path)!=1)throw new NotSupportedException("Editing an aliased active page part requires disambiguation first.");
        if(reader.GetAttachments().Any(a=>a.PartPath==path))throw new NotSupportedException("Link editing cannot rewrite a page part aliased as an attachment payload.");
        var xml=changes.TryGetValue(path,out var current)?new XDocument(current):reader.GetPage(pageNumber).ToXml();
        if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Link editing requires canonical2016 page XML.");
        var page=OfdPage.Parse(xml);if(page.Objects.Count(o=>o.Id==objectId)!=1)throw new InvalidDataException("Link object ID must identify exactly one direct host object.");
        var graphic=xml.Descendants().Single(e=>e.Name.Namespace==OfdXml.Namespace&&e.Name.LocalName is "TextObject"or"PathObject"or"ImageObject"&&(string?)e.Attribute("ID")==objectId.ToString());
        if(target!=null){_=reader.ResolveLinkTarget(target);graphic.Elements(OfdXml.Namespace+"Actions").Remove();graphic.Add(OfdObjectLink.Actions(target));var link=OfdObjectLink.ParseOwner(graphic)!;OfdObjectLink.ValidateViewport(link.Boundary,reader.GetPageArea(pageNumber));}
        else {if(graphic.Element(OfdXml.Namespace+"Actions")==null)throw new KeyNotFoundException("Selected object has no link to remove.");graphic.Element(OfdXml.Namespace+"Actions")!.Remove();}
        var proposed=OfdPage.Parse(xml);var total=Enumerable.Range(1,reader.GetPageCount()).Sum(p=>{var part=reader.GetPagePath(p);return part==path?proposed.Links.Count:changedLinkCounts.TryGetValue(part,out var count)?count:reader.GetPage(p).Links.Count;});
        if(total>4096)throw new InvalidDataException("Link editor output instance count exceeds4096.");
        Charge(OfdXml.Serialize(xml).LongLength);changes[path]=xml;changedLinkCounts[path]=proposed.Links.Count;return this;
    }
    public OfdLinkEditor Set(int pageNumber,OfdId objectId,NavigationTarget target)
    {ArgumentNullException.ThrowIfNull(target);return Apply(pageNumber,objectId,target);}
    public OfdLinkEditor Remove(int pageNumber,OfdId objectId)=>Apply(pageNumber,objectId,null);
    public OfdPackageBuilder Build()
    {
        Charge(reader.Parts.Sum(reader.GetPartLength));var output=new OfdPackageBuilder();long bytes=0;
        foreach(var path in reader.Parts)
        {
            var data=changes.TryGetValue(path,out var changed)?OfdXml.Serialize(changed):reader.ReadPart(path,64*1024*1024-bytes);bytes+=data.LongLength;
            if(bytes>64*1024*1024)throw new InvalidDataException("Link output exceeds64MiB.");output.AddPart(path,data);
        }
        using var stream=new MemoryStream();output.Write(stream);stream.Position=0;using var fresh=OfdReader.Open(stream);fresh.ValidateAllLinks();_=fresh.GetNavigation();_=fresh.GetAttachments();return output;
    }
}
