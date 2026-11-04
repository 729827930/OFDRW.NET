using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Explicit whole navigation replacement/clear in one unsigned canonical document.
/// Passive custom XML declarations and other parts are preserved; their application semantics are not interpreted.</summary>
public sealed class OfdNavigationEditor
{
    private readonly OfdReader reader;private OfdNavigation navigation;private long work;private int operations;
    public OfdNavigation Navigation=>navigation;
    public OfdNavigationEditor(OfdReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;
        reader.RequireNoEntryManifestForEditing();
        if(reader.Root.Documents.Count!=1||reader.Root.DocType!="OFD"||reader.Root.Version is not("1.0"or"1.1"or"1.2"))throw new NotSupportedException("Navigation editing requires one supported document body.");
        var root=Canonical("OFD.xml").Root!;if(root.Descendants().Any(e=>e.Name.LocalName=="Signatures"))throw new NotSupportedException("Navigation editing refuses declared signatures.");
        if(root.Elements().Any(e=>e.Name!=OfdXml.Namespace+"DocBody")||root.Elements().Single().Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("DocInfo"or"DocRoot")))throw new NotSupportedException("Unsupported OFD root structure for navigation editing.");
        reader.RequireUnrestrictedPermissions(0,"Navigation editing");var document=Canonical(reader.GetDocumentPath()).Root!;
        if(document.Attributes().Any(a=>!a.IsNamespaceDeclaration)||document.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("CommonData"or"Permissions"or"VPreferences"or"Pages"or"Outlines"or"Bookmarks"or"Annotations"or"Attachments"or"CustomTags")))throw new NotSupportedException("Navigation editing refuses unported document permissions/actions/extensions.");
        foreach(var name in new[]{"CommonData","Permissions","VPreferences","Pages","Outlines","Bookmarks","Annotations","Attachments","CustomTags"})if(document.Elements(OfdXml.Namespace+name).Skip(1).Any())throw new InvalidDataException("Duplicate navigation editor document child: "+name);
        foreach(var name in new[]{"DocInfo","DocRoot"})if(root.Elements().Single().Elements(OfdXml.Namespace+name).Count()!=1)throw new InvalidDataException("Ambiguous navigation editor document body.");
        navigation=reader.GetNavigation();if(reader.Parts.Sum(reader.GetPartLength)>64*1024*1024)throw new InvalidDataException("Navigation editor source exceeds64MiB.");
        // Active Document.xml is rewritten; retaining it as an attachment payload would silently change its bytes.
        if(reader.GetAttachments().Any(a=>a.PartPath==reader.GetDocumentPath()))throw new NotSupportedException("Navigation editing cannot preserve an attachment aliased to active Document.xml.");
        // Rewriting Document.xml must not silently change an aliased opaque business payload/schema.
        if(reader.GetCustomTags().Any(t=>t.PartPath==reader.GetDocumentPath()||t.SchemaPartPath==reader.GetDocumentPath()))throw new NotSupportedException("Navigation editing refuses custom XML payload/schema aliases of active Document.xml.");
    }
    private XDocument Canonical(string path){using var bytes=new MemoryStream(reader.ReadPart(path),false);var xml=OfdXml.Load(bytes);if(xml.Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Navigation editing requires canonical2016 XML.");return xml;}
    private void Charge(long amount){if(operations>=1024||amount>128*1024*1024-work)throw new InvalidDataException("Navigation editor operation/input-work limit exceeded.");operations++;work+=amount;}
    public OfdNavigationEditor Set(OfdNavigation value)
    {ArgumentNullException.ThrowIfNull(value);Charge(value.ToElements().Sum(e=>(long)e.ToString(SaveOptions.DisableFormatting).Length));reader.ValidateNavigation(value);navigation=value;return this;}
    public OfdNavigationEditor Clear()=>Set(OfdNavigation.Empty);
    public OfdPackageBuilder Build()
    {
        reader.ValidateNavigation(navigation);var document=Canonical(reader.GetDocumentPath());document.Root!.Elements(OfdXml.Namespace+"Outlines").Remove();document.Root.Elements(OfdXml.Namespace+"Bookmarks").Remove();var anchor=document.Root.Elements().FirstOrDefault(e=>e.Name==OfdXml.Namespace+"Annotations"||e.Name==OfdXml.Namespace+"Attachments"||e.Name==OfdXml.Namespace+"CustomTags");if(anchor==null)document.Root.Add(navigation.ToElements());else anchor.AddBeforeSelf(navigation.ToElements());
        Charge(reader.Parts.Sum(reader.GetPartLength));var output=new OfdPackageBuilder();long bytes=0;
        foreach(var part in reader.Parts){var data=part==reader.GetDocumentPath()?OfdXml.Serialize(document):reader.ReadPart(part,64*1024*1024-bytes);bytes+=data.LongLength;if(bytes>64*1024*1024)throw new InvalidDataException("Navigation output exceeds64MiB.");output.AddPart(part,data);}
        using var stream=new MemoryStream();output.Write(stream);stream.Position=0;using var fresh=OfdReader.Open(stream);_=fresh.GetNavigation();_=fresh.GetCustomTags();fresh.ValidateAllLinks();return output;
    }
}
