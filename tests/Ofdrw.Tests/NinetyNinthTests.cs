using System.Xml.Linq;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class NinetyNinthTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Archive annotation getter defaults and untrimmed Boolean semantics match pinned source", Flags),
        ("Archive annotation checks only direct Appearance PageBlock presence", Blocks),
        ("Archive annotation index page identity and aliases refuse ambiguity", Associations),
        ("Archive missing late annotation metadata fails instead of upstream silent omission", Missing),
        ("Archive outline actions check top-level only and never execute external operations", Outlines),
        ("Archive annotation shared XML reference and issue budgets reject atomically", Budgets),
        ("Archive annotation inspection does not open page or appearance payloads", Opaque),
        ("Archive annotation DTD foreign namespace path and malformed roots refuse", BadXml)
    ];
    private static XElement E(string n,params object[] x)=>OfdXml.Element(n,x);
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or IOException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected bounded refusal");}
    private static OfdPackageBuilder Package(XElement? page=null,XElement? outlines=null,XElement? index=null,bool twoPages=false)
    {var d=E("Document",E("CommonData"),E("Pages",E("Page",new XAttribute("ID","1"),new XAttribute("BaseLoc","NEVER-OPEN.xml")),twoPages?E("Page",new XAttribute("ID","2"),new XAttribute("BaseLoc","ALSO-NEVER.xml")):null!),E("Annotations","Meta/Index.xml"));if(outlines is not null)d.Add(outlines);return new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),E("DocBody",E("DocInfo",E("DocID","archive99")),E("DocRoot","Doc/Document.xml"))))).AddXml("Doc/Document.xml",OfdXml.Document(d)).AddXml("Doc/Meta/Index.xml",OfdXml.Document(index??E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc","../Annots/A.xml"))))).AddXml("Doc/Annots/A.xml",OfdXml.Document(page??E("PageAnnot",E("Annot",new XAttribute("ID","10")))));}
    private static ArchivePreflightReport Check(OfdPackageBuilder b,ArchiveCheckLimits? limits=null){var m=new MemoryStream();b.Write(m);m.Position=0;using var r=OfdReader.Open(m,leaveOpen:false);return OfdArchivePreflight.Check(r,OfdArchivePreflight.SupportedRules.Where(id=>id is not "EXTERNAL_RESOURCE" and not "CLIP_AREA" and not "RESOURCE_PLACEMENT" and not "IMAGE_RESOURCE_REG" and not "TEXT_SIZE" and not "TEXT_HSCALE" and not "IMAGE_INTERPOLATE" and not "PAGEBLOCK_DEPTH" and not "REFERENCE_CLOSURE").ToArray(),limits);}
    private static ArchiveRuleResult Rule(ArchivePreflightReport r,string id="ANNOTATION")=>r.Rules.Single(x=>x.Rule==id);
    private static XElement Annot(string? readOnly=null,string? noZoom=null,string? noRotate=null,XElement? appearance=null)=>E("Annot",new XAttribute("ID","10"),readOnly is null?null!:new XAttribute("ReadOnly",readOnly),noZoom is null?null!:new XAttribute("NoZoom",noZoom),noRotate is null?null!:new XAttribute("NoRotate",noRotate),appearance!);
    private static void Flags(){foreach(var row in new(string? ReadOnly,string? Zoom,string? Rotate,int Warnings)[]{(null,null,null,2),("true","TRUE","True",0),(" \t","true","true",0),(" true ","true","true",1),("false","false","false",3),("1","true","true",1),("\u00a0","true","true",1)}){var r=Check(Package(E("PageAnnot",Annot(row.ReadOnly,row.Zoom,row.Rotate))));Eq(row.Warnings,Rule(r).Issues.Count);Eq(true,r.SelectedRulesPassed);Eq(false,r.FullConformanceChecked);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);}}
    private static void Blocks(){var r=Check(Package(E("PageAnnot",Annot("true","true","true",E("Appearance",E("PageBlock",E("PageBlock")))))));Eq(1,Rule(r).Issues.Count);r=Check(Package(E("PageAnnot",Annot("true","true","true",E("Appearance",E("Wrapper",E("PageBlock")))))));Eq(ArchiveRuleStatus.Passed,Rule(r).Status);}
    private static void Failed(OfdPackageBuilder b)=>Eq(ArchiveRuleStatus.Failed,Rule(Check(b)).Status);
    private static void Associations()
    {
        foreach(var id in new[]{"2","0","-1","no-id","4294967296"})
            Failed(Package(index:E("Annotations",E("Page",new XAttribute("PageID",id),E("FileLoc","../Annots/A.xml")))));
        foreach(var id in new[]{"1","01"})
            Failed(Package(index:E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc","../Annots/A.xml")),E("Page",new XAttribute("PageID",id),E("FileLoc","../Annots/A.xml")))));
        Failed(Package(index:E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc","../Annots/A.xml")),E("Page",new XAttribute("PageID","2"),E("FileLoc","../Annots/./A.xml"))),twoPages:true));
    }
    private static void Missing(){Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(index:E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc","missing.xml")))))).Status);var r=Check(Package(index:E("Annotations",E("Page",new XAttribute("PageID","1")))));Eq(false,r.EvaluationCompleted);Eq(false,r.SelectedRulesPassed);}
    private static XElement Outline(string op)=>E("OutlineElem",new XAttribute("Title","offline"),E("Actions",E("Action",new XAttribute("Event","CLICK"),E(op))));
    private static void Outlines(){foreach(var op in new[]{"URI","Launch","Sound","Unknown"})Eq(ArchiveRuleStatus.Violated,Rule(Check(Package(outlines:E("Outlines",Outline(op)))),"OUTLINE_ACTION").Status);Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(outlines:E("Outlines",Outline("Goto")))),"OUTLINE_ACTION").Status);var nested=E("OutlineElem",new XAttribute("Title","parent"),Outline("URI"));Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(outlines:E("Outlines",nested))),"OUTLINE_ACTION").Status);Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(outlines:E("Outlines",E("OutlineElem",E("Actions",E("Action")))))),"OUTLINE_ACTION").Status);}
    private static void Budgets(){var b=Package();var r=Check(b);Eq(4,r.Usage.XmlParts);Check(b,new(MaxXmlParts:4,MaxXmlBytes:r.Usage.XmlBytes,MaxXmlNodes:r.Usage.XmlNodes,MaxReferences:r.Usage.References));Refuse(()=>Check(b,new(MaxXmlParts:3)));Refuse(()=>Check(b,new(MaxXmlBytes:r.Usage.XmlBytes-1)));Refuse(()=>Check(b,new(MaxXmlNodes:r.Usage.XmlNodes-1)));Refuse(()=>Check(b,new(MaxReferences:r.Usage.References-1)));Refuse(()=>Check(Package(E("PageAnnot",Annot(),Annot())),new(MaxIssues:3)));}
    private static void Opaque(){var r=Check(Package(E("PageAnnot",Annot("true","true","true",E("Appearance",E("ImageObject",new XAttribute("ResourceID","999"),E("NeverOpen","file:///DO-NOT-READ.pfx")))))));Eq(ArchiveRuleStatus.Passed,Rule(r).Status);Eq(0,r.Usage.ImageParts);Eq(4,r.Usage.XmlParts);Eq(24,r.Rules.Count);Eq(0,r.NotImplementedRules.Count);}
    private static void BadXml()
    {
        Failed(Package(page:new XElement("PageAnnot")));
        foreach(var path in new[]{"../../../../escape.xml","https://invalid.example/no-access","../Annots/A.xml/../Index.xml"})
            Failed(Package(index:E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc",path)))));
        var p=Package(index:E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc","Dtd.xml"))))
            .AddPart("Doc/Meta/Dtd.xml",Encoding.UTF8.GetBytes("<!DOCTYPE PageAnnot [<!ENTITY e SYSTEM 'file:///DO-NOT-READ'>]><PageAnnot>&e;</PageAnnot>"));
        Failed(p);
        var nonXml=Package(index:E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc","Note.data"))))
            .AddXml("Doc/Meta/Note.data",OfdXml.Document(E("PageAnnot",Annot("true","true","true"))));
        Eq(ArchiveRuleStatus.Passed,Rule(Check(nonXml)).Status);
        var protectedXml=Package(index:E("Annotations",E("Page",new XAttribute("PageID","1"),E("FileLoc","Never.DER"))))
            .AddPart("Doc/Meta/Never.DER",Encoding.UTF8.GetBytes("NOT A KEY OR CERTIFICATE; DO NOT READ"));
        Failed(protectedXml);
    }
}
