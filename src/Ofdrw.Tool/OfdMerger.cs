using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Caller-owned reader, one document body and ordered one-based pages (null means all pages).</summary>
public sealed record MergeSource(OfdReader Reader,int DocumentIndex=0,IReadOnlyList<int>? Pages=null);
public sealed record MergeLimits(int MaxSources=128,int MaxPages=1000,int MaxTemplates=1000,int MaxResources=100000,
    int MaxNodes=1000000,int MaxParts=10000,long MaxPartBytes=64*1024*1024,long MaxTotalBytes=128*1024*1024,long MaxBinaryBytes=64*1024*1024,
    int MaxAnnotations=4096,int MaxAnnotationsPerPage=256,int MaxAnnotationCharacters=1024*1024);

/// <summary>Copies a strict page/resource/template subset into a new single-document OFD.
/// All IDs/locations are rebound by reader/document/resource scope. Signed or unported semantic content rejects.
/// No input reader is disposed, source edited, signature preserved as valid or system path extracted.</summary>
public static partial class OfdMerger
{
    // Source-wise limits are insufficient after page repetition/resource aggregation. Validate the
    // completed bounded package before returning it, including shared font/glyph/image decoder quotas.
    internal static void ValidateAnnotationOutput(OfdPackageBuilder package)
    {using var bytes=new MemoryStream();package.Write(bytes);bytes.Position=0;using var reader=OfdReader.Open(bytes);_=reader.GetAnnotationAppearances();_=reader.GetAttachments();_=reader.GetNavigation();reader.ValidateAllLinks();}
    internal static void ValidateCompositeOutput(OfdPackageBuilder package)
    {using var bytes=new MemoryStream();package.Write(bytes);bytes.Position=0;using var reader=OfdReader.Open(bytes);reader.ValidateAllComposites();}
    internal static void ValidateStructureOutput(OfdPackageBuilder package)
    {using var bytes=new MemoryStream();package.Write(bytes);bytes.Position=0;using var reader=OfdReader.Open(bytes);for(var p=1;p<=reader.GetPageCount();p++)_=reader.GetDrawingSequence(p);}
    internal static void ValidateAnnotationBase(OfdReader reader,MergeLimits limits)=>new Merge(limits).ValidateAnnotationBase(reader);
    internal static OfdPackageBuilder BuildEdited(IEnumerable<MergeSource> sources,IReadOnlyList<Box?> crops,DocumentInfo metadata,MergeLimits limits,IReadOnlyList<MergeSource>? attachmentDocuments=null,bool preserveNavigation=true)
        =>new Merge(limits).Build(sources,null,crops,metadata,attachmentDocuments,preserveNavigation);
    internal static OfdPackageBuilder BuildForComposition(IEnumerable<MergeSource> sources,MergeLimits limits,IReadOnlyList<MergeSource>? attachmentDocuments)
        =>new Merge(limits).Build(sources,null,attachmentDocuments:attachmentDocuments,preserveNavigation:false,preserveLinks:false,internalCompositionMetadata:true);
    /// <summary>Use one explicit output metadata snapshot and derive a new content identity.
    /// Other source metadata is not combined. Caller owns source readers and asset rights.</summary>
    public static OfdPackageBuilder BuildWithMetadata(IEnumerable<MergeSource> sources,DocumentInfo metadata,MergeLimits? limits=null)
    {ArgumentNullException.ThrowIfNull(metadata);DocumentMetadata.ValidateForEdit(metadata);return new Merge(limits??new()).Build(sources,null,editedMetadata:metadata);}
    public static OfdPackageBuilder Build(IEnumerable<MergeSource> sources,DocumentInfo? info=null,MergeLimits? limits=null)
        =>new Merge(limits??new()).Build(sources,info);
    public static void Write(IEnumerable<MergeSource> sources,string path,DocumentInfo? info=null,MergeLimits? limits=null)
        =>Build(sources,info,limits).Write(path);
    public static void Write(IEnumerable<MergeSource> sources,Stream target,DocumentInfo? info=null,MergeLimits? limits=null,bool leaveOpen=true)
        =>Build(sources,info,limits).Write(target,leaveOpen);

    private static OfdViewPreferences? MergeViewPreferences(IEnumerable<OfdViewPreferences?> values)
    {
        var all=values.ToArray();var first=all.FirstOrDefault();
        if(all.Any(v=>first==null?v!=null:!first.HasSameEffectiveValues(v)))throw new NotSupportedException("Merging/editing documents with different effective VPreferences requires explicit source alignment; initial-view hints cannot be silently discarded.");return first;
    }

    private sealed class Context(OfdReader reader,int index)
    {
        internal readonly OfdReader Reader=reader;
        internal readonly int Index=index;
        internal OfdDocument Document=reader.GetDocument(index);
        internal readonly Dictionary<OfdId,OfdId> Templates=[];
        internal IReadOnlyDictionary<OfdId,AnnotationAppearancePage> Annotations=new Dictionary<OfdId,AnnotationAppearancePage>();
        internal bool AttachmentsCopied;
    }
    private sealed record Scope(string Path,IReadOnlyDictionary<OfdId,OfdId> Map);
    private sealed class Merge(MergeLimits limits,bool namespaceAttachments=false,bool namespaceBookmarks=false)
    {
        private readonly OfdPackageBuilder output=new();
        private readonly Dictionary<(OfdReader,int),Context> contexts=[];
        private readonly HashSet<OfdReader> roots=[];
        private readonly HashSet<(OfdReader,string)> checkedResources=[];
        private readonly Dictionary<(OfdReader,ResourceCatalog,OfdId?),Scope> scopes=[];
        private readonly Dictionary<(OfdReader,string),string> binaries=[];
        private readonly Dictionary<string,string> hashes=new(StringComparer.Ordinal);
        private readonly List<PageReference> pages=[];
        private readonly List<TemplateDefinition> templates=[];
        private readonly List<XElement> annotationIndex=[];
        private readonly NavigationCollector navigation=new(namespaceBookmarks);
        internal IReadOnlyList<MergedBookmarkIdentity> BookmarkIdentities=>navigation.BookmarkIdentities;
        private ObjectLinkCollector links=null!;
        private readonly List<(string Path,XDocument Page,long Reservation)> linkedPages=[];
        private long deferredBytes;private int deferredParts,linkInstances;private bool copyLinks=true;
        private readonly List<OfdAttachment> attachments=[];
        internal readonly List<MergedAttachmentIdentity> AttachmentIdentities=[];
        private readonly HashSet<string> attachmentIds=new(StringComparer.Ordinal),attachmentPaths=new(StringComparer.Ordinal);
        private long attachmentBytes,attachmentMetadata,attachmentInputBytes;
        private bool hasComposites,hasPageBlocks;
        private int annotationCount;
        private long annotationCharacters;
        private long annotationTextCharacters;
        private uint id;
        private int nodes,resourceCount,parts,scopeCount;
        private long bytes,binaryBytes,outputXmlNodes;
        private readonly IncrementalHash fingerprint=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private OfdId Next()=>new(checked(++id));
        private void Add(string path,byte[] data)
        {
            if(++parts>limits.MaxParts-deferredParts||data.LongLength>limits.MaxPartBytes||data.LongLength>limits.MaxTotalBytes-bytes-deferredBytes)throw new InvalidDataException("Merge part/byte limit exceeded.");
            bytes+=data.LongLength;var name=Encoding.UTF8.GetBytes(path);Span<byte> lengths=stackalloc byte[12];BinaryPrimitives.WriteInt32BigEndian(lengths,name.Length);BinaryPrimitives.WriteInt64BigEndian(lengths[4..],data.LongLength);
            fingerprint.AppendData(lengths);fingerprint.AppendData(name);fingerprint.AppendData(data);output.AddPart(path,data);
        }
        private void Defer(string path,XDocument page)
        {
            var reservation=OfdXml.Serialize(page).LongLength;
            if(parts+deferredParts>=limits.MaxParts||reservation>limits.MaxPartBytes||reservation>limits.MaxTotalBytes-bytes-deferredBytes)throw new InvalidDataException("Deferred merge link-page part/byte budget exceeded before retention.");
            deferredParts++;deferredBytes+=reservation;linkedPages.Add((path,page,reservation));
        }
        private void AddXml(string path,XDocument xml)
        {
            outputXmlNodes+=XmlSnapshot.Measure(xml,1000000,16*1024*1024).Nodes;
            if(outputXmlNodes>limits.MaxNodes)throw new InvalidDataException("Merge all-node output XML budget exceeded before cloning.");
            // Pinned Java page-block dispatch uses the literal ofd prefix. Keep the
            // exact validated namespace URI and emit one canonical prefix for interoperability.
            var root=new XElement(xml.Root!);root.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration).Remove();
            Add(path,OfdXml.Serialize(OfdXml.Document(root)));
        }
        private Context ContextFor(OfdReader reader,int index)
        {
            var key=(reader,index);if(contexts.TryGetValue(key,out var result))return result;
            if(contexts.Count>=limits.MaxSources)throw new InvalidDataException("Merge distinct document limit exceeded.");
            PreflightRoot(reader);result=new(reader,index);reader.RequireUnrestrictedPermissions(index,"OFD merge/edit");PreflightDocument(result,true,true,true);_=reader.GetNavigation(index);result.Annotations=reader.GetAnnotationAppearances(index).ToDictionary(p=>p.PageId);contexts.Add(key,result);return result;
        }
        internal OfdPackageBuilder Build(IEnumerable<MergeSource> sources,DocumentInfo? info,IReadOnlyList<Box?>? crops=null,DocumentInfo? editedMetadata=null,IReadOnlyList<MergeSource>? attachmentDocuments=null,bool preserveNavigation=true,bool preserveLinks=true,bool internalCompositionMetadata=false)
        {
            links=new(navigation);copyLinks=preserveLinks;
            try
            {
                ArgumentNullException.ThrowIfNull(sources);
                if(limits.MaxSources<=0||limits.MaxPages<=0||limits.MaxTemplates<=0||limits.MaxResources<=0||limits.MaxNodes<=0||limits.MaxParts<=0||limits.MaxPartBytes<=0||limits.MaxTotalBytes<=0||limits.MaxBinaryBytes<=0||limits.MaxAnnotations is <1 or >4096||limits.MaxAnnotationsPerPage is <1 or >256||limits.MaxAnnotationCharacters is <1 or >1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
                if(attachmentDocuments!=null)
                {if(attachmentDocuments.Count>limits.MaxSources)throw new InvalidDataException("Editor attachment document limit exceeded.");foreach(var source in attachmentDocuments)CopyAttachments(ContextFor(source.Reader,source.DocumentIndex));}
                var count=0;
                foreach(var source in sources)
                {
                    if(++count>limits.MaxSources)throw new InvalidDataException("Merge source count limit exceeded.");
                    ArgumentNullException.ThrowIfNull(source);ArgumentNullException.ThrowIfNull(source.Reader);
                    var context=ContextFor(source.Reader,source.DocumentIndex);
                    var numbers=source.Pages??Enumerable.Range(1,context.Document.Pages.Count).ToArray();
                    var sourceInfo=source.Reader.Root.Documents[source.DocumentIndex].Info;
                    if(numbers.Count>0&&info==null&&editedMetadata==null&&!internalCompositionMetadata&&DocumentMetadata.HasExtended(sourceInfo))
                        throw new NotSupportedException("Merging extended document metadata requires an explicit output DocumentInfo or BuildWithMetadata policy.");
                    if(numbers.Count>0)CopyAttachments(context,count-1);
                    foreach(var number in numbers)
                    {
                        if(pages.Count>=limits.MaxPages)throw new InvalidDataException("Merge page count limit exceeded.");
                        var model=context.Reader.GetPage(number,context.Index);foreach(var scene in context.Reader.GetRenderableSequence(number,context.Index))foreach(var graphic in scene.Layer.Objects)if(graphic.Style.FillColor is{IsBasic:false})_=scene.ResolvePaintStyle(graphic);var allSourceLinks=context.Reader.GetPageLinks(number,context.Index);
                        if(allSourceLinks.Count>4096-linkInstances)throw new InvalidDataException("Merge expanded link instance budget exceeds4096.");linkInstances+=allSourceLinks.Count;
                        var sourceLinks=allSourceLinks.Where(l=>!l.IsTemplate).ToArray();var area=context.Reader.GetPageArea(number,context.Index);_=context.Reader.GetPageBox(number,context.Index);
                        var path=$"Doc_0/Pages/Page_{pages.Count}/Content.xml";var page=CopyPage(context,model,context.Reader.GetPagePath(number,context.Index),context.Reader.GetPageResources(number,context.Index),area,false);
                        if(crops!=null)
                        {
                            if(pages.Count>=crops.Count)throw new InvalidDataException("Editor crop/page plan lengths differ.");
                            if(crops[pages.Count]is{}crop)OfdEditor.ApplyCrop(page,crop);
                        }
                        foreach(var link in allSourceLinks)OfdObjectLink.ValidateViewport(link.Boundary,NavigationCollector.Area(page.Root!.RequireElement("Area")));
                        var pageId=Next();pages.Add(new(pageId,path[6..]));
                        if(sourceLinks.Length>0)
                        {
                            var owners=page.Root!.Descendants().Where(e=>e.Element(OfdXml.Namespace+"Actions")!=null).ToArray();
                            if(owners.Length!=sourceLinks.Length)throw new InvalidDataException("Copied link/object order differs.");
                            if(preserveLinks){for(var i=0;i<owners.Length;i++)links.Add(owners[i],context.Reader,context.Index,sourceLinks[i].Destination,NavigationCollector.Area(page.Root.RequireElement("Area")));Defer(path,page);}
                            else{foreach(var owner in owners)owner.Element(OfdXml.Namespace+"Actions")!.Remove();AddXml(path,page);}
                        }
                        else AddXml(path,page);
                        navigation.Target(context.Reader,context.Index,context.Document.Pages[number-1].Id,pageId,NavigationCollector.Area(page.Root!.RequireElement("Area")),AffineMatrix.Identity);
                        CopyAnnotations(context,context.Document.Pages[number-1].Id,pageId,pages.Count-1);
                    }
                }
                if(pages.Count==0)throw new InvalidDataException("Merge requires at least one selected page.");
                if(crops!=null&&crops.Count!=pages.Count)throw new InvalidDataException("Editor crop/page plan lengths differ.");
                string? annotations=null;
                if(annotationIndex.Count>0)
                {if(pages.Count>1000)throw new InvalidDataException("Annotated output exceeds the supported1000-page definition graph limit.");annotations="Annots/Annotations.xml";if(nodes>limits.MaxNodes-2)throw new InvalidDataException("Merge annotation index/XML budget exceeded.");nodes+=2;AddXml("Doc_0/"+annotations,OfdXml.Document(OfdXml.Element("Annotations",annotationIndex)));}
                string? attachmentIndex=null;if(attachments.Count>0){attachmentIndex="Attachments/Attachments.xml";var xml=AttachmentList.ToXml(attachments);if(xml.Descendants().Count()>limits.MaxNodes-nodes)throw new InvalidDataException("Merge attachment XML node limit exceeded.");nodes+=xml.Descendants().Count();AddXml("Doc_0/"+attachmentIndex,xml);}
                links.Finish();if(links.AdditionalXmlNodes>limits.MaxNodes-nodes)throw new InvalidDataException("Rebound link XML node budget exceeded.");nodes+=links.AdditionalXmlNodes;
                foreach(var pending in linkedPages){deferredParts--;deferredBytes-=pending.Reservation;AddXml(pending.Path,pending.Page);}
                var nav=navigation.Build(preserveNavigation);
                var navNodes=nav.ToElements().Sum(e=>e.DescendantsAndSelf().Count());if(navNodes>limits.MaxNodes-nodes)throw new InvalidDataException("Merge navigation XML node budget exceeded.");nodes+=navNodes;
                AddXml("Doc_0/Document.xml",new OfdDocument(id,Box.A4,pages,publicResources:scopes.Values.Select(s=>s.Path),templates:templates,annotations:annotations,attachments:attachmentIndex,navigation:nav){Permissions=contexts.Values.Select(c=>c.Document.Permissions).FirstOrDefault(p=>p!=null),ViewPreferences=MergeViewPreferences(contexts.Values.Select(c=>c.Document.ViewPreferences))}.ToXml());
                if(editedMetadata!=null)
                {
                    // Domain-separated metadata contributes to the new content identity.
                    var metadata=OfdXml.Serialize(new OfdRoot([new(editedMetadata with{DocId="edited-metadata"},"Doc_0/Document.xml")]).ToXml());
                    fingerprint.AppendData("OFDRW.NET edited metadata v1"u8);Span<byte> length=stackalloc byte[4];BinaryPrimitives.WriteInt32BigEndian(length,metadata.Length);fingerprint.AppendData(length);fingerprint.AppendData(metadata);
                }
                var digest=fingerprint.GetHashAndReset();digest[6]=(byte)((digest[6]&15)|128);digest[8]=(byte)((digest[8]&63)|128);
                var newId=Convert.ToHexString(digest.AsSpan(0,16)).ToLowerInvariant();
                var docInfo=info??(editedMetadata is{}edited?edited with{DocId=newId}:new DocumentInfo(newId,Title:"Merged OFD",Creator:"OFDRW.NET"));
                AddXml("OFD.xml",new OfdRoot([new(docInfo,"Doc_0/Document.xml")]).ToXml());if(annotationIndex.Count>0||attachments.Count>0||nav.HasContent||links.HasContent)ValidateAnnotationOutput(output);if(hasComposites)ValidateCompositeOutput(output);if(hasPageBlocks)ValidateStructureOutput(output);return output;
            }
            finally{fingerprint.Dispose();}
        }
        private void Check(XElement e,string attrs,string children)
        {
            if(++nodes>limits.MaxNodes)throw new InvalidDataException("Merge XML node limit exceeded.");
            var attributes=attrs.Split(' ',StringSplitOptions.RemoveEmptyEntries);var names=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if(e.Name.Namespace!=OfdXml.Namespace||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attributes.Contains(a.Name.LocalName,StringComparer.Ordinal)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!names.Contains(c.Name.LocalName,StringComparer.Ordinal)))
                throw new NotSupportedException($"Merge does not support unported XML content on {e.Name}.");
        }
        private static void Unique(XElement e,params string[] children)
        {
            foreach(var name in children)if(e.Elements(OfdXml.Namespace+name).Skip(1).Any())throw new InvalidDataException($"Ambiguous duplicate {name} in merge source.");
        }
        private void PreflightRoot(OfdReader reader)
        {
            reader.RequireNoEntryManifestForEditing();
            if(!roots.Add(reader))return;var root=reader.ReadXmlPart("OFD.xml").Root!;
            if(root.Elements(OfdXml.Namespace+"DocBody").Any(b=>b.Element(OfdXml.Namespace+"Signatures")!=null))throw new NotSupportedException("Merging edits signed bytes; signed OFD inputs are refused, not retained as valid signatures.");
            Check(root,"Version DocType","DocBody");if(reader.Root.DocType!="OFD"||reader.Root.Version is not("1.0"or"1.1"or"1.2"))throw new NotSupportedException("Unsupported OFD version/type for merge.");
            foreach(var body in root.Elements())
            {
                Check(body,"","DocInfo DocRoot");Unique(body,"DocInfo","DocRoot");
                Check(body.RequireElement("DocInfo"),"","DocID Title Author Creator CreatorVersion CreationDate ModDate Subject Abstract Keywords CustomDatas DocUsage");
                foreach(var entry in body.RequireElement("DocInfo").Elements())
                {
                    if(entry.Name.LocalName=="Keywords"){Check(entry,"","Keyword");foreach(var keyword in entry.Elements())Check(keyword,"","");}
                    else if(entry.Name.LocalName=="CustomDatas"){Check(entry,"","CustomData");foreach(var custom in entry.Elements())Check(custom,"Name","");}
                    else Check(entry,"","");
                }
                Unique(body.RequireElement("DocInfo"),"DocID","Title","Author","Creator","CreatorVersion","CreationDate","ModDate","Subject","Abstract","Keywords","CustomDatas","DocUsage");Check(body.RequireElement("DocRoot"),"","");
            }
        }
        internal void ValidateAnnotationBase(OfdReader reader)
        {
            try
            {
                PreflightRoot(reader);var c=new Context(reader,0);PreflightDocument(c,true,true,true);
                if(c.Document.Pages.Count>limits.MaxPages||c.Document.Templates.Count>limits.MaxTemplates)throw new InvalidDataException("Annotation base page/template limit exceeded.");
                foreach(var t in c.Document.Templates){if(reader.GetTemplate(t.Id).Links.Count>0)throw new NotSupportedException("Leaf annotation editing of template links is not enabled.");Template(c,t.Id);}
                for(var i=1;i<=c.Document.Pages.Count;i++){if(reader.GetPage(i).Links.Count>0)throw new NotSupportedException("Leaf annotation editing of object links is not enabled; use the link/page editors.");_=CopyPage(c,reader.GetPage(i),reader.GetPagePath(i),reader.GetPageResources(i),reader.GetPageArea(i),false);}
            }
            finally{fingerprint.Dispose();}
        }
        private void PreflightDocument(Context c,bool allowAnnotations=false,bool allowAttachments=false,bool allowNavigation=false)
        {
            c.Reader.RequireUnrestrictedPermissions(c.Index,"OFD merge/edit/annotation");
            var root=c.Reader.ReadXmlPart(c.Reader.GetDocumentPath(c.Index)).Root!;Check(root,"","CommonData Permissions VPreferences Pages"+(allowAnnotations?" Annotations":"")+(allowAttachments?" Attachments":"")+(allowNavigation?" Outlines Bookmarks":""));Unique(root,"CommonData","Permissions","VPreferences","Pages","Annotations","Attachments","Outlines","Bookmarks");
            if(root.Element(OfdXml.Namespace+"Annotations")is{}annotation)Check(annotation,"","");
            if(root.Element(OfdXml.Namespace+"Attachments")is{}attachment)Check(attachment,"","");
            var common=root.RequireElement("CommonData");Check(common,"","MaxUnitID PageArea PublicRes DocumentRes TemplatePage DefaultCS");Unique(common,"MaxUnitID","PageArea","DefaultCS");
            foreach(var e in common.Elements())
            {
                if(e.Name.LocalName=="PageArea")Area(e);else Check(e,e.Name.LocalName=="TemplatePage"?"ID Name BaseLoc ZOrder":"","");
            }
            var pageRoot=root.RequireElement("Pages");Check(pageRoot,"","Page");foreach(var page in pageRoot.Elements())Check(page,"ID BaseLoc","");
            foreach(var path in c.Reader.GetResourcePaths(c.Index))PreflightResource(c.Reader,path);
        }
        private void CopyAttachments(Context c,int sourceIndex=-1)
        {
            if(c.AttachmentsCopied)return;c.AttachmentsCopied=true;navigation.Register(c.Reader,c.Index,sourceIndex);
            var attachmentIndex=0;
            foreach(var entry in c.Reader.GetAttachments(c.Index))
            {
                if(attachments.Count>=128)throw new InvalidDataException("Merged attachment count exceeds128.");
                var metadata=entry.Metadata;
                if(namespaceAttachments)
                {
                    // Every ID is scoped, including initially unique IDs. This prevents a later
                    // original ID from colliding with an earlier generated one, without lookahead.
                    var outputId=FormattableString.Invariant($"attachment-{sourceIndex+1}-{++attachmentIndex}");
                    metadata=metadata with{Id=outputId};
                    AttachmentIdentities.Add(new(sourceIndex,c.Index,entry.Metadata.Id,outputId));
                }
                if(!attachmentIds.Add(metadata.Id))throw new NotSupportedException("Cross-document attachment ID collision; explicitly use BuildWithAttachmentNamespaces or change source attachment IDs before merging. ID: "+metadata.Id);
                if(entry.PartPath is{}path)
                {
                    if(!binaries.ContainsKey((c.Reader,path))){if(entry.ByteLength!.Value>128*1024*1024-attachmentInputBytes)throw new InvalidDataException("Merge cumulative attachment input-work exceeds128MiB.");attachmentInputBytes+=entry.ByteLength.Value;}
                    var name="Doc_0/Res/"+CopyBinary(c.Reader,path);
                    if(attachmentPaths.Add(name)){attachmentBytes+=entry.ByteLength!.Value;if(attachmentBytes>32*1024*1024)throw new InvalidDataException("Merged attachment payload total exceeds32MiB.");}
                    metadata=metadata with{FileLocation="/"+name};
                }
                attachmentMetadata+=metadata.ToXml().ToString(SaveOptions.DisableFormatting).Length;
                if(attachmentMetadata>256*1024)throw new InvalidDataException("Merged attachment metadata exceeds256KiB.");attachments.Add(metadata);
            }
        }
        private void CopyAnnotations(Context c,OfdId oldPage,OfdId newPage,int pageOrdinal)
        {
            if(!c.Annotations.TryGetValue(oldPage,out var input)||input.Annotations.Count==0)return;
            if(input.Annotations.Count>limits.MaxAnnotationsPerPage||input.Annotations.Count>limits.MaxAnnotations-annotationCount)throw new InvalidDataException("Merge annotation instance budget exceeded.");
            var chars=input.Annotations.Sum(a=>(long)a.Metadata.Creator.Length+(a.Metadata.Remark?.Length??0));
            if(chars>limits.MaxAnnotationCharacters-annotationCharacters)throw new InvalidDataException("Merge annotation metadata budget exceeded.");
            var text=input.Annotations.Sum(a=>(long)a.TextCharacterCount);if(text>128*1024-annotationTextCharacters)throw new InvalidDataException("Merge annotation text character budget exceeded.");annotationTextCharacters+=text;
            // Annotation appearance resources use document scope, independently of page overrides/layers.
            var catalog=c.Reader.GetResources(c.Index);var scope=CopyScope(c,catalog);var root=OfdXml.Element("PageAnnot");
            foreach(var annotation in input.Annotations)
            {
                var xml=annotation.ToXml();var count=CompositeGraphicUnit.Measure(xml).Nodes;if(count>limits.MaxNodes-nodes)throw new InvalidDataException("Merge annotation XML node budget exceeded.");nodes+=count;
                Rebind(xml,catalog,scope,c.Document.DefaultColorSpace,true);root.Add(xml);
            }
            if(nodes>limits.MaxNodes-3)throw new InvalidDataException("Merge annotation container/index budget exceeded.");nodes+=3;annotationCount+=input.Annotations.Count;annotationCharacters+=chars;
            var path=$"Doc_0/Annots/Page_{pageOrdinal}/Annotations.xml";AddXml(path,OfdXml.Document(root));
            annotationIndex.Add(OfdXml.Element("Page",new XAttribute("PageID",newPage),OfdXml.Element("FileLoc","/"+path)));
        }
        private void Area(XElement e)
        {
            Check(e,"","PhysicalBox ApplicationBox ContentBox BleedBox");Unique(e,"PhysicalBox","ApplicationBox","ContentBox","BleedBox");foreach(var child in e.Elements())Check(child,"","");
        }
        private void PreflightResource(OfdReader reader,string path)
        {
            if(!checkedResources.Add((reader,path)))return;var root=reader.ReadXmlPart(path).Root!;if(root.Name!=OfdXml.Namespace+"Res")throw new InvalidDataException("Expected merge resource root.");Check(root,"BaseLoc","Fonts MultiMedias DrawParams ColorSpaces CompositeGraphicUnits");
            foreach(var group in root.Elements())
            {
                Check(group,"",group.Name.LocalName switch{"Fonts"=>"Font","MultiMedias"=>"MultiMedia","DrawParams"=>"DrawParam","ColorSpaces"=>"ColorSpace","CompositeGraphicUnits"=>"CompositeGraphicUnit",_=>throw new NotSupportedException("Unsupported merge resource collection.")});
                foreach(var resource in group.Elements())Resource(resource);
            }
        }
        private void Color(XElement e)
        {
            if(e.HasElements){if(e.Name.LocalName!="FillColor"||e.Parent?.Name!=OfdXml.Namespace+"PathObject"&&e.Parent?.Name!=OfdXml.Namespace+"DrawParam")throw new NotSupportedException("Merge paint requires supported Path or DrawParam fill.");if(e.Parent?.Name==OfdXml.Namespace+"PathObject"&&e.Element(OfdXml.Namespace+"Pattern")!=null)_=TilingPattern.ParseColor(e);else if(e.Element(OfdXml.Namespace+"RadialShd")!=null)_=RadialShading.ParseColor(e);else _=AxialShading.ParseColor(e);}
            else Check(e,"Value Index ColorSpace Alpha","");
        }
        private void Resource(XElement e)
        {
            switch(e.Name.LocalName)
            {
                case"Font":Check(e,"ID FontName FamilyName Charset Italic Bold Serif FixedWidth","FontFile");Unique(e,"FontFile");foreach(var f in e.Elements())Check(f,"","");break;
                case"MultiMedia":Check(e,"ID Type Format","MediaFile");Unique(e,"MediaFile");if(!string.Equals((string?)e.Attribute("Type"),"Image",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Merge multimedia supports image resources only.");foreach(var f in e.Elements())Check(f,"","");break;
                case"DrawParam":Check(e,"ID Relative LineWidth Cap Join DashOffset DashPattern MiterLimit","FillColor StrokeColor");Unique(e,"FillColor","StrokeColor");foreach(var color in e.Elements())Color(color);break;
                case"ColorSpace":Check(e,"ID Type BitsPerComponent Profile","Palette");Unique(e,"Palette");foreach(var palette in e.Elements()){Check(palette,"","CV");foreach(var cv in palette.Elements())Check(cv,"","");}_=ColorSpaceDefinition.Parse(e);break;
                case"CompositeGraphicUnit":
                    var cost=CompositeGraphicUnit.Measure(e);if(cost.Nodes>limits.MaxNodes-nodes)throw new InvalidDataException("Merge vector XML work budget exceeded.");nodes+=cost.Nodes;_=CompositeGraphicUnit.Parse(e);hasComposites=true;break;
                default:throw new NotSupportedException("Unsupported merge resource kind.");
            }
        }
        private static ResourceKind ReferenceKind(XElement owner,string attr)=>attr switch{"Font"=>ResourceKind.Font,"ResourceID"=>owner.Name==OfdXml.Namespace+"CompositeObject"?ResourceKind.CompositeGraphicUnit:ResourceKind.MultiMedia,"ImageMask"or"Substitution"=>ResourceKind.MultiMedia,"DrawParam"or"Relative"=>ResourceKind.DrawParam,"ColorSpace"=>ResourceKind.ColorSpace,_=>throw new InvalidDataException("Unknown merge reference.")};
        private OfdId Reference(ResourceCatalog catalog,Scope scope,XElement owner,string name,string value)
        {
            var old=OfdId.Parse(value);if(catalog.Get(old).Descriptor.Kind!=ReferenceKind(owner,name))throw new InvalidDataException($"Merge {name} has the wrong resource kind.");return scope.Map.TryGetValue(old,out var mapped)?mapped:throw new InvalidDataException("Missing merge resource mapping.");
        }
        private void Rebind(XElement xml,ResourceCatalog catalog,Scope scope,OfdId? defaultCs,bool objects)
        {
            foreach(var e in xml.DescendantsAndSelf())
            {
                if(objects&&e.Attribute("ID")is{}own)own.Value=Next().ToString();
                if(!e.HasElements&&(e.Name.LocalName is "FillColor"or"StrokeColor"||e.Name==OfdXml.Namespace+"Color"&&e.Parent?.Name==OfdXml.Namespace+"Segment")&&e.Attribute("ColorSpace")==null&&defaultCs is{}cs)e.SetAttributeValue("ColorSpace",cs);
                foreach(var attr in e.Attributes().Where(a=>a.Name.Namespace==XNamespace.None&&a.Name.LocalName is "Font"or"ResourceID"or"ImageMask"or"Substitution"or"DrawParam"or"Relative"or"ColorSpace").ToArray())attr.Value=Reference(catalog,scope,e,attr.Name.LocalName,attr.Value).ToString();
            }
        }
        private Scope CopyScope(Context c,ResourceCatalog catalog)
        {
            var key=(c.Reader,catalog,c.Document.DefaultColorSpace);if(scopes.TryGetValue(key,out var old))return old;
            if(c.Document.DefaultColorSpace is{}defaultCs&&catalog.Get(defaultCs).Descriptor.Kind!=ResourceKind.ColorSpace)throw new InvalidDataException("Merge DefaultCS has the wrong resource kind.");
            var resources=catalog.Resources;if(resources.Count>limits.MaxResources-resourceCount)throw new InvalidDataException("Merge resource count limit exceeded.");resourceCount+=resources.Count;
            var map=resources.ToDictionary(r=>r.Descriptor.Id,_=>Next());var scope=new Scope($"/Doc_0/Resources/Scope_{scopeCount++}.xml",map);
            var root=OfdXml.Element("Res",new XAttribute("BaseLoc","/Doc_0/Res"));
            foreach(var resolved in resources)
            {
                var xml=resolved.Descriptor.ToXml();Resource(xml);xml.SetAttributeValue("ID",map[resolved.Descriptor.Id]);
                if(resolved.Descriptor.Kind==ResourceKind.CompositeGraphicUnit)
                {
                    _=c.Reader.GetScopedComposite(resolved.Descriptor.Id,catalog,c.Index);
                    foreach(var own in xml.Descendants().Attributes("ID"))own.Value=Next().ToString();
                }
                if(resolved.Descriptor.Kind==ResourceKind.DrawParam)_=catalog.ResolveDrawingParameters(resolved.Descriptor.Id);
                Rebind(xml,catalog,scope,c.Document.DefaultColorSpace,false);
                if(resolved.DataPath is{}data)
                {
                    var name=CopyBinary(c.Reader,data);var field=resolved.Descriptor.Kind switch{ResourceKind.Font=>"FontFile",ResourceKind.MultiMedia=>"MediaFile",ResourceKind.ColorSpace=>"Profile",_=>throw new NotSupportedException("Unsupported merge resource data.")};
                    if(field=="Profile")xml.SetAttributeValue(field,name);else xml.RequireElement(field).Value=name;
                }
                var group=resolved.Descriptor.Kind switch{ResourceKind.Font=>"Fonts",ResourceKind.MultiMedia=>"MultiMedias",ResourceKind.DrawParam=>"DrawParams",ResourceKind.ColorSpace=>"ColorSpaces",ResourceKind.CompositeGraphicUnit=>"CompositeGraphicUnits",_=>throw new NotSupportedException("Unsupported merge resource kind.")};
                var collection=root.Element(OfdXml.Namespace+group);if(collection==null){collection=OfdXml.Element(group);root.Add(collection);}collection.Add(xml);
            }
            AddXml(scope.Path[1..],OfdXml.Document(root));scopes.Add(key,scope);return scope;
        }
        private string CopyBinary(OfdReader reader,string path)
        {
            if(binaries.TryGetValue((reader,path),out var old))return old;var data=reader.ReadPart(path,Math.Min(limits.MaxBinaryBytes-binaryBytes,Math.Min(limits.MaxPartBytes,limits.MaxTotalBytes-bytes)));
            if(data.LongLength>limits.MaxBinaryBytes-binaryBytes)throw new InvalidDataException("Merge copied-binary budget exceeded.");binaryBytes+=data.LongLength;
            var hash=Convert.ToHexString(SHA256.HashData(data));
            if(!hashes.TryGetValue(hash,out var name))
            {
                var extension=Path.GetExtension(path).ToLowerInvariant();if(extension.Length is <2 or >12||extension.Skip(1).Any(c=>!char.IsAsciiLetterOrDigit(c)))extension=".bin";
                name="binary-"+hash.ToLowerInvariant()+extension;Add("Doc_0/Res/"+name,data);hashes.Add(hash,name);
            }
            binaries.Add((reader,path),name);return name;
        }
        private OfdId Template(Context c,OfdId source)
        {
            if(c.Templates.TryGetValue(source,out var result))return result;if(templates.Count>=limits.MaxTemplates)throw new InvalidDataException("Merge template count limit exceeded.");
            _=c.Reader.GetTemplatePath(source,c.Index);var definition=c.Document.Templates.Single(t=>t.Id==source);var path=$"Doc_0/Templates/Template_{templates.Count}/Content.xml";result=Next();c.Templates.Add(source,result);templates.Add(new(result,path[6..],definition.Order,definition.Name));
            var model=c.Reader.GetTemplate(source,c.Index);var copied=CopyPage(c,model,c.Reader.GetTemplatePath(source,c.Index),c.Reader.GetTemplateResources(source,c.Index),model.Area??c.Document.DefaultArea??new PageArea(Box.A4),true);
            if(model.Links.Count>0)
            {
                var owners=copied.Descendants().Where(e=>e.Element(OfdXml.Namespace+"Actions")!=null).ToArray();if(owners.Length!=model.Links.Count)throw new InvalidDataException("Template link/object order differs.");
                if(copyLinks){for(var i=0;i<owners.Length;i++)links.Add(owners[i],c.Reader,c.Index,c.Reader.ResolveLinkTarget(model.Links[i].Target,c.Index),null);Defer(path,copied);}
                else{foreach(var owner in owners)owner.Element(OfdXml.Namespace+"Actions")!.Remove();AddXml(path,copied);}
            }
            else AddXml(path,copied);return result;
        }
        private XDocument CopyPage(Context c,OfdPage model,string sourcePath,ResourceCatalog catalog,PageArea? area,bool template)
        {
        if(model.UnsupportedActions.Count!=0)throw new NotSupportedException("Merge/page composition refuses documents with unsupported non-Goto/URI object actions; their execution/navigation semantics cannot be rebound or preserved.");
            if(template&&model.Templates.Count>0)throw new NotSupportedException("Nested templates are not supported by merge.");
            var xml=model.ToXml();var root=xml.Root!;Check(root,"","Area Template PageRes Content");Unique(root,"Area","Content");
            foreach(var e in root.Elements())
            {
                switch(e.Name.LocalName)
                {
                    case"Area":Area(e);break;
                    case"Template":Check(e,"TemplateID ZOrder","");break;
                    case"PageRes":Check(e,"","");PreflightResource(c.Reader,PackagePath.Resolve(PackagePath.Directory(sourcePath),e.Value.Trim()));break;
                    case"Content":PageContent(e);break;
                }
            }
            var ids=root.Descendants().Attributes("ID").Select(a=>OfdId.Parse(a.Value)).ToArray();if(ids.Distinct().Count()!=ids.Length)throw new InvalidDataException("Duplicate IDs inside one merge page/template.");
            var scope=CopyScope(c,catalog);Rebind(root,catalog,scope,c.Document.DefaultColorSpace,true);
            foreach(var reference in root.Elements(OfdXml.Namespace+"Template"))reference.SetAttributeValue("TemplateID",Template(c,OfdId.Parse(reference.RequireAttribute("TemplateID"))));
            // Every effective source scope receives globally fresh IDs; shared output resource
            // declarations need no PageRes overlays and work with readers using document indexes.
            root.Elements(OfdXml.Namespace+"PageRes").Remove();
            if(area!=null)
            {
                root.Element(OfdXml.Namespace+"Area")?.Remove();
                root.AddFirst(OfdXml.Element("Area",area.PhysicalBox is{}p?OfdXml.Element("PhysicalBox",p):null,area.ApplicationBox is{}a?OfdXml.Element("ApplicationBox",a):null,area.ContentBox is{}v?OfdXml.Element("ContentBox",v):null,area.BleedBox is{}b?OfdXml.Element("BleedBox",b):null));
            }
            return xml;
        }
        private void PageContent(XElement content)
        {
            Check(content,"","Layer");
            foreach(var e in content.Descendants())
            {
                if(e.Name.LocalName is "TextObject"or"PathObject"or"ImageObject"or"CompositeObject")
                {
                    _=OfdId.Parse(e.RequireAttribute("ID"));var boundary=e.RequireAttribute("Boundary");if(boundary.Length>4096)throw new InvalidDataException("Merge boundary lexical limit exceeded.");_=Box.Parse(boundary);
                }
                if(e.Name.LocalName is "Text"or"TextObject")
                {
                    _=OfdId.Parse(e.RequireAttribute("Font"));if(OfdXml.ParseNumber(e.RequireAttribute("Size"))<=0)throw new InvalidDataException("Merge text size must be positive.");
                }
                if(e.Name.LocalName=="ImageObject"){_=OfdId.Parse(e.RequireAttribute("ResourceID"));if(e.Attribute("ImageMask")is{}mask)_=OfdId.Parse(mask.Value);if(e.Attribute("Substitution")is{}alternate)_=OfdId.Parse(alternate.Value);}
                if(e.Name.LocalName is "Path"or"PathObject")_=e.RequiredText("AbbreviatedData");
                switch(e.Name.LocalName)
                {
                    case"Layer":Check(e,"ID Type DrawParam","PageBlock TextObject PathObject ImageObject CompositeObject");break;
                    case"PageBlock":Check(e,"ID","PageBlock TextObject PathObject ImageObject CompositeObject");hasPageBlocks=true;break;
                    case"TextObject":Check(e,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Stroke Fill","TextCode CGTransform FillColor StrokeColor Clips Actions");Unique(e,"FillColor","StrokeColor","Clips","Actions");_=TextOrientation.Parse((string?)e.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)e.Attribute("ReadDirection"));break;
                    case"PathObject":Check(e,"ID Boundary CTM DrawParam LineWidth Alpha Visible Stroke Fill Rule Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData FillColor StrokeColor Clips Actions");Unique(e,"AbbreviatedData","FillColor","StrokeColor","Clips","Actions");break;
                    case"CompositeObject":_=CompositeObject.Parse(e);hasComposites=true;break;
                    case"ImageObject":Check(e,"ID Boundary CTM DrawParam Alpha Visible ResourceID ImageMask Substitution","Clips Actions");Unique(e,"Clips","Actions");break;
                    case"Actions":{var actionsOwner=e.Parent!;if(OfdObjectLink.ParseExternalOwner(actionsOwner) is null)_=OfdObjectLink.ParseOwner(actionsOwner);Check(e,"","Action");break;}
                    case"Action":Check(e,"Event","Region Goto URI");break;
                    case"Goto":Check(e,"","Dest Bookmark");break;
                    case"Dest":Check(e,"Type PageID","Left Right Top Bottom Zoom");break;
                    case"Bookmark":Check(e,"Name","");break;
                    case"Left":case"Right":case"Top":case"Bottom":case"Zoom":Check(e,"","");break;
                    case"TextCode":Check(e,"X Y DeltaX DeltaY","");break;
                    case"CGTransform":Check(e,"CodePosition CodeCount GlyphCount","Glyphs");Unique(e,"Glyphs");break;
                    case"AbbreviatedData":case"Glyphs":Check(e,"","");break;
                    case"FillColor":case"StrokeColor":Color(e);break;
                    case"Pattern":Check(e,"Width Height XStep YStep RelativeTo ReflectMethod CTM","CellContent");hasComposites=true;break;
                    case"CellContent":Check(e,"","PathObject");break;
                    case"AxialShd":Check(e,"StartPoint EndPoint MapType Extend","Segment");break;
                    case"RadialShd":Check(e,"StartPoint EndPoint StartRadius EndRadius Eccentricity Angle MapType Extend","Segment");break;
                    case"Segment":Check(e,"Position","Color");break;
                    case"Color":if(e.Parent?.Name!=OfdXml.Namespace+"Segment")throw new NotSupportedException("Merge Color outside axial Segment.");Check(e,"Value ColorSpace Alpha","");break;
                    case"Clips":Check(e,"TransFlag","Clip");break;
                    case"Clip":Check(e,"","Area");break;
                    case"Region":_=OfdLinkRegion.Parse(e);break;
                    case"URI":Check(e,"URI Base","");OfdExternalLink.Validate(e.RequireAttribute("URI"),(string?)e.Attribute("Base"));break;
                    case"Line":case"Close":if(e.Parent?.Parent?.Name!=OfdXml.Namespace+"Region")throw new NotSupportedException("Region command outside supported link Area.");break;
                    case"Area":if(e.Parent?.Name==OfdXml.Namespace+"Region"){_=OfdLinkRegion.Parse(e.Parent);break;}Check(e,"CTM DrawParam","Path Text");if(e.Elements().Count()!=1)throw new InvalidDataException("Merge Clip Area needs one shape.");break;
                    case"Path":Check(e,"Stroke Fill Rule CTM LineWidth Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData");Unique(e,"AbbreviatedData");break;
                    case"Text":Check(e,"Font Size HScale CharDirection ReadDirection CTM Fill Stroke LineWidth Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform");_=TextOrientation.Parse((string?)e.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)e.Attribute("ReadDirection"));break;
                    default:throw new NotSupportedException($"Merge does not support {e.Name}.");
                }
            }
        }
    }
}
