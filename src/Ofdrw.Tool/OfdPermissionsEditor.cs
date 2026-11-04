using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public sealed record PermissionEditLimits(int MaxParts=10000,long MaxOutputBytes=64*1024*1024,long MaxInputBytes=64*1024*1024);

/// <summary>Set a declaration on an unsigned unrestricted input, into a NEW package.
/// Never clears or relaxes an existing restricted statement. No resource/page IDs change.
/// Permissions are unencrypted document metadata, not access control.</summary>
public sealed class OfdPermissionsEditor
{
    private readonly OfdReader reader;
    private readonly PermissionEditLimits limits;
    private readonly string documentPath;
    public OfdPermissionsEditor(OfdReader reader,PermissionEditLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;this.limits=limits??new();
        reader.RequireNoEntryManifestForEditing();
        if(this.limits.MaxParts is <1 or >10000||this.limits.MaxOutputBytes is <1 or >64*1024*1024||this.limits.MaxInputBytes is <1 or >64*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(reader.Root.Documents.Count!=1||reader.Root.Version is not("1.0"or"1.1"or"1.2")||reader.Root.DocType!="OFD"||reader.Root.Documents.Any(d=>d.Signatures!=null))throw new NotSupportedException("Permission declaration editing requires one supported unsigned document; signed or multi-document input refuses.");
        var packageRoot=Canonical("OFD.xml").Root!;
        if(packageRoot.Descendants().Any(e=>e.Name.LocalName=="Signatures"))throw new NotSupportedException("Permission declaration editing refuses all declared signature markers.");
        reader.RequireUnrestrictedPermissions(0,"Permission declaration editing");documentPath=reader.GetDocumentPath();
        var root=Canonical(documentPath).Root!;
        if(root.Attributes().Any(a=>!a.IsNamespaceDeclaration)||root.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("CommonData"or"Permissions"or"VPreferences"or"Pages"or"Outlines"or"Bookmarks"or"Annotations"or"Attachments")))throw new NotSupportedException("Unsupported document semantics for permission declaration editing.");
        if(reader.GetAttachments().Any(a=>a.PartPath==documentPath))throw new NotSupportedException("Permission declaration editing refuses an attachment alias of Document.xml.");
        if(reader.Parts.Count>this.limits.MaxParts||reader.Parts.Sum(reader.GetPartLength)>Math.Min(this.limits.MaxInputBytes,this.limits.MaxOutputBytes))throw new InvalidDataException("Permission declaration source part/byte budget exceeded.");
    }
    private XDocument Canonical(string path)
    {using var input=new MemoryStream(reader.ReadPart(path),false);var xml=OfdXml.Load(input);if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Permission declaration editing requires canonical2016 XML parts.");return xml;}
    public OfdPackageBuilder Build(OfdPermissions? value)
    {
        reader.RequireUnrestrictedPermissions(0,"Permission declaration editing");var xml=Canonical(documentPath);var root=xml.Root!;var old=root.Element(OfdXml.Namespace+"Permissions");
        if(old!=null){if(value==null)old.Remove();else old.ReplaceWith(value.ToXml());}
        else if(value!=null)root.RequireElement("CommonData").AddAfterSelf(value.ToXml());
        var result=new OfdPackageBuilder();long bytes=0;
        foreach(var part in reader.Parts)
        {
            var data=part==documentPath?OfdXml.Serialize(xml):reader.ReadPart(part,limits.MaxOutputBytes-bytes);
            if(data.LongLength>limits.MaxOutputBytes-bytes)throw new InvalidDataException("Permission declaration output byte budget exceeded.");bytes+=data.LongLength;result.AddPart(part,data);
        }
        return result;
    }
}
