using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class TextTraversalTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Text traversal preserves page and nested source order and skips only empty lists",Order),
        ("Text traversal filter matches Java trim and null receiver still scans",Filtering),
        ("Text traversal admits all page and extraction query budgets before receivers",Admission),
        ("Text traversal shares exact object code byte and zero remaining work budgets",Budgets),
        ("Text traversal callback and filter failure keep earlier delivery and reset guards",Failures),
        ("Text traversal blocks same-reader nested traversal and extraction from callbacks",Reentry),
        ("Text traversal late malformed page retains progress and visits without partial current page",LatePage),
        ("Text traversal preserves readonly signed document identity and rejects permissions",Scope)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static FixedDocumentBuilder Document(int count=3)
    {var d=new FixedDocumentBuilder(new("traversal143"),new(0,0,80,60));var f=d.AddFont("Source only");for(var n=0;n<count;n++){var p=d.AddPage();if(n!=1)p.AddBlock(b=>b.AddText(n==0?" A ":"中文",new(5,5,20,10),f,4,y:6));}return d;}
    static void Order()
    {
        var d=Document();var f=d.AddFont("Empty source");d.AddPage().AddText("",new(5,5,20,10),f,4,y:5);using var r=Open(d.BuildPackage());var received=new List<TextContentPage>();var result=r.TraversePageContent(received.Add);
        Eq(4,result.PageCount);Eq(3,result.NonemptyPages);Eq(3,result.DeliveredPages);Eq("1,3,4",string.Join(',',received.Select(p=>p.PageNumber)));Eq(" A |中文|",string.Join('|',received.SelectMany(p=>p.Items)));Eq(true,((IList<string>)received[0].Items).IsReadOnly);Eq(3,result.VisitedObjects);Eq(3,result.VisitedCodes);Eq(12,result.ReservedOutputBytes);
    }
    static void Filtering()
    {
        using var r=Open(Document().BuildPackage());var filterCalls=0;var pages=new List<int>();var result=r.TraversePageContent(p=>pages.Add(p.PageNumber),filter:(_,c)=>{filterCalls++;return c.Text=="中文"?"\t ":"\u3000";});Eq(2,filterCalls);Eq("1",string.Join(',',pages));Eq(1,result.NonemptyPages);Eq(1,result.DeliveredPages);
        using var scan=Open(Document().BuildPackage());var s=scan.TraversePageContent();Eq(2,s.NonemptyPages);Eq(0,s.DeliveredPages);Eq(3L,scan.TextTraversalUsage.PageVisits);
    }
    static void Admission()
    {
        using var r=Open(Document().BuildPackage());var calls=0;Refuse<InvalidDataException>(()=>r.TraversePageContent(_=>calls++,limits:new(MaxPages:2)));Eq(0,calls);Eq(0L,r.TextTraversalUsage.PageVisits);
        Refuse<ArgumentException>(()=>r.TraversePageContent(_=>calls++,limits:new(Extraction:new(MaxWork:0))));Eq(0,calls);
        using var q=Open(Document().BuildPackage());for(var i=0;i<126;i++)q.ExtractPageContent(2);Refuse<InvalidDataException>(()=>q.TraversePageContent(_=>calls++));Eq(0,calls);Eq(0L,q.TextTraversalUsage.PageVisits);
        using var huge=Open(Document(129).BuildPackage());Refuse<InvalidDataException>(()=>huge.TraversePageContent(_=>calls++));Eq(0,calls);
        using var capped=Open(Document(1).BuildPackage());var deliveries=0;for(var n=0;n<64;n++)capped.TraversePageContent(_=>deliveries++);Eq(64,deliveries);Refuse<InvalidDataException>(()=>capped.TraversePageContent(_=>deliveries++));Eq(64,deliveries);Eq(64L,capped.TextTraversalUsage.Traversals);
    }
    static void Budgets()
    {
        using var r=Open(Document().BuildPackage());var calls=0;Refuse<InvalidDataException>(()=>r.TraversePageContent(_=>calls++,limits:new(Extraction:new(MaxCodes:1))));Eq(1,calls);Eq(3L,r.TextTraversalUsage.PageVisits);Eq(1L,r.TextTraversalUsage.Codes);
        var d=new FixedDocumentBuilder(new("zero-work143"),new(0,0,80,60));var f=d.AddFont("Source only");d.AddPage().AddText("",new(0,0,10,10),f,2,y:2);d.AddPage();using var exact=Open(d.BuildPackage());var result=exact.TraversePageContent(limits:new(Extraction:new(MaxWork:2,MaxOutputBytes:1,MaxCodes:1,MaxObjects:1)));Eq(2,result.PageCount);Eq(2L,result.Work);Eq(1,result.ReservedOutputBytes);
        Refuse<ArgumentException>(()=>exact.ExtractPageContent(2,limits:new(MaxWork:0)));
        using var bytes=Open(Document().BuildPackage());calls=0;Refuse<InvalidDataException>(()=>bytes.TraversePageContent(_=>calls++,limits:new(Extraction:new(MaxOutputBytes:4))));Eq(1,calls);Eq(4L,bytes.TextTraversalUsage.ReservedOutputBytes);
    }
    static void Failures()
    {
        using var r=Open(Document().BuildPackage());var pages=new List<int>();Refuse<InvalidOperationException>(()=>r.TraversePageContent(p=>{pages.Add(p.PageNumber);throw new InvalidOperationException("receiver failure");}));Eq("1",string.Join(',',pages));Eq(1L,r.TextTraversalUsage.Deliveries);Eq(1L,r.TextTraversalUsage.PageVisits);Eq(3,r.TraversePageContent().PageCount);
        using var bad=Open(Document().BuildPackage());var calls=0;Refuse<InvalidOperationException>(()=>bad.TraversePageContent(_=>calls++,filter:(_,c)=>c.Text=="中文"?throw new InvalidOperationException("filter failure"):c.Text));Eq(1,calls);Eq(3L,bad.TextTraversalUsage.PageVisits);Eq(2L,bad.TextTraversalUsage.Codes);Eq(3,bad.TraversePageContent().PageCount);
    }
    static void Reentry()
    {
        using var r=Open(Document().BuildPackage());Refuse<InvalidOperationException>(()=>r.TraversePageContent(_=>r.TraversePageContent()));Eq(3,r.TraversePageContent().PageCount);
        Refuse<InvalidOperationException>(()=>r.TraversePageContent(_=>r.ExtractPageContent(1)));Eq(3,r.TraversePageContent().PageCount);
        Refuse<InvalidOperationException>(()=>r.ExtractPageContent(1,(_,c)=>{r.TraversePageContent();return c.Text;}));Eq(3,r.TraversePageContent().PageCount);
        using var disposed=Open(Document().BuildPackage());Refuse<ObjectDisposedException>(()=>disposed.TraversePageContent(_=>disposed.Dispose()));
    }
    static void LatePage()
    {
        using var good=Open(Document().BuildPackage());var p=new OfdPackageBuilder();foreach(var path in good.Parts){if(path==good.GetPagePath(3)){var xml=good.ReadXmlPart(path);xml.Descendants(OfdXml.Namespace+"TextObject").First().SetAttributeValue("CharDirection","45");p.AddXml(path,xml);}else p.AddPart(path,good.ReadPart(path));}
        using var bad=Open(p);var seen=new List<int>();Refuse<NotSupportedException>(()=>bad.TraversePageContent(x=>seen.Add(x.PageNumber)));Eq("1",string.Join(',',seen));Eq(3L,bad.TextTraversalUsage.PageVisits);Eq(1L,bad.TextTraversalUsage.Deliveries);Eq(1L,bad.TextTraversalUsage.Codes);
    }
    static void Scope()
    {
        using var source=Open(Document().BuildPackage());var p=new OfdPackageBuilder();foreach(var path in source.Parts){if(path=="OFD.xml"){var xml=source.ReadXmlPart(path);var body=xml.Root!.Element(OfdXml.Namespace+"DocBody")!;body.Add(OfdXml.Element("Signatures","must-not-follow"));var alias=new XElement(body);alias.Element(OfdXml.Namespace+"DocInfo")!.Element(OfdXml.Namespace+"DocID")!.Value="alias143";xml.Root.Add(alias);p.AddXml(path,xml);}else p.AddPart(path,source.ReadPart(path));}
        using var signed=Open(p);var delivered=new List<TextContentPage>();Eq(2,signed.TraversePageContent(delivered.Add,documentIndex:1).DeliveredPages);Eq(true,delivered.All(p=>p.DocumentIndex==1));
        using var restricted=Open(new Ofdrw.Tool.OfdPermissionsEditor(source).Build(new(export:false)));var calls=0;Refuse<NotSupportedException>(()=>restricted.TraversePageContent(_=>calls++));Eq(0,calls);
    }
}
