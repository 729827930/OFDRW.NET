using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class SixtiethTests
{
    internal static readonly (string Name,Action Run)[] Cases=
    [
        ("document business metadata preserves exact ordered XML values and first-name lookup",Roundtrip),
        ("document metadata distinguishes omitted empty collections and empty scalar text",Empty),
        ("document metadata init snapshots with clones cannot mutate prior values",Snapshots),
        ("document metadata rejects duplicate structures unknown markup and malformed Unicode",Malformed),
        ("document metadata list individual and aggregate UTF16 bounds remain explicit",Budgets),
        ("CJK document metadata survives page rotation and explicit-policy merge",Workflow),
        ("document metadata fingerprint covers values and default merge refuses implicit loss",Identity)
    ];
    private static DocumentInfo Info()=>new("owned-metadata60",Title:"中文元数据",Creator:"OFDRW.NET owned test",CreationDate:new(2026,10,30))
    {Subject=" 主题 & <topic> 𠀀 ",Abstract="摘要\r\n 第二行\r ",Keywords=["  中文  ","重复","重复","a,b","\u00a0","𠀀"],CustomData=[new("x"," first "),new("x","second"),new("X","THIRD"),new("空",""),new("对象","<plain> & 𠀀\r\n")]};
    private static XDocument Xml(DocumentInfo info)=>new OfdRoot([new(info,"Doc_0/Document.xml")]).ToXml();
    private static DocumentInfo Parsed(DocumentInfo info)=>OfdRoot.Parse(OfdXml.Parse(Encoding.UTF8.GetString(OfdXml.Serialize(Xml(info))))).Documents[0].Info;
    private static void Roundtrip()
    {
        var source=Info();var result=Parsed(source);Eq(source.Subject,result.Subject);Eq(source.Abstract,result.Abstract);Eq(true,source.Keywords!.SequenceEqual(result.Keywords!));Eq(true,source.CustomData!.SequenceEqual(result.CustomData!));Eq(" first ",result.GetCustomDataValue("x"));Eq("THIRD",result.GetCustomDataValue("X"));Eq<string?>(null,result.GetCustomDataValue("absent"));
        Eq(6,Xml(result).Descendants(OfdXml.Namespace+"Keyword").Count());Eq(5,Xml(result).Descendants(OfdXml.Namespace+"CustomData").Count());
    }
    private static void Empty()
    {
        var absent=Parsed(new("empty"));Eq<IReadOnlyList<string>?>(null,absent.Keywords);Eq<IReadOnlyList<DocumentCustomData>?>(null,absent.CustomData);
        var present=Parsed(new("empty"){Subject="",Abstract="",Keywords=[],CustomData=[]});Eq("",present.Subject);Eq("",present.Abstract);Eq(0,present.Keywords!.Count);Eq(0,present.CustomData!.Count);Eq(true,DocumentMetadata.HasExtended(present));
        Eq(false,DocumentMetadata.HasExtended(absent));Eq(1,Xml(present).Descendants(OfdXml.Namespace+"Keywords").Count());
    }
    private static void Snapshots()
    {
        var words=new List<string>{"A"};var custom=new List<DocumentCustomData>{new("x","one")};var info=new DocumentInfo("snap"){Keywords=words,CustomData=custom};words[0]="B";custom[0]=new("x","two");Eq("A",info.Keywords![0]);Eq("one",info.GetCustomDataValue("x"));
        Throws(()=>((IList<string>)info.Keywords)[0]="changed");Throws(()=>((IList<DocumentCustomData>)info.CustomData!)[0]=new("x","changed"));var clone=info with{Subject="new"};Eq("A",clone.Keywords[0]);Throws(()=>{_=info with{Keywords=["ok",null!]};});Eq("A",info.Keywords[0]);
    }
    private static void Malformed()
    {
        Action<XElement>[] edits=[e=>e.Add("\u00a0"),e=>e.Add(OfdXml.Element("Subject","again")),e=>e.Element(OfdXml.Namespace+"Abstract")!.Add(OfdXml.Element("b","nested")),e=>e.Element(OfdXml.Namespace+"Keywords")!.Add(OfdXml.Element("Unknown","x")),e=>e.Element(OfdXml.Namespace+"CustomDatas")!.Elements().First().Attribute("Name")!.Remove(),e=>e.Element(OfdXml.Namespace+"Keywords")!.Add(new XAttribute("foreign","x")),e=>e.Element(OfdXml.Namespace+"Keywords")!.Add("mixed text")];
        foreach(var edit in edits){var xml=Xml(Info());edit(xml.Descendants(OfdXml.Namespace+"DocInfo").Single());Throws(()=>OfdRoot.Parse(xml));}
        foreach(var bad in new[]{"\ud800","\udfff","a\0b"}){Throws(()=>Xml(Info()with{Subject=bad}));Throws(()=>{_=Info()with{Keywords=[bad]};});Throws(()=>{_=Info()with{CustomData=[new("n",bad)]};});}
    }
    private static void Budgets()
    {
        Throws(()=>{_=Info()with{Keywords=Enumerable.Repeat("x",129).ToArray()};});Throws(()=>{_=Info()with{CustomData=Enumerable.Repeat(new DocumentCustomData("n","x"),65).ToArray()};});Throws(()=>{_=Info()with{CustomData=[new(" ","")]};});Throws(()=>{_=Info()with{CustomData=[new(new string('n',257),"")]};});
        Throws(()=>{_=Info()with{Keywords=[new string('k',4097)]};});Throws(()=>Xml(Info()with{Abstract=new string('a',16385)}));
        var exact=new DocumentInfo("budget"){Keywords=Enumerable.Repeat(new string('k',4096),8).ToArray()};Eq(32768L,DocumentMetadata.ExtendedCharacterCount(exact));_=Xml(exact);Throws(()=>Xml(exact with{Subject="x"}));
    }
    private static OfdPackageBuilder Source(DocumentInfo? info=null)
    {
        var font=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));var d=new FixedDocumentBuilder(info??Info(),new(0,0,100,80));var id=d.AddEmbeddedFont("Owned OFL",font);
        for(var i=0;i<2;i++)d.AddPage().AddText("中文测试",new(5,8,80,12),id,4,x:2,y:7,advances:[4,4,4]);return d.BuildPackage();
    }
    private static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static void Workflow()
    {
        using var source=Open(Source());var info=source.Root.Documents[0].Info;using var edited=Open(new OfdEditor(source,modificationDate:new(2026,10,30)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(3,edited.GetPageCount());Eq(info.Subject,edited.Root.Documents[0].Info.Subject);Eq(true,info.Keywords!.SequenceEqual(edited.Root.Documents[0].Info.Keywords!));
        using var merged=Open(OfdMerger.BuildWithMetadata([new(source),new(edited)],info));Eq(5,merged.GetPageCount());Eq(info.Abstract,merged.Root.Documents[0].Info.Abstract);Eq(" first ",merged.Root.Documents[0].Info.GetCustomDataValue("x"));
        _=PdfExporter.Build(merged);_=PageRasterizer.Render(source,1,200,160);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);Source().Write(Path.Combine(ThirdTests.AssetDirectory,"business-metadata.ofd"),overwrite:true);
    }
    private static void Identity()
    {
        using var source=Open(Source());using var target=new MemoryStream();target.Write("sentinel"u8);var before=target.ToArray();Throws(()=>OfdMerger.Write([new(source)],target));Eq(true,before.SequenceEqual(target.ToArray()));
        var editor=new OfdEditor(source,modificationDate:new(2026,10,30));var old=editor.Metadata;Throws(()=>editor.SetMetadata(old with{Subject=new string('s',4097)}));Eq(true,ReferenceEquals(old,editor.Metadata));
        using var one=Open(OfdMerger.BuildWithMetadata([new(source)],old));using var two=Open(OfdMerger.BuildWithMetadata([new(source)],old with{Subject="changed"}));Eq(false,one.Root.Documents[0].Info.DocId==two.Root.Documents[0].Info.DocId);
    }
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws(Action run){try{run();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected metadata refusal.");}
}
