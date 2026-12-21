using System.Runtime.ExceptionServices;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public enum ArchiveIssueSeverity { Error, Warn, Info }
public enum ArchiveRuleStatus { Passed, Warning, Violated, Failed, Skipped, Information }
public sealed record ArchiveIssue(string Rule, ArchiveIssueSeverity Severity, string Description, string? Location, string? Actual, string? Expected);
public sealed record ArchiveRuleResult(string Rule, string Scope, ArchiveRuleStatus Status, IReadOnlyList<ArchiveIssue> Issues);
public sealed record ArchiveCheckUsage(int XmlParts, long XmlBytes, int XmlNodes, int References, int Issues)
{public int ImageParts {get;init;}public long ImageBytesReserved {get;init;}public int HeaderBytesInspected {get;init;}}
public sealed record ArchiveCheckLimits(int MaxXmlParts=256,long MaxXmlPartBytes=2*1024*1024,long MaxXmlBytes=16*1024*1024,int MaxXmlNodes=100000,int MaxXmlDepth=64,int MaxReferences=4096,int MaxIssues=256){public int MaxImageParts {get;init;}=128;public long MaxImagePartBytes {get;init;}=8*1024*1024;public long MaxImageBytes {get;init;}=32*1024*1024;public int MaxReferenceDepth {get;init;}=16;public bool AllowSignedInput {get;init;}}
public sealed record ArchiveImageObservation(string Part,string? DetectedFormat,long UncompressedBytes,int HeaderBytesInspected);
public sealed record ArchivePreflightReport(string Scope, bool FullConformanceChecked, bool EvaluationCompleted, bool SelectedRulesPassed,
    string CryptographicSignatureStatus, IReadOnlyList<ArchiveRuleResult> Rules, IReadOnlyList<string> NotImplementedRules, ArchiveCheckUsage Usage)
{public IReadOnlyList<ArchiveImageObservation> ImageObservations {get;init;}=Array.Empty<ArchiveImageObservation>();}

/// <summary>Read-only, bounded subset of pinned OFDRW archive rules. Passing is NOT an
/// OFD-A certificate, font/subsetting/content validation, repair, or signature verdict.</summary>
public static partial class OfdArchivePreflight
{
    private static readonly (string Id,string Scope)[] Implemented =
    [
        ("EXTERNAL_RESOURCE", "Default DocRoot, document metadata pointers, common/page Res and physical Page references; lexical package/URI safety only; no target payload or template/Composite/annotation expansion"),
        ("CLIP_AREA", "Physical object/PageBlock direct Clips: individual explicit filled axis-aligned rectangular Path local areas only; translation CTMs; zero width/height WARN, not effective clipping/visibility or repair"),
        ("DOC_TYPE", "OFD.xml DocType exactly OFD-A; not schema/version validation"),
        ("SINGLE_DOC", "OFD.xml direct DocBody count; one default document"),
        ("PERMISSION", "Default Document Permissions presence only; WARN"),
        ("EXTENSION", "Default Document Extensions presence only; WARN; target not opened"),
        ("NON_GOTO_ACTION", "Default Document Actions only; Page/outline/object actions not inspected"),
        ("AUDIO_VIDEO", "Default CommonData PublicRes/DocumentRes declarations only; payloads not opened"),
        ("FONT_SUBSET", "Default common resources FontFile presence/existence only; NO subsetting, font validity, CRC or rights verdict"),
        ("ATTACHMENT", "Default attachment index Format TXT/XML only; payload, CRC and content not inspected"),
        ("IMAGE_FORMAT", "Default common Image resources: bounded full ZIP decompression/CRC then first12byte magic only; NOT image decoding/validity; JPEG2000 may remain UNKNOWN"),
        ("REFERENCE_CLOSURE", "Default document XML part-reference closure: Document->CommonData/Pages/Templates->Page/Res->declared FontFile/MediaFile/ICC payloads plus attachment payloads; bounded depth/references, dangling part=ERROR, orphan XML part=WARN, duplicate page/template IDs and missing template declarations=ERROR; no inline content/resource-ID resolution, payload semantics, repair or full self-containment verdict"),
        ("COLOR_SPACE", "Default common ColorSpace Type ASCII Gray/RGB/CMYK only; no component/palette/rendering validation"),
        ("COLOR_PROFILE", "Default common ColorSpace Profile attribute absence/ASCII-blank INFO only; no ICC target access or validity"),
        ("OUTLINE_ACTION", "Default Document top-level OutlineElem Actions only; nested/page/object actions and Goto targets not checked or executed"),
        ("ANNOTATION", "Default declared annotation pages: ReadOnly/NoZoom/NoRotate getter flags and direct Appearance/PageBlock WARN only; no appearance validity/rendering/flattening"),
        ("IMAGE_EXTENSION", "Default common Image MultiMedia direct non-OFD child namespaces WARN only; no attributes, nested OFD wrappers, page resources or extension interpretation/payload access"),
        ("RESOURCE_PLACEMENT", "Fixed PublicRes.xml beside default DocRoot: direct MultiMedias/CompositeGraphicUnits/DrawParams container presence WARN; no declared alternate PublicRes or PageRes placement check"),
        ("IMAGE_RESOURCE_REG", "Physical default page XML ImageObject ResourceID lexical references on at least two logical pages plus common Image metadata WARN; not actual placement/visibility/template/Composite/PageRes validation"),
        ("SIGNATURE", "Default DocBody signature-index IDs/Sign/Seal declarations only; signed inputs admitted only for explicit SIGNATURE-only selection; no entry target, SignedValue, certificate, digest, verification, removal or repair"),
        ("TEXT_SIZE", "Default physical pages: local TextObject Size missing/empty WARN only; bounded Content/Layer/PageBlock traversal plus pinned direct Page objects; no numeric/effective size, template/Composite/annotation expansion"),
        ("TEXT_HSCALE", "Same physical-page traversal: finite six-number local CTM horizontal-scale predicate with pinned1e-6 epsilon and absent/empty HScale WARN; malformed/nonfinite CTM fails; no effective transform or repair"),
        ("IMAGE_INTERPOLATE", "Same physical-page traversal: local ImageObject Interpolate case-insensitive true WARN only; no boolean/image decoding or effective rendering verdict"),
        ("PAGEBLOCK_DEPTH", "Same physical-page traversal: PageBlock depth starts1 below Layer/direct Page, first depth4 per branch ERROR; no template/Composite/annotation expansion or flattening")
    ];
    private static readonly string[] Deferred = [];
    public static IReadOnlyList<string> SupportedRules => Array.AsReadOnly(Implemented.Select(r=>r.Id).ToArray());

    public static ArchivePreflightReport Check(string path,IReadOnlyList<string>? rules=null,ArchiveCheckLimits? limits=null,PackageLimits? packageLimits=null)
    {using var package=OfdPackage.Open(path,packageLimits);return Run(new(package.GetPartLength,package.ReadPart,package.Parts,limits??new()),rules);}
    public static ArchivePreflightReport Check(OfdReader reader,IReadOnlyList<string>? rules=null,ArchiveCheckLimits? limits=null)
    {ArgumentNullException.ThrowIfNull(reader);return Run(new(reader.GetPartLength,reader.ReadPart,reader.Parts,limits??new()),rules);}

    private sealed class LimitException(string message):IOException(message);
    private static ArchivePreflightReport Run(Context c,IReadOnlyList<string>? requested)
    {
        var selected=requested is null?Implemented.Select(r=>r.Id).ToHashSet(StringComparer.Ordinal):new HashSet<string>(StringComparer.Ordinal);
        if(requested is not null)
        {if(requested.Count<1||requested.Count>Implemented.Length)throw new ArgumentOutOfRangeException(nameof(requested));foreach(var id in requested)if(id is null||!Implemented.Any(r=>r.Id==id)||!selected.Add(id))throw new ArgumentException("Unknown, duplicate or non-exact archive rule.",nameof(requested));}
        var root=c.Xml("OFD.xml","OFD");var bodies=root.Elements(OfdXml.Namespace+"DocBody").ToArray();if(bodies.Length is <1 or >64)throw new InvalidDataException("Archive preflight requires1..64 declared document bodies.");
        if(!c.AllowSignedInput&&bodies.Any(b=>b.Elements().Any(e=>e.Name.LocalName=="Signatures"))&&!(requested is not null&&selected.SetEquals(["SIGNATURE"])))throw new NotSupportedException("Signed input is admitted only for explicit SIGNATURE-only index diagnostics; other archive scopes do not inspect signed input or payloads.");
        var results=new List<ArchiveRuleResult>();
        foreach(var rule in Implemented.OrderBy(r=>r.Id,StringComparer.Ordinal))
        {
            if(!selected.Contains(rule.Id)){results.Add(new(rule.Id,rule.Scope,ArchiveRuleStatus.Skipped,Array.Empty<ArchiveIssue>()));continue;}
            var issues=new List<ArchiveIssue>();var failed=false;
            void Issue(ArchiveIssueSeverity severity,string description,string? location=null,string? actual=null,string? expected=null)
            {c.AddIssue();issues.Add(new(rule.Id,severity,Short(description,512)!,Short(location,1024),Short(actual,256),Short(expected,256)));}
            try
            {
                switch(rule.Id)
                {
                    case "EXTERNAL_RESOURCE":
                        ExternalReferences(c,bodies[0],Issue);break;
                    case "REFERENCE_CLOSURE":
                        ReferenceClosure(c,Issue);break;
                    case "CLIP_AREA":
                        ClipAreas(c,Issue);break;
                    case "TEXT_SIZE":
                    case "TEXT_HSCALE":
                    case "IMAGE_INTERPOLATE":
                    case "PAGEBLOCK_DEPTH":
                        foreach(var page in c.GraphicsPages())foreach(var item in page.Items)
                        {
                            var element=item.Element;
                            if(rule.Id=="PAGEBLOCK_DEPTH"&&element.Name.LocalName=="PageBlock"&&item.BlockDepth==4)
                                Issue(ArchiveIssueSeverity.Error,"Physical PageBlock nesting exceeds3; no flattening is performed.",page.Part,"4","<=3");
                            else if(rule.Id=="TEXT_SIZE"&&element.Name.LocalName=="TextObject"&&string.IsNullOrEmpty((string?)element.Attribute("Size")))
                                Issue(ArchiveIssueSeverity.Warn,"TextObject local Size declaration is missing/empty; effective size is not evaluated.",page.Part,(string?)element.Attribute("ID"),"local Size present");
                            else if(rule.Id=="IMAGE_INTERPOLATE"&&element.Name.LocalName=="ImageObject"&&string.Equals((string?)element.Attribute("Interpolate"),"true",StringComparison.OrdinalIgnoreCase))
                                Issue(ArchiveIssueSeverity.Warn,"ImageObject locally declares Interpolate=true; no image or rendering validity verdict.",page.Part,"true","false");
                            else if(rule.Id=="TEXT_HSCALE"&&element.Name.LocalName=="TextObject"&&!string.IsNullOrEmpty((string?)element.Attribute("CTM")))
                            {
                                var matrix=LocalCTM((string)element.Attribute("CTM")!);
                                if(Math.Abs(matrix[1])<1e-6&&Math.Abs(matrix[2])<1e-6&&Math.Abs(matrix[3]-1)<1e-6&&Math.Abs(matrix[0]-1)>1e-6&&string.IsNullOrEmpty((string?)element.Attribute("HScale")))
                                    Issue(ArchiveIssueSeverity.Warn,"TextObject local CTM is horizontally scaled; pinned rule recommends HScale. Parent transforms are not evaluated.",page.Part,(string?)element.Attribute("CTM"),"local HScale present");
                            }
                        }
                        break;
                    case "SIGNATURE":
                        var pointer=c.One(bodies[0],"Signatures");if(pointer is null)break;
                        var signPart=c.Resolve("",c.Location(pointer));
                        var signIndex=OfdSignatureIndex.Parse(c.Xml(signPart,"Signatures"),128);
                        foreach(var signature in signIndex.Entries)
                        {c.Reference();Issue(ArchiveIssueSeverity.Error,"Unverified "+signature.Type+" declaration (ID="+signature.Id+") is present; archival handling requires explicit separate processing. No signature/appearance is verified, removed or modified.",signPart,signature.Type.ToString(),"no signature/seal declarations; no authenticity verdict");}
                        break;
                    case "DOC_TYPE":
                        var type=(string?)root.Attribute("DocType");if(type!="OFD-A")Issue(ArchiveIssueSeverity.Error,"Declared DocType must be exactly OFD-A.","OFD.xml",type,"OFD-A");break;
                    case "SINGLE_DOC":
                        if(bodies.Length>1)Issue(ArchiveIssueSeverity.Error,"More than one document body is declared.","OFD.xml",bodies.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),"1");break;
                    case "PERMISSION":
                        if(c.One(c.Document(),"Permissions")is not null)Issue(ArchiveIssueSeverity.Warn,"Default document has a permission declaration.",c.DocumentPath(),"present","absent");break;
                    case "EXTENSION":
                        if(c.One(c.Document(),"Extensions")is not null)Issue(ArchiveIssueSeverity.Warn,"Default document has an extension declaration; its target is not inspected.",c.DocumentPath(),"present","absent");break;
                    case "NON_GOTO_ACTION":
                        var actions=c.One(c.Document(),"Actions");if(actions is null)break;
                        foreach(var action in actions.Elements())
                        {
                            c.Reference();if(action.Name!=OfdXml.Namespace+"Action")throw new NotSupportedException("Unknown Actions child.");var operations=action.Elements().ToArray();if(operations.Length!=1)throw new NotSupportedException("Archive action subset requires exactly one operation.");
                            if(operations[0].Name!=OfdXml.Namespace+"Goto")Issue(ArchiveIssueSeverity.Error,"Default Document contains a non-Goto operation; no action is executed.",c.DocumentPath(),operations[0].Name.LocalName,"Goto");
                        }
                        break;
                    case "AUDIO_VIDEO":
                        foreach(var resource in c.Resources())foreach(var media in c.Items(resource.Root,"MultiMedias","MultiMedia"))
                        {c.Reference();var value=(string?)media.Attribute("Type")??"Image";if(value.Equals("Audio",StringComparison.OrdinalIgnoreCase)||value.Equals("Video",StringComparison.OrdinalIgnoreCase))Issue(ArchiveIssueSeverity.Error,"An audio/video resource is declared; its payload is not opened.",resource.Part,value,"no Audio/Video");else if(!value.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Unknown multimedia Type.");}
                        break;
                    case "RESOURCE_PLACEMENT":
                        var fixedPublic=c.Resolve(PackagePath.Directory(c.DocumentPath()),"PublicRes.xml");
                        if(c.Parts.Contains(fixedPublic))
                        {
                            var publicRoot=c.Xml(fixedPublic,"Res");
                            foreach(var group in new[]{"MultiMedias","CompositeGraphicUnits","DrawParams"})
                                if(publicRoot.Elements(OfdXml.Namespace+group).Any())Issue(ArchiveIssueSeverity.Warn,"Fixed PublicRes contains a resource collection recommended for DocumentRes/PageRes; page placement is not checked.",fixedPublic,group,"DocumentRes/PageRes");
                        }
                        break;
                    case "IMAGE_RESOURCE_REG":
                        var mediaById=new Dictionary<string,(Resource Resource,XElement Media)>(StringComparer.Ordinal);
                        foreach(var resource in c.Resources())foreach(var media in c.Items(resource.Root,"MultiMedias","MultiMedia"))
                        {c.Reference();mediaById[Context.PositiveId((string?)media.Attribute("ID")).ToString()]=(resource,media);}
                        var counts=new Dictionary<string,int>(StringComparer.Ordinal);
                        foreach(var page in c.PageImageReferences())foreach(var id in page)
                        {c.Reference();counts[id]=counts.GetValueOrDefault(id)+1;}
                        foreach(var entry in counts.OrderBy(x=>x.Key,StringComparer.Ordinal))
                        {
                            if(entry.Value<2||!mediaById.TryGetValue(entry.Key,out var found))continue;
                            var typeName=(string?)found.Media.Attribute("Type")??"Image";
                            if(typeName.Equals("Audio",StringComparison.OrdinalIgnoreCase)||typeName.Equals("Video",StringComparison.OrdinalIgnoreCase))continue;
                            if(!typeName.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Unknown referenced multimedia Type.");
                            var file=c.One(found.Media,"MediaFile");var location=file is null?null:c.Resolve(found.Resource.Base,c.Location(file));
                            Issue(ArchiveIssueSeverity.Warn,"Common Image metadata is referenced from multiple logical pages; pinned rule recommends DocumentRes without checking actual placement.",location,entry.Key+":"+entry.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),"DocumentRes recommendation only");
                        }
                        break;
                    case "IMAGE_EXTENSION":
                        foreach(var resource in c.Resources())foreach(var media in c.Items(resource.Root,"MultiMedias","MultiMedia"))
                        {
                            c.Reference();var mediaType=(string?)media.Attribute("Type")??"Image";
                            if(mediaType.Equals("Audio",StringComparison.OrdinalIgnoreCase)||mediaType.Equals("Video",StringComparison.OrdinalIgnoreCase))continue;
                            if(!mediaType.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Unknown multimedia Type.");
                            foreach(var child in media.Elements())
                            {
                                c.Reference();if(child.Name.Namespace==OfdXml.Namespace)continue;
                                Issue(ArchiveIssueSeverity.Warn,"Image resource has a direct child in a custom namespace; extension data is not interpreted.",resource.Part,child.Name.ToString(),"OFD2016 direct children only");
                            }
                        }
                        break;
                    case "FONT_SUBSET":
                        foreach(var resource in c.Resources())foreach(var font in c.Items(resource.Root,"Fonts","Font"))
                        {
                            c.Reference();var file=c.One(font,"FontFile");if(file is null||string.IsNullOrWhiteSpace(file.Value)){Issue(ArchiveIssueSeverity.Error,"FontFile declaration is missing.",resource.Part,"missing","embedded file presence");continue;}
                            var path=c.Resolve(resource.Base,c.Location(file));if(!c.Parts.Contains(path))Issue(ArchiveIssueSeverity.Error,"Declared FontFile package part does not exist.",path,"missing","existing package part");
                        }
                        break;
                    case "OUTLINE_ACTION":
                        var outlines=c.One(c.Document(),"Outlines");if(outlines is null)break;
                        foreach(var outline in outlines.Elements())
                        {
                            c.Reference();if(outline.Name!=OfdXml.Namespace+"OutlineElem")throw new NotSupportedException("Unknown top-level Outlines child.");var outlineActions=c.One(outline,"Actions");if(outlineActions is null)continue;
                            foreach(var action in outlineActions.Elements())
                            {c.Reference();if(action.Name!=OfdXml.Namespace+"Action")throw new NotSupportedException("Unknown outline Actions child.");var operations=action.Elements().ToArray();if(operations.Length!=1)throw new NotSupportedException("Archive outline action requires exactly one operation.");if(operations[0].Name!=OfdXml.Namespace+"Goto")Issue(ArchiveIssueSeverity.Error,"Top-level outline has a non-Goto operation; no action is executed.",c.DocumentPath(),operations[0].Name.LocalName,"Goto");}
                        }
                        break;
                    case "ANNOTATION":
                        foreach(var page in c.AnnotationParts())foreach(var annot in page.Root.Elements())
                        {
                            c.Reference();if(annot.Name!=OfdXml.Namespace+"Annot")throw new NotSupportedException("Unknown PageAnnot child.");
                            foreach(var flag in new[]{"ReadOnly","NoZoom","NoRotate"})
                            {var raw=(string?)annot.Attribute(flag);var value=raw is null||JavaTrim(raw).Length==0?flag=="ReadOnly":raw.Equals("true",StringComparison.OrdinalIgnoreCase);if(!value)Issue(ArchiveIssueSeverity.Warn,"Annotation "+flag+" getter value is false; declaration only, no repair/enforcement.",page.Part,raw??"missing","true");}
                            var appearance=c.One(annot,"Appearance");if(appearance?.Elements(OfdXml.Namespace+"PageBlock").Any()==true)Issue(ArchiveIssueSeverity.Warn,"Annotation Appearance has direct PageBlock children; no recursive appearance validation or flattening.",page.Part,"direct PageBlock present","no direct PageBlock");
                        }
                        break;
                    case "COLOR_SPACE":
                        foreach(var resource in c.Resources())foreach(var color in c.Items(resource.Root,"ColorSpaces","ColorSpace"))
                        {c.Reference();var colorType=JavaTrim((string?)color.Attribute("Type")??"");if(colorType.Any(ch=>ch>127)||!(colorType.Equals("Gray",StringComparison.OrdinalIgnoreCase)||colorType.Equals("RGB",StringComparison.OrdinalIgnoreCase)||colorType.Equals("CMYK",StringComparison.OrdinalIgnoreCase)))throw new NotSupportedException("Unknown/missing ColorSpace Type; expected ASCII Gray/RGB/CMYK.");}
                        break;
                    case "COLOR_PROFILE":
                        foreach(var resource in c.Resources())foreach(var color in c.Items(resource.Root,"ColorSpaces","ColorSpace"))
                        {c.Reference();if(JavaTrim((string?)color.Attribute("Profile")??"").Length==0)Issue(ArchiveIssueSeverity.Info,"A declared ICC Profile is recommended; no ICC target is opened or validated.",resource.Part,"absent/ASCII-blank","declared Profile");}
                        break;
                    case "IMAGE_FORMAT":
                        foreach(var resource in c.Resources())foreach(var media in c.Items(resource.Root,"MultiMedias","MultiMedia"))
                        {
                            c.Reference();var imageType=(string?)media.Attribute("Type")??"Image";if(imageType.Equals("Audio",StringComparison.OrdinalIgnoreCase)||imageType.Equals("Video",StringComparison.OrdinalIgnoreCase))continue;if(!imageType.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Unknown multimedia Type.");
                            var file=c.One(media,"MediaFile");if(file is null||JavaTrim(file.Value).Length==0)continue;var part=c.Resolve(resource.Base,c.Location(file));if(!c.Parts.Contains(part)){Issue(ArchiveIssueSeverity.Error,"Declared image package part is missing.",part,"missing","existing image part");continue;}
                            var observed=c.Image(part);if(observed.DetectedFormat is null)Issue(ArchiveIssueSeverity.Warn,"Image magic is unrecognized by the pinned rule; no image-validity verdict.",part,"UNKNOWN","BMP/JPEG/PNG/JBIG2/JPEG2000/TIFF");
                        }
                        break;
                    case "ATTACHMENT":
                        var attachment=c.One(c.Document(),"Attachments");if(attachment is null)break;var indexPart=c.Resolve(PackagePath.Directory(c.DocumentPath()),c.Location(attachment));var index=c.Xml(indexPart,"Attachments");
                        foreach(var entry in index.Elements())
                        {c.Reference();if(entry.Name!=OfdXml.Namespace+"Attachment")throw new NotSupportedException("Unknown attachment index child.");var format=(string?)entry.Attribute("Format");if(format is null||!(format.Equals("TXT",StringComparison.OrdinalIgnoreCase)||format.Equals("XML",StringComparison.OrdinalIgnoreCase)))Issue(ArchiveIssueSeverity.Error,"Attachment declared Format must be TXT/XML; no payload/content inspection is performed.",indexPart,format,"TXT/XML");}
                        break;
                }
            }
            catch(LimitException){throw;}
            catch(Exception e)when(e is InvalidDataException or IOException or XmlException or NotSupportedException or ArgumentException)
            {failed=true;Issue(ArchiveIssueSeverity.Error,"Rule evaluation failed: "+e.Message);}
            var state=failed?ArchiveRuleStatus.Failed:issues.Any(i=>i.Severity==ArchiveIssueSeverity.Error)?ArchiveRuleStatus.Violated:issues.Any(i=>i.Severity==ArchiveIssueSeverity.Warn)?ArchiveRuleStatus.Warning:issues.Count>0?ArchiveRuleStatus.Information:ArchiveRuleStatus.Passed;
            results.Add(new(rule.Id,rule.Scope,state,Array.AsReadOnly(issues.ToArray())));
        }
        var completed=results.All(r=>r.Status!=ArchiveRuleStatus.Failed);var passed=completed&&results.All(r=>r.Status is not(ArchiveRuleStatus.Violated or ArchiveRuleStatus.Failed));
        return new("PARTIAL pinned OFDRW metadata, bounded physical-page declarations, image-magic and XML part-reference-closure preflight only; not full GB/T42133 compliance, payload/resource-ID semantics, repair, authentication or a full self-containment verdict.",false,completed,passed,"NOT_VERIFIED",Array.AsReadOnly(results.ToArray()),Array.AsReadOnly(Deferred.ToArray()),c.Usage){ImageObservations=c.ImageObservations};
    }
    private static string JavaTrim(string value){var first=0;var last=value.Length;while(first<last&&value[first]<=32)first++;while(last>first&&value[last-1]<=32)last--;return value[first..last];}
    private static double[] LocalCTM(string raw)
    {
        if(raw.Length>1024||raw.Any(ch=>ch>127))throw new NotSupportedException("Archive CTM requires bounded ASCII finite numbers.");
        var words=raw.Split([' ','\t','\r','\n','\f','\v'],StringSplitOptions.RemoveEmptyEntries);if(words.Length!=6)throw new InvalidDataException("Archive local CTM requires six numbers.");var result=new double[6];
        for(var i=0;i<6;i++)if(!double.TryParse(words[i],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out result[i])||!double.IsFinite(result[i]))throw new InvalidDataException("Archive CTM contains malformed/nonfinite number.");
        return result;
    }
    private static string? Short(string? value,int length)=>value is null?null:value.Length<=length?value:value[..length];

    private sealed record AnnotationPart(string Part,XElement Root);
    private sealed record GraphicsItem(XElement Element,int BlockDepth);
    private sealed record GraphicsPage(string Part,IReadOnlyList<GraphicsItem> Items);
    private sealed record Resource(string Part,XElement Root,string Base);
    private sealed class Context
    {
        private readonly Func<string,long> length;private readonly Func<string,long,byte[]> read;private readonly ArchiveCheckLimits limits;
        private readonly Dictionary<string,XElement> xml=new(StringComparer.Ordinal);private readonly Dictionary<string,ExceptionDispatchInfo> errors=new(StringComparer.Ordinal);
        private readonly Dictionary<string,ArchiveImageObservation> imageHeaders=new(StringComparer.Ordinal);private readonly Dictionary<string,ExceptionDispatchInfo> imageErrors=new(StringComparer.Ordinal);
        private long bytes,imageBytes;private int nodes,references,issues,headerBytes;private string? documentPath;private XElement? document;private IReadOnlyList<Resource>? resources;private IReadOnlyList<AnnotationPart>? annotationParts;private IReadOnlyList<GraphicsPage>? graphicsPages;
        internal HashSet<string> Parts {get;}
        internal int MaxReferenceDepth=>limits.MaxReferenceDepth;
        internal bool AllowSignedInput=>limits.AllowSignedInput;
        internal ArchiveCheckUsage Usage=>new(xml.Count+errors.Count,bytes,nodes,references,issues){ImageParts=imageHeaders.Count+imageErrors.Count,ImageBytesReserved=imageBytes,HeaderBytesInspected=headerBytes};
        internal IReadOnlyList<ArchiveImageObservation> ImageObservations=>Array.AsReadOnly(imageHeaders.Values.ToArray());
        internal Context(Func<string,long> length,Func<string,long,byte[]> read,IReadOnlyList<string> parts,ArchiveCheckLimits limits)
        {
            if(limits.MaxXmlParts is <1 or >512||limits.MaxXmlPartBytes is <1 or >4*1024*1024||limits.MaxXmlBytes is <1 or >32*1024*1024||limits.MaxXmlNodes is <1 or >200000||limits.MaxXmlDepth is <1 or >128||limits.MaxReferences is <1 or >8192||limits.MaxIssues is <1 or >4096||limits.MaxImageParts is <1 or >256||limits.MaxImagePartBytes is <1 or >32*1024*1024||limits.MaxImageBytes is <1 or >64*1024*1024||limits.MaxReferenceDepth is <1 or >64)throw new ArgumentOutOfRangeException(nameof(limits));this.length=length;this.read=read;this.limits=limits;Parts=new(parts,StringComparer.Ordinal);
        }
        internal XElement Xml(string part,string rootName)
        {
            XElement result;
            if(xml.TryGetValue(part,out var old))result=old;
            else
            {
                if(errors.TryGetValue(part,out var failure))failure.Throw();if(xml.Count+errors.Count>=limits.MaxXmlParts)throw new LimitException("Archive XML part budget exceeded.");
                try
                {
                    if(new[]{".pfx",".p12",".pem",".key",".cer",".crt",".der"}.Contains(Path.GetExtension(part),StringComparer.OrdinalIgnoreCase))throw new NotSupportedException("Certificate/key-named parts are outside archive XML metadata scope.");var n=length(part);if(n>limits.MaxXmlPartBytes||n>limits.MaxXmlBytes-bytes)throw new LimitException("Archive XML byte budget exceeded.");bytes+=n;using var input=new MemoryStream(read(part,limits.MaxXmlPartBytes),false);var parsed=OfdXml.Load(input,limits.MaxXmlPartBytes,limits.MaxXmlDepth);result=parsed.Root??throw new InvalidDataException("Missing archive XML root.");
                    if(result.DescendantsAndSelf().Any(e=>e.Name.Namespace!=OfdXml.Namespace&&!ImageExtensionMetadata(e,result,rootName)))throw new NotSupportedException("Archive subset requires canonical2016 element namespaces outside direct Image resource extension subtrees.");if(nodes>=limits.MaxXmlNodes)throw new LimitException("Archive XML node budget exceeded.");CompositeXmlCost cost;try{cost=XmlSnapshot.Measure(result,limits.MaxXmlNodes-nodes,limits.MaxXmlPartBytes,limits.MaxXmlDepth);}catch(InvalidDataException e){throw new LimitException("Archive XML structural budget exceeded: "+e.Message);}nodes+=cost.Nodes;xml.Add(part,result);
                }
                catch(LimitException){throw;}
                catch(Exception e)when(e is InvalidDataException or IOException or XmlException or NotSupportedException or ArgumentException){errors.Add(part,ExceptionDispatchInfo.Capture(e));throw;}
            }
            if(result.Name!=OfdXml.Namespace+rootName)throw new InvalidDataException("Unexpected metadata root for archive rule: "+rootName);return result;
        }
        private static bool ImageExtensionMetadata(XElement element,XElement root,string rootName)
        {
            if(rootName!="Res"||root.Name!=OfdXml.Namespace+"Res")return false;
            for(var extension=element;extension.Parent is not null;extension=extension.Parent)
            {
                if(extension.Name.Namespace==OfdXml.Namespace)continue;var media=extension.Parent;
                if(media.Name!=OfdXml.Namespace+"MultiMedia"||media.Parent?.Name!=OfdXml.Namespace+"MultiMedias"||media.Parent.Parent!=root)continue;
                return ((string?)media.Attribute("Type")??"Image").Equals("Image",StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }
        internal ArchiveImageObservation Image(string part)
        {
            if(imageHeaders.TryGetValue(part,out var cached))return cached;if(imageErrors.TryGetValue(part,out var failed))failed.Throw();
            if(imageHeaders.Count+imageErrors.Count>=limits.MaxImageParts)throw new LimitException("Archive image-part budget exceeded.");
            try
            {
                if(new[]{".pfx",".p12",".pem",".key",".cer",".crt",".der"}.Contains(Path.GetExtension(part),StringComparer.OrdinalIgnoreCase))throw new NotSupportedException("Certificate/key-named parts are outside image inspection scope.");
                var n=length(part);if(n>limits.MaxImagePartBytes||n>limits.MaxImageBytes-imageBytes)throw new LimitException("Archive image decompression-byte budget exceeded.");imageBytes+=n;var data=read(part,limits.MaxImagePartBytes);var count=Math.Min(12,data.Length);headerBytes+=count;string? format=null;
                if(count>=4){ReadOnlySpan<byte> h=data.AsSpan(0,count);if(h.StartsWith(new byte[]{137,80,78,71}))format="PNG";else if(h.StartsWith(new byte[]{255,216,255}))format="JPEG";else if(h.StartsWith(new byte[]{66,77}))format="BMP";else if(h.StartsWith(new byte[]{151,74,66,50}))format="JBIG2";else if(h.StartsWith(new byte[]{73,73,42,0})||h.StartsWith(new byte[]{77,77,0,42}))format="TIFF";}
                var result=new ArchiveImageObservation(part,format,n,count);imageHeaders.Add(part,result);return result;
            }
            catch(LimitException){throw;}
            catch(Exception e)when(e is InvalidDataException or IOException or NotSupportedException or ArgumentException){imageErrors.Add(part,ExceptionDispatchInfo.Capture(e));throw;}
        }
        internal XElement? One(XElement parent,string name)
        {var found=parent.Elements(OfdXml.Namespace+name).Take(2).ToArray();if(found.Length>1)throw new InvalidDataException("Duplicate archive metadata field: "+name);return found.FirstOrDefault();}
        internal IEnumerable<XElement> Items(XElement root,string container,string item)
        {var parent=One(root,container);if(parent is null)return Array.Empty<XElement>();var entries=parent.Elements().ToArray();if(entries.Any(e=>e.Name!=OfdXml.Namespace+item))throw new NotSupportedException("Unknown checked resource declaration.");var ids=new HashSet<string>(StringComparer.Ordinal);foreach(var e in entries){var id=(string?)e.Attribute("ID");if(id is not null&&!ids.Add(id))throw new InvalidDataException("Duplicate checked resource ID.");}return entries;}
        internal string Location(XElement element)
        {if(element.HasElements||element.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Archive location must be plain XML text.");var value=element.Value.Trim();if(value.Length is <1 or >1024)throw new InvalidDataException("Archive location length outside1..1024.");return value;}
        internal void Reference(){if(references>=limits.MaxReferences)throw new LimitException("Archive reference budget exceeded.");references++;}
        internal void AddIssue(){if(issues>=limits.MaxIssues)throw new LimitException("Archive issue budget exceeded.");issues++;}
        internal string Resolve(string directory,string raw){Reference();if(raw.Length is <1 or >1024)throw new InvalidDataException("Archive package location length outside1..1024.");return PackagePath.Resolve(directory,raw);}
        internal string DocumentPath()
        {if(documentPath is not null)return documentPath;var body=Xml("OFD.xml","OFD").Elements(OfdXml.Namespace+"DocBody").First();documentPath=Resolve("",Location(One(body,"DocRoot")??throw new InvalidDataException("Missing default DocRoot.")));return documentPath;}
        internal XElement Document()=>document??=Xml(DocumentPath(),"Document");
        internal IReadOnlyList<AnnotationPart> AnnotationParts()
        {
            if(annotationParts is not null)return annotationParts;var pointer=One(Document(),"Annotations");if(pointer is null)return annotationParts=Array.Empty<AnnotationPart>();var indexPart=Resolve(PackagePath.Directory(DocumentPath()),Location(pointer));var index=Xml(indexPart,"Annotations");var result=new List<AnnotationPart>();var knownPages=new HashSet<OfdId>();var pageRows=One(Document(),"Pages");
            if(pageRows is not null)foreach(var page in pageRows.Elements()){Reference();if(page.Name!=OfdXml.Namespace+"Page"||!knownPages.Add(PageId((string?)page.Attribute("ID"))))throw new InvalidDataException("Invalid/duplicate declared document page ID.");}
            var usedPages=new HashSet<OfdId>();var parts=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in index.Elements())
            {Reference();if(row.Name!=OfdXml.Namespace+"Page")throw new NotSupportedException("Unknown annotation index child.");var id=PageId((string?)row.Attribute("PageID"));if(!knownPages.Contains(id)||!usedPages.Add(id))throw new InvalidDataException("Annotation page ID is missing from document or duplicated.");var file=One(row,"FileLoc")??throw new InvalidDataException("Missing annotation FileLoc.");var part=Resolve(PackagePath.Directory(indexPart),Location(file));if(!parts.Add(part))throw new NotSupportedException("Shared annotation part across page references is outside this subset.");result.Add(new(part,Xml(part,"PageAnnot")));}
            return annotationParts=Array.AsReadOnly(result.ToArray());
        }
        internal static OfdId PositiveId(string? value)
        {try{return OfdId.Parse(value??"");}catch(Exception e)when(e is FormatException or OverflowException or ArgumentException){throw new InvalidDataException("Archive association requires a positive uint ID.",e);}}
        private static OfdId PageId(string? value)=>PositiveId(value);
        internal IReadOnlyList<IReadOnlyCollection<string>> PageImageReferences()
        {
            var pages=One(Document(),"Pages");if(pages is null)return Array.Empty<IReadOnlyCollection<string>>();
            var result=new List<IReadOnlyCollection<string>>();var ids=new HashSet<OfdId>();var projections=new Dictionary<string,IReadOnlyCollection<string>>(StringComparer.Ordinal);
            foreach(var page in pages.Elements())
            {
                Reference();if(page.Name!=OfdXml.Namespace+"Page"||!ids.Add(PositiveId((string?)page.Attribute("ID"))))throw new InvalidDataException("Invalid or duplicate declared page identity.");
                var raw=(string?)page.Attribute("BaseLoc")??throw new InvalidDataException("Missing page BaseLoc.");var part=Resolve(PackagePath.Directory(DocumentPath()),raw);
                if(!projections.TryGetValue(part,out var projection))
                {
                    var root=Xml(part,"Page");var found=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var element in root.Descendants())if(element.Name==OfdXml.Namespace+"ImageObject"&&element.Attribute("ResourceID")is{}reference)
                    {if(reference.Value.Length>64)throw new NotSupportedException("Image ResourceID exceeds bounded64-character metadata scope.");found.Add(reference.Value);}
                    projection=Array.AsReadOnly(found.OrderBy(x=>x,StringComparer.Ordinal).ToArray());projections.Add(part,projection);
                }
                result.Add(projection);
            }
            return Array.AsReadOnly(result.ToArray());
        }
        internal IReadOnlyList<GraphicsPage> GraphicsPages()
        {
            if(graphicsPages is not null)return graphicsPages;var pages=One(Document(),"Pages");if(pages is null)return graphicsPages=Array.Empty<GraphicsPage>();
            var result=new List<GraphicsPage>();var ids=new HashSet<OfdId>();var cache=new Dictionary<string,GraphicsPage>(StringComparer.Ordinal);
            foreach(var page in pages.Elements())
            {
                Reference();if(page.Name!=OfdXml.Namespace+"Page"||!ids.Add(PositiveId((string?)page.Attribute("ID"))))throw new InvalidDataException("Invalid or duplicate declared page identity.");
                var part=Resolve(PackagePath.Directory(DocumentPath()),(string?)page.Attribute("BaseLoc")??throw new InvalidDataException("Missing page BaseLoc."));
                if(!cache.TryGetValue(part,out var projection))
                {
                    var root=Xml(part,"Page");var items=new List<GraphicsItem>();One(root,"Content");
                    void Objects(IEnumerable<XElement> children,int depth)
                    {
                        // XML depth/node limits were checked before this bounded semantic walk.
                        var stack=new Stack<(XElement Element,int Depth)>();foreach(var child in children.Reverse())stack.Push((child,depth));
                        while(stack.TryPop(out var entry))
                        {
                            Reference();var node=entry.Element;var name=node.Name.LocalName;var d=entry.Depth;
                            if(name=="PageBlock"){d++;items.Add(new(node,d));foreach(var child in node.Elements().Reverse())stack.Push((child,d));}
                            else if(name is "TextObject" or "ImageObject" or "PathObject" or "CompositeObject")items.Add(new(node,d));
                            else throw new NotSupportedException("Unknown physical graphics container/object; archive page traversal cannot silently skip it.");
                        }
                    }
                    foreach(var child in root.Elements())
                    {
                        if(child.Name.LocalName=="Content")foreach(var layer in child.Elements())
                        {Reference();if(layer.Name.LocalName!="Layer")throw new NotSupportedException("Archive Content requires explicit Layer containers.");Objects(layer.Elements(),0);}
                        else if(child.Name.LocalName is "TextObject" or "ImageObject" or "PathObject" or "CompositeObject" or "PageBlock")
                        Objects([child],0);
                        else if(child.Name.LocalName is not("Area" or "Template" or "PageRes" or "Actions"))throw new NotSupportedException("Unknown Page child outside bounded archive traversal.");
                    }
                    projection=new(part,Array.AsReadOnly(items.ToArray()));cache.Add(part,projection);
                }
                result.Add(projection);
            }
            return graphicsPages=Array.AsReadOnly(result.ToArray());
        }
        internal IReadOnlyList<Resource> Resources()
        {
            if(resources is not null)return resources;var common=One(Document(),"CommonData");var result=new List<Resource>();if(common is null)return resources=Array.Empty<Resource>();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var reference in common.Elements().Where(e=>e.Name==OfdXml.Namespace+"PublicRes"||e.Name==OfdXml.Namespace+"DocumentRes").OrderBy(e=>e.Name.LocalName=="PublicRes"?0:1))
            {
                var part=Resolve(PackagePath.Directory(DocumentPath()),Location(reference));if(!seen.Add(part))continue;var resource=Xml(part,"Res");var basis=PackagePath.Directory(part);var raw=(string?)resource.Attribute("BaseLoc");if(raw is not null){if(raw.Length>1024)throw new InvalidDataException("Resource BaseLoc length exceeded.");basis=raw=="/"?"":raw.Length==0?basis:Resolve(basis,raw.TrimEnd('/'));}result.Add(new(part,resource,basis));
            }
            return resources=Array.AsReadOnly(result.ToArray());
        }
    }
}
