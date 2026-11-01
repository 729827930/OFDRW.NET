using System.Runtime.ExceptionServices;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public enum ArchiveIssueSeverity { Error, Warn, Info }
public enum ArchiveRuleStatus { Passed, Warning, Violated, Failed, Skipped }
public sealed record ArchiveIssue(string Rule, ArchiveIssueSeverity Severity, string Description, string? Location, string? Actual, string? Expected);
public sealed record ArchiveRuleResult(string Rule, string Scope, ArchiveRuleStatus Status, IReadOnlyList<ArchiveIssue> Issues);
public sealed record ArchiveCheckUsage(int XmlParts, long XmlBytes, int XmlNodes, int References, int Issues);
public sealed record ArchiveCheckLimits(int MaxXmlParts=256,long MaxXmlPartBytes=2*1024*1024,long MaxXmlBytes=16*1024*1024,int MaxXmlNodes=100000,int MaxXmlDepth=64,int MaxReferences=4096,int MaxIssues=256);
public sealed record ArchivePreflightReport(string Scope, bool FullConformanceChecked, bool EvaluationCompleted, bool SelectedRulesPassed,
    string CryptographicSignatureStatus, IReadOnlyList<ArchiveRuleResult> Rules, IReadOnlyList<string> NotImplementedRules, ArchiveCheckUsage Usage);

/// <summary>Read-only, bounded subset of pinned OFDRW archive rules. Passing is NOT an
/// OFD-A certificate, font/subsetting/content validation, repair, or signature verdict.</summary>
public static class OfdArchivePreflight
{
    private static readonly (string Id,string Scope)[] Implemented =
    [
        ("DOC_TYPE", "OFD.xml DocType exactly OFD-A; not schema/version validation"),
        ("SINGLE_DOC", "OFD.xml direct DocBody count; one default document"),
        ("PERMISSION", "Default Document Permissions presence only; WARN"),
        ("EXTENSION", "Default Document Extensions presence only; WARN; target not opened"),
        ("NON_GOTO_ACTION", "Default Document Actions only; Page/outline/object actions not inspected"),
        ("AUDIO_VIDEO", "Default CommonData PublicRes/DocumentRes declarations only; payloads not opened"),
        ("FONT_SUBSET", "Default common resources FontFile presence/existence only; NO subsetting, font validity, CRC or rights verdict"),
        ("ATTACHMENT", "Default attachment index Format TXT/XML only; payload, CRC and content not inspected")
    ];
    private static readonly string[] Deferred = ["EXTERNAL_RESOURCE","OUTLINE_ACTION","COLOR_SPACE","IMAGE_FORMAT","IMAGE_EXTENSION","RESOURCE_PLACEMENT","IMAGE_RESOURCE_REG","COLOR_PROFILE","TEXT_HSCALE","PAGEBLOCK_DEPTH","CLIP_AREA","ANNOTATION","SIGNATURE","IMAGE_INTERPOLATE","TEXT_SIZE"];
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
        {if(requested.Count is <1 or >8)throw new ArgumentOutOfRangeException(nameof(requested));foreach(var id in requested)if(id is null||!Implemented.Any(r=>r.Id==id)||!selected.Add(id))throw new ArgumentException("Unknown, duplicate or non-exact archive rule.",nameof(requested));}
        var root=c.Xml("OFD.xml","OFD");var bodies=root.Elements(OfdXml.Namespace+"DocBody").ToArray();if(bodies.Length is <1 or >64)throw new InvalidDataException("Archive preflight requires1..64 declared document bodies.");
        if(bodies.Any(b=>b.Elements().Any(e=>e.Name.LocalName=="Signatures")))throw new NotSupportedException("This archive subset does not inspect signed input or its signature payloads.");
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
                    case "FONT_SUBSET":
                        foreach(var resource in c.Resources())foreach(var font in c.Items(resource.Root,"Fonts","Font"))
                        {
                            c.Reference();var file=c.One(font,"FontFile");if(file is null||string.IsNullOrWhiteSpace(file.Value)){Issue(ArchiveIssueSeverity.Error,"FontFile declaration is missing.",resource.Part,"missing","embedded file presence");continue;}
                            var path=c.Resolve(resource.Base,c.Location(file));if(!c.Parts.Contains(path))Issue(ArchiveIssueSeverity.Error,"Declared FontFile package part does not exist.",path,"missing","existing package part");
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
            var state=failed?ArchiveRuleStatus.Failed:issues.Any(i=>i.Severity==ArchiveIssueSeverity.Error)?ArchiveRuleStatus.Violated:issues.Count>0?ArchiveRuleStatus.Warning:ArchiveRuleStatus.Passed;
            results.Add(new(rule.Id,rule.Scope,state,Array.AsReadOnly(issues.ToArray())));
        }
        var completed=results.All(r=>r.Status!=ArchiveRuleStatus.Failed);var passed=completed&&results.All(r=>r.Status is not(ArchiveRuleStatus.Violated or ArchiveRuleStatus.Failed));
        return new("PARTIAL pinned OFDRW metadata-rule preflight only; not full GB/T42133 compliance, self-containment, conversion, repair or authentication.",false,completed,passed,"NOT_VERIFIED",Array.AsReadOnly(results.ToArray()),Array.AsReadOnly(Deferred.ToArray()),c.Usage);
    }
    private static string? Short(string? value,int length)=>value is null?null:value.Length<=length?value:value[..length];

    private sealed record Resource(string Part,XElement Root,string Base);
    private sealed class Context
    {
        private readonly Func<string,long> length;private readonly Func<string,long,byte[]> read;private readonly ArchiveCheckLimits limits;
        private readonly Dictionary<string,XElement> xml=new(StringComparer.Ordinal);private readonly Dictionary<string,ExceptionDispatchInfo> errors=new(StringComparer.Ordinal);
        private long bytes;private int nodes,references,issues;private string? documentPath;private XElement? document;private IReadOnlyList<Resource>? resources;
        internal HashSet<string> Parts {get;}
        internal ArchiveCheckUsage Usage=>new(xml.Count+errors.Count,bytes,nodes,references,issues);
        internal Context(Func<string,long> length,Func<string,long,byte[]> read,IReadOnlyList<string> parts,ArchiveCheckLimits limits)
        {
            if(limits.MaxXmlParts is <1 or >512||limits.MaxXmlPartBytes is <1 or >4*1024*1024||limits.MaxXmlBytes is <1 or >32*1024*1024||limits.MaxXmlNodes is <1 or >200000||limits.MaxXmlDepth is <1 or >128||limits.MaxReferences is <1 or >8192||limits.MaxIssues is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(limits));this.length=length;this.read=read;this.limits=limits;Parts=new(parts,StringComparer.Ordinal);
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
                    if(!part.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Archive metadata reads XML-named parts only.");var n=length(part);if(n>limits.MaxXmlPartBytes||n>limits.MaxXmlBytes-bytes)throw new LimitException("Archive XML byte budget exceeded.");bytes+=n;using var input=new MemoryStream(read(part,limits.MaxXmlPartBytes),false);var parsed=OfdXml.Load(input,limits.MaxXmlPartBytes,limits.MaxXmlDepth);result=parsed.Root??throw new InvalidDataException("Missing archive XML root.");
                    if(result.DescendantsAndSelf().Any(e=>e.Name.Namespace!=OfdXml.Namespace))throw new NotSupportedException("Archive subset requires canonical2016 element namespaces without normalization.");if(nodes>=limits.MaxXmlNodes)throw new LimitException("Archive XML node budget exceeded.");CompositeXmlCost cost;try{cost=XmlSnapshot.Measure(result,limits.MaxXmlNodes-nodes,limits.MaxXmlPartBytes,limits.MaxXmlDepth);}catch(InvalidDataException e){throw new LimitException("Archive XML structural budget exceeded: "+e.Message);}nodes+=cost.Nodes;xml.Add(part,result);
                }
                catch(LimitException){throw;}
                catch(Exception e)when(e is InvalidDataException or IOException or XmlException or NotSupportedException or ArgumentException){errors.Add(part,ExceptionDispatchInfo.Capture(e));throw;}
            }
            if(result.Name!=OfdXml.Namespace+rootName)throw new InvalidDataException("Unexpected metadata root for archive rule: "+rootName);return result;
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
