using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

public static partial class OfdArchivePreflight
{
    /// <summary>Bounded reachability of declared XML part references from OFD.xml: Document metadata
    /// pointers, pages/templates, PageRes/Res declarations and their FontFile/MediaFile/ICC payloads,
    /// annotation appearance parts and attachment payloads. Dangling targets are errors, unreachable XML
    /// parts are warnings and duplicate page/template declarations or undeclared template references are
    /// errors. Inline content, resource-ID resolution, payload semantics, schema validation, repair and a
    /// complete self-containment verdict remain out of scope.</summary>
    private static void ReferenceClosure(Context c,Action<ArchiveIssueSeverity,string,string?,string?,string?> issue)
    {
        var reached=new HashSet<string>(StringComparer.Ordinal);
        var queue=new Queue<(string Part,string? Root,int Depth)>();
        var declaredTemplates=new HashSet<OfdId>();
        var declaredPages=new HashSet<OfdId>();
        var invariant=System.Globalization.CultureInfo.InvariantCulture;
        void Missing(string part)=>issue(ArchiveIssueSeverity.Error,"Referenced package part is missing.",part,"missing","existing package part");
        string? Resolve(string directory,string raw,string where)
        {
            try{return c.Resolve(directory,raw);}
            catch(Exception e)when(e is InvalidDataException or IOException or NotSupportedException or ArgumentException)
            {issue(ArchiveIssueSeverity.Error,"Reference location is unsafe or malformed: "+e.Message,where,raw,"bounded relative package location");return null;}
        }
        void Enqueue(string? part,string? root,int depth)
        {
            if(part is null)return;
            if(part.Length>1024)throw new InvalidDataException("Reference closure package location exceeds1024 characters.");
            queue.Enqueue((part,root,depth));
        }
        void Walk(Action action,string part)
        {
            try{action();}
            catch(LimitException){throw;}
            catch(Exception e)when(e is InvalidDataException or IOException or XmlException or NotSupportedException or ArgumentException or FormatException or OverflowException)
            {issue(ArchiveIssueSeverity.Error,"Reference closure declaration failed bounded validation: "+e.Message,part,null,null);}
        }
        c.Xml("OFD.xml","OFD");reached.Add("OFD.xml");
        Enqueue(c.DocumentPath(),"Document",1);
        while(queue.TryDequeue(out var entry))
        {
            var(part,rootName,depth)=entry;
            if(!reached.Add(part))continue;
            c.Reference();
            if(!c.Parts.Contains(part)){Missing(part);continue;}
            if(rootName is null)continue;
            if(depth>c.MaxReferenceDepth)
            {issue(ArchiveIssueSeverity.Error,"Reference closure depth exceeds the configured limit.",part,depth.ToString(invariant),c.MaxReferenceDepth.ToString(invariant));continue;}
            XElement root;
            try{root=c.Xml(part,rootName);}
            catch(LimitException){throw;}
            catch(Exception e)when(e is InvalidDataException or IOException or XmlException or NotSupportedException or ArgumentException or FormatException or OverflowException)
            {issue(ArchiveIssueSeverity.Error,"Referenced XML part failed bounded validation: "+e.Message,part,null,null);continue;}
            switch(root.Name.LocalName)
            {
                case "Document":Walk(()=>WalkDocument(root,part,depth+1),part);break;
                case "Page":Walk(()=>WalkPage(root,part,depth+1),part);break;
                case "Res":Walk(()=>WalkRes(root,part,depth+1),part);break;
                case "Annotations":Walk(()=>WalkAnnotations(root,part,depth+1),part);break;
                case "Attachments":Walk(()=>WalkAttachments(root,part,depth+1),part);break;
                case "PageAnnot":case "Signatures":case "CustomTags":break;
                default:issue(ArchiveIssueSeverity.Error,"Reference closure reached an unexpected XML root.",part,root.Name.LocalName,"Document/Page/Res/Annotations/PageAnnot/Attachments/Signatures/CustomTags");break;
            }
        }
        foreach(var orphan in c.Parts.Where(p=>p.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.Ordinal))
            if(!reached.Contains(orphan))issue(ArchiveIssueSeverity.Warn,"Package XML part is not reachable from the default document reference closure.",orphan,"unreachable","reachable");

        void WalkDocument(XElement document,string part,int depth)
        {
            var directory=PackagePath.Directory(part);
            var common=c.One(document,"CommonData");
            if(common is null)issue(ArchiveIssueSeverity.Error,"Document CommonData declaration is missing.",part,"missing","CommonData");
            else foreach(var child in common.Elements())
            {
                c.Reference();var name=child.Name.LocalName;
                if(name is "PublicRes" or "DocumentRes")Enqueue(Resolve(directory,c.Location(child),part),"Res",depth);
                else if(name=="TemplatePage")
                {
                    var id=OfdId.Parse(child.RequireAttribute("ID"));
                    if(!declaredTemplates.Add(id))throw new InvalidDataException("Duplicate declared template ID.");
                    Enqueue(Resolve(directory,child.RequireAttribute("BaseLoc"),part),"Page",depth);
                }
                else if(name is not("MaxUnitID" or "PageArea" or "DefaultCS"))throw new NotSupportedException("Unknown CommonData reference child: "+name);
            }
            var pages=c.One(document,"Pages");
            if(pages is null)issue(ArchiveIssueSeverity.Error,"Document Pages declaration is missing.",part,"missing","Pages");
            else foreach(var page in pages.Elements())
            {
                c.Reference();if(page.Name!=OfdXml.Namespace+"Page")throw new NotSupportedException("Unknown Pages child.");
                var id=OfdId.Parse(page.RequireAttribute("ID"));
                if(!declaredPages.Add(id))throw new InvalidDataException("Duplicate declared page ID.");
                Enqueue(Resolve(directory,page.RequireAttribute("BaseLoc"),part),"Page",depth);
            }
            foreach(var name in new[]{"Annotations","Attachments","CustomTags"})
            {
                var pointer=c.One(document,name);if(pointer is null)continue;
                Enqueue(Resolve(PackagePath.Directory(part),c.Location(pointer),part),name,depth);
            }
            foreach(var child in document.Elements())
            {
                c.Reference();var name=child.Name.LocalName;
                if(name is not("CommonData" or "Pages" or "Permissions" or "ViewPreferences" or "Outlines" or "Actions" or "Bookmarks" or "Annotations" or "Attachments" or "CustomTags" or "Extensions"))
                    throw new NotSupportedException("Unknown Document reference child: "+name);
                // Extensions is inline metadata in this subset; navigation/actions reference no checked package parts here.
            }
        }
        void WalkPage(XElement page,string part,int depth)
        {
            var directory=PackagePath.Directory(part);
            foreach(var child in page.Elements())
            {
                c.Reference();var name=child.Name.LocalName;
                if(name=="Template")
                {
                    var id=OfdId.Parse(child.RequireAttribute("TemplateID"));
                    if(!declaredTemplates.Contains(id))issue(ArchiveIssueSeverity.Error,"Page/template references an undeclared template ID.",part,id.ToString(),"declared CommonData TemplatePage");
                }
                else if(name=="PageRes")Enqueue(Resolve(directory,c.Location(child),part),"Res",depth);
            }
        }
        void WalkRes(XElement res,string part,int depth)
        {
            var basis=PackagePath.Directory(part);var raw=(string?)res.Attribute("BaseLoc");
            if(raw is not null)
            {
                if(raw.Length>1024)throw new InvalidDataException("Resource BaseLoc length exceeded.");
                var resolved=Resolve(basis,raw,part);if(resolved is null)return;
                basis=raw=="/"?"":raw.Length==0?PackagePath.Directory(part):resolved.TrimEnd('/');
            }
            foreach(var element in res.Descendants())
            {
                if(element.Name.LocalName is not("FontFile" or "MediaFile"))continue;
                c.Reference();
                if(element.HasElements||element.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Resource file reference must be plain XML text.");
                var value=element.Value.Trim();if(value.Length is <1 or >1024)throw new InvalidDataException("Resource file reference length outside1..1024.");
                Enqueue(Resolve(basis,value,part),null,depth);
            }
            foreach(var profile in res.Descendants(OfdXml.Namespace+"ColorSpace").Select(x=>(string?)x.Attribute("Profile")).OfType<string>())
            {
                c.Reference();if(profile.Length>1024)throw new InvalidDataException("ColorSpace Profile length exceeded.");
                Enqueue(Resolve(basis,profile,part),null,depth);
            }
        }
        void WalkAnnotations(XElement index,string part,int depth)
        {
            var directory=PackagePath.Directory(part);
            foreach(var row in index.Elements())
            {
                c.Reference();if(row.Name!=OfdXml.Namespace+"Page")throw new NotSupportedException("Unknown annotation index child.");
                var pageId=OfdId.Parse(row.RequireAttribute("PageID"));
                if(!declaredPages.Contains(pageId))issue(ArchiveIssueSeverity.Error,"Annotation index references an undeclared page ID.",part,pageId.ToString(),"declared document Page");
                var file=c.One(row,"FileLoc");
                if(file is null){issue(ArchiveIssueSeverity.Error,"Annotation index entry lacks FileLoc.",part,"missing","FileLoc");continue;}
                Enqueue(Resolve(directory,c.Location(file),part),"PageAnnot",depth);
            }
        }
        void WalkAttachments(XElement index,string part,int depth)
        {
            var directory=PackagePath.Directory(part);
            foreach(var entry in index.Elements())
            {
                c.Reference();if(entry.Name!=OfdXml.Namespace+"Attachment")throw new NotSupportedException("Unknown attachment index child.");
                var file=c.One(entry,"MediaFile");if(file is null)continue;
                Enqueue(Resolve(directory,c.Location(file),part),null,depth);
            }
        }
    }
}
