using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;

internal static class SeventyEighthTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Permissions pinned Java boolean and Copies defaults lexical semantics are bounded",Lexical),
        ("Permissions XML snapshots preserve presence and remain immutable",Snapshots),
        ("Permissions strict local dates reject rollover timezone fractions and reversed periods",Dates),
        ("Permissions duplicate foreign unknown mixed Unicode and XML budgets refuse",Malformed),
        ("Permissions fixed writer reader empty and all true statements roundtrip",Writer),
        ("Permissions unrestricted rendering PDF page edits rotation merge preserve declaration",Transforms),
        ("Permissions every restriction and any period refuses bounded transformations atomically",Restrictions),
        ("Permissions declaration editing cannot clear or loosen restrictions and preserves payloads",DeclarationEditor)
    ];
    static XElement E(string name,params object[]v)=>OfdXml.Element(name,v);
    static OfdPermissions P(params object[]v)=>OfdPermissions.Parse(E("Permissions",v));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Same(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
    static OfdReader Open(OfdPackageBuilder b){var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,leaveOpen:false);}
    static OfdReader Source(OfdPermissions? value=null)
    {var f=new FixedDocumentBuilder(new("owned-permissions78"),new(0,0,30,30)){Permissions=value};f.AddPage();return Open(f.BuildPackage());}
    static string Shape(XElement e){var c=new XElement(e);c.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration).Remove();return c.ToString(SaveOptions.DisableFormatting);}
    static void Lexical()
    {
        foreach(var text in new[]{""," ","\t\r\n","true","TRUE"}){Eq(true,P(E("Edit",text)).Edit);Eq(true,P(E("Print",new XAttribute("Printable",text))).Print!.Printable);}
        foreach(var text in new[]{"false","FALSE","1","0"," true ","\u00a0","junk"})Eq(false,P(E("Export",text)).Export);
        foreach(var text in new[]{"١٢","１２","१२","1٢３"})Eq(text=="1٢３"?123:12,P(E("Print",new XAttribute("Copies",text))).Print!.Copies);
        Eq(int.MinValue,P(E("Print",new XAttribute("Copies","-٢١٤٧٤٨٣٦٤٨"))).Print!.Copies);
        Eq(-1,P(E("Print")).Print!.Copies);Eq(-1,P(E("Print",new XAttribute("Copies"," "))).Print!.Copies);Eq(-2,P(E("Print",new XAttribute("Copies","-2"))).Print!.Copies);Eq(1,P(E("Print",new XAttribute("Copies","+1"))).Print!.Copies);
        foreach(var text in new[]{" 1 ","2147483648","1.0","\u00a0","𝟙","−1"})Refuse(()=>P(E("Print",new XAttribute("Copies",text))));
    }
    static void Snapshots()
    {var xml=E("Permissions",new XComment("owned"),E("Edit","TRUE"),E("Print",new XAttribute("Printable","true"),new XAttribute("Copies","-2")));var expected=Shape(xml);var p=OfdPermissions.Parse(xml);xml.Element(OfdXml.Namespace+"Edit")!.Value="false";Eq(true,p.Edit);Eq(expected,Shape(p.ToXml()));p.ToXml().RemoveNodes();Eq(expected,Shape(p.ToXml()));}
    static void Dates()
    {
        var p=P(E("ValidPeriod",new XAttribute("StartDate","2024-02-29T12:34:56")));Eq(DateTimeKind.Unspecified,p.ValidPeriod!.StartDate!.Value.Kind);Eq(false,p.IsUnrestricted);Eq(false,P(E("ValidPeriod")).IsUnrestricted);
        foreach(var value in new[]{"2023-02-29T00:00:00","2024-01-01T24:00:00","2024-01-01T00:00:00Z","2024-01-01T00:00:00.1","2024-1-1T00:00:00"})Refuse(()=>P(E("ValidPeriod",new XAttribute("StartDate",value))));
        Refuse(()=>P(E("ValidPeriod",new XAttribute("StartDate","2025-01-01T00:00:00"),new XAttribute("EndDate","2024-01-01T00:00:00"))));Refuse(()=>new OfdPermissions(validPeriod:new(DateTime.UtcNow)));
    }
    static void Malformed()
    {
        foreach(var x in new[]{E("Permissions",E("Edit","true"),E("Edit","false")),E("Permissions",new XAttribute("Unexpected",1)),E("Permissions",E("Edit",E("Nested"))),E("Permissions","mixed"),new XElement("Permissions"),E("Permissions",E("Print","mixed")),E("Permissions",E("Print",new XAttribute("Copies","1"),new XAttribute("Other","x")))})Refuse(()=>OfdPermissions.Parse(x));
        Refuse(()=>P(E("Edit",new string('x',8193))));Refuse(()=>P(Enumerable.Range(0,65).Select(_=>(object)new XComment("x")).ToArray()));Refuse(()=>P(E("Edit","\ud800")));
        using var source=Source();var model=source.GetDocument().ToXml();model.Root!.Add(E("Permissions"),E("Permissions"));Refuse(()=>OfdDocument.Parse(model));
    }
    static void Writer(){using var absent=Source();Eq(true,absent.GetPermissions()==null);using var empty=Source(new());Eq(true,empty.GetPermissions()!.IsUnrestricted);Eq(1,empty.GetPageCount());var original=new OfdDocument(0,new(0,0,30,30),[new(new(1),"page.xml")]){Permissions=new(print:new(true,-5))};Eq(-5,OfdDocument.Parse(original.ToXml()).Permissions!.Print!.Copies);}
    static void Transforms()
    {
        var p=P(E("Export","TRUE"),E("Print",new XAttribute("Copies","-2")));using var a=Source(p);using var no=Source();Same(PageRasterizer.Render(no,1,30,30),PageRasterizer.Render(a,1,30,30));var pdf=Encoding.Latin1.GetString(PdfExporter.Build(a));Eq(true,pdf.Contains("/OfdPermissions0"));Eq(false,pdf.Contains("/Encrypt"));using var edited=Open(new OfdEditor(a,modificationDate:new(2026,10,31)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(2,edited.GetPageCount());Eq(Shape(p.ToXml()),Shape(edited.GetPermissions()!.ToXml()));using var merged=Open(OfdMerger.Build([new(no),new(a)]));Eq(Shape(p.ToXml()),Shape(merged.GetPermissions()!.ToXml()));
        using var attached=Open(new OfdAttachmentEditor(a).Build());Eq(Shape(p.ToXml()),Shape(attached.GetPermissions()!.ToXml()));using var nav=Open(new OfdNavigationEditor(a).Clear().Build());Eq(Shape(p.ToXml()),Shape(nav.GetPermissions()!.ToXml()));
    }
    static void Restrictions()
    {
        OfdPermissions[] ps=[new(edit:false),new(annot:false),new(export:false),new(signature:false),new(watermark:false),new(printScreen:false),new(print:new(false)),new(print:new(true,0)),new(print:new(true,2)),new(validPeriod:new()),new(validPeriod:new(new DateTime(2020,1,1)))];
        foreach(var p in ps)
        {
            using var r=Source(p);Eq(false,r.GetPermissions()!.IsUnrestricted);Refuse(()=>PageRasterizer.Render(r,1,30,30));using var sentinel=new MemoryStream();sentinel.WriteByte(77);Refuse(()=>PdfExporter.Write(r,sentinel));Eq(1L,sentinel.Length);Refuse(()=>OfdMerger.Build([new(r)]));Refuse(()=>new OfdEditor(r));Refuse(()=>new OfdAnnotationEditor(r,new(2026,10,31)));Refuse(()=>new OfdAttachmentEditor(r));Refuse(()=>new OfdNavigationEditor(r));Refuse(()=>new OfdPermissionsEditor(r));Refuse(()=>r.GetPageTextInRegion(1,new(0,0,30,30)));
        }
    }
    static void DeclarationEditor()
    {
        using var r=Source();var editor=new OfdPermissionsEditor(r);var value=new OfdPermissions(edit:false);using var restricted=Open(editor.Build(value));Eq(false,restricted.GetPermissions()!.Edit);foreach(var part in r.Parts.Where(p=>p!=r.GetDocumentPath()))Same(r.ReadPart(part),restricted.ReadPart(part));Refuse(()=>new OfdPermissionsEditor(restricted));using var unrestricted=Source(new());using var cleared=Open(new OfdPermissionsEditor(unrestricted).Build(null));Eq(true,cleared.GetPermissions()==null);
        Refuse(()=>new OfdPermissionsEditor(r,new(MaxParts:1)));Refuse(()=>new OfdPermissionsEditor(r,new(MaxInputBytes:1)));using var a=new MemoryStream();using var b=new MemoryStream();editor.Build(value).Write(a);editor.Build(value).Write(b);Same(a.ToArray(),b.ToArray());
    }
}
