using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Set/remove a host or shared template object's bounded internal CLICK link; target-only updates preserve Region.
/// Only active changed page/template parts are rewritten; document identity and all other parts remain byte-exact.</summary>
public sealed class OfdLinkEditor
{
    private readonly OfdReader reader;
    private readonly Dictionary<string,XDocument> changes=new(StringComparer.Ordinal);
    private readonly Dictionary<string,int> changedLinkCounts=new(StringComparer.Ordinal);
    private readonly HashSet<string> canonicalParts=new(StringComparer.Ordinal);
    private long inspectionWork;
    private long work;private int operations;
    public OfdLinkEditor(OfdReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;
        _=new OfdNavigationEditor(reader); // Same canonical single unsigned document/permission and source-byte boundary.
        reader.ValidateAllLinks();for(var page=1;page<=reader.GetPageCount();page++)if(reader.GetPageUnsupportedActions(page).Count!=0)throw new NotSupportedException("Link editing refuses documents with unsupported non-Goto/URI object actions; their execution/navigation semantics cannot be preserved.");
    }
    private void Charge(long bytes)
    {if(operations>=1024||bytes>128*1024*1024-work)throw new InvalidDataException("Link editor operation/input-work limit exceeded.");operations++;work+=bytes;}
    private OfdLinkEditor Apply(int? pageNumber,OfdId? templateId,OfdId objectId,NavigationTarget? target,OfdLinkRegion? region=null,bool defaultBoundary=false)
    {
        objectId.Validate();templateId?.Validate();
        if((pageNumber==null)==(templateId==null))throw new ArgumentException("Specify one page or template selector.");
        var path=templateId is{}id?reader.GetTemplatePath(id):reader.GetPagePath(pageNumber!.Value);
        if(templateId!=null)
        {
            if(reader.GetDocument().Templates.Count(t=>reader.GetTemplatePath(t.Id)==path)!=1||Enumerable.Range(1,reader.GetPageCount()).Any(n=>reader.GetPagePath(n)==path))throw new NotSupportedException("Template editing refuses aliased definitions and active host/template part-role aliases.");
            if(reader.GetTemplate(templateId.Value).Templates.Count>0)throw new NotSupportedException("Editing templates with ineffective nested template references is unsupported.");
            if(!Enumerable.Range(1,reader.GetPageCount()).Any(n=>reader.GetPage(n).Templates.Any(t=>t.Id==templateId)))throw new NotSupportedException("Template link editing requires an instantiated template.");
        }
        else if(Enumerable.Range(1,reader.GetPageCount()).Count(n=>reader.GetPagePath(n)==path)!=1||reader.GetDocument().Templates.Any(t=>reader.GetTemplatePath(t.Id)==path))throw new NotSupportedException("Editing an aliased active page or host/template part-role alias requires disambiguation first.");
        if(reader.GetAttachments().Any(a=>a.PartPath==path))throw new NotSupportedException("Link editing cannot rewrite a page/template part aliased as an attachment payload.");
        if(reader.GetCustomTags().Any(t=>t.PartPath==path||t.SchemaPartPath==path))throw new NotSupportedException("Link editing cannot rewrite a page/template part aliased as custom XML data/schema.");
        if(!canonicalParts.Contains(path)){using var raw=new MemoryStream(reader.ReadPart(path),false);if(OfdXml.Load(raw).Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Link editing requires original canonical2016 page/template XML.");canonicalParts.Add(path);}
        var xml=changes.TryGetValue(path,out var current)?new XDocument(current):(templateId is{}tid?reader.GetTemplate(tid):reader.GetPage(pageNumber!.Value)).ToXml();
        if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Link editing requires canonical2016 page XML.");
        var page=OfdPage.Parse(xml);if(page.Objects.Count(o=>o.Id==objectId)!=1)throw new InvalidDataException("Link object ID must identify exactly one direct host object.");
        var graphic=xml.Descendants().Single(e=>e.Name.Namespace==OfdXml.Namespace&&e.Name.LocalName is "TextObject"or"PathObject"or"ImageObject"&&(string?)e.Attribute("ID")==objectId.ToString());
        if(graphic.Element(OfdXml.Namespace+"Actions") is not null&&OfdObjectLink.ParseExternalOwner(graphic) is not null)throw new NotSupportedException("External URI object links cannot be edited by the internal Goto link editor; use the read-only external-link API.");
        if(target!=null){_=reader.ResolveLinkTarget(target);graphic.Elements(OfdXml.Namespace+"Actions").Remove();graphic.Add(OfdObjectLink.Actions(target,region??(defaultBoundary?null:page.Links.FirstOrDefault(l=>l.ObjectId==objectId)?.Region)));var link=OfdObjectLink.ParseOwner(graphic)!;if(pageNumber is{}n)OfdObjectLink.ValidateViewport(link.HitBox,reader.GetPageArea(n));}
        else {if(graphic.Element(OfdXml.Namespace+"Actions")==null)throw new KeyNotFoundException("Selected object has no link to remove.");graphic.Element(OfdXml.Namespace+"Actions")!.Remove();}
        var proposed=OfdPage.Parse(xml);ValidateProposed(path,proposed.Links);
        Charge(OfdXml.Serialize(xml).LongLength);changes[path]=xml;changedLinkCounts[path]=proposed.Links.Count;return this;
    }
    public OfdLinkEditor Set(int pageNumber,OfdId objectId,NavigationTarget target)
    {ArgumentNullException.ThrowIfNull(target);return Apply(pageNumber,null,objectId,target);}
    public OfdLinkEditor Remove(int pageNumber,OfdId objectId)=>Apply(pageNumber,null,objectId,null);
    public OfdLinkEditor SetRegion(int pageNumber,OfdId objectId,NavigationTarget target,OfdLinkRegion region)
    {ArgumentNullException.ThrowIfNull(target);ArgumentNullException.ThrowIfNull(region);return Apply(pageNumber,null,objectId,target,region);}
    public OfdLinkEditor SetDefaultBoundary(int pageNumber,OfdId objectId,NavigationTarget target)
    {ArgumentNullException.ThrowIfNull(target);return Apply(pageNumber,null,objectId,target,defaultBoundary:true);}
    public OfdLinkEditor SetTemplateRegion(OfdId templateId,OfdId objectId,NavigationTarget target,OfdLinkRegion region)
    {ArgumentNullException.ThrowIfNull(target);ArgumentNullException.ThrowIfNull(region);return Apply(null,templateId,objectId,target,region);}
    public OfdLinkEditor SetTemplateDefaultBoundary(OfdId templateId,OfdId objectId,NavigationTarget target)
    {ArgumentNullException.ThrowIfNull(target);return Apply(null,templateId,objectId,target,defaultBoundary:true);}

    /// <summary>Change one physical template definition; all first-level host instances are validated and affected.</summary>
    public OfdLinkEditor SetTemplate(OfdId templateId,OfdId objectId,NavigationTarget target)
    {ArgumentNullException.ThrowIfNull(target);return Apply(null,templateId,objectId,target);}
    public OfdLinkEditor RemoveTemplate(OfdId templateId,OfdId objectId)=>Apply(null,templateId,objectId,null);
    private void ValidateProposed(string changedPath,IReadOnlyList<OfdObjectLink> proposed)
    {
        var total=0;
        int Count(string path,OfdPage source)=>path==changedPath?proposed.Count:changedLinkCounts.TryGetValue(path,out var count)?count:source.Links.Count;
        void Work(){if(inspectionWork>=1000000)throw new InvalidDataException("Link editor cumulative instance inspection work exceeds1000000.");inspectionWork++;}
        for(var n=1;n<=reader.GetPageCount();n++)
        {
            Work();var host=reader.GetPage(n);var count=Count(reader.GetPagePath(n),host);var area=reader.GetPageArea(n);
            foreach(var reference in host.Templates)
            {
                Work();var path=reader.GetTemplatePath(reference.Id);count+=Count(path,reader.GetTemplate(reference.Id));
                if(count>256)throw new InvalidDataException("Link editor expanded page instance count exceeds256.");
                if(path==changedPath)foreach(var link in proposed){Work();OfdObjectLink.ValidateViewport(link.HitBox,area);}
            }
            total+=count;if(count>256||total>4096)throw new InvalidDataException("Link editor expanded output instance limit exceeded.");
        }
    }
    public OfdPackageBuilder Build()
    {
        Charge(reader.Parts.Sum(reader.GetPartLength));var output=new OfdPackageBuilder();long bytes=0;
        foreach(var path in reader.Parts)
        {
            var data=changes.TryGetValue(path,out var changed)?OfdXml.Serialize(changed):reader.ReadPart(path,64*1024*1024-bytes);bytes+=data.LongLength;
            if(bytes>64*1024*1024)throw new InvalidDataException("Link output exceeds64MiB.");output.AddPart(path,data);
        }
        using var stream=new MemoryStream();output.Write(stream);stream.Position=0;using var fresh=OfdReader.Open(stream);fresh.ValidateAllLinks();_=fresh.GetNavigation();_=fresh.GetAttachments();_=fresh.GetCustomTags();return output;
    }
}
