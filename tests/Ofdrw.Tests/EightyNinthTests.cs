using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class EightyNinthTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("DocUsage matches independent Java BMP ignore-case classes exhaustively",FoldClasses),
        ("DocUsage Java trim defaults unknown values and canonical names remain exact",Defaults),
        ("DocUsage raw null empty known and unknown XML values round trip without invented declarations",Roundtrip),
        ("DocUsage rejects malformed namespace markup Unicode and exact metadata budget overflow",Malformed),
        ("DocUsage CJK generation rotation merge and PDF preserve selected classification",Workflow),
        ("DocUsage failed edits are atomic and category participates in deterministic identity",Identity)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected refusal");}
    static XDocument Xml(DocumentInfo info)=>new OfdRoot([new(info,"Doc_0/Document.xml")]).ToXml();
    static DocumentInfo Parsed(DocumentInfo info)=>OfdRoot.Parse(OfdXml.Parse(Encoding.UTF8.GetString(OfdXml.Serialize(Xml(info))))).Documents[0].Info;
    static void FoldClasses()
    {
        using var json=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","DocUsage","java-folds.json")));
        foreach(var entry in json.RootElement.EnumerateObject())
        {
            var target=entry.Name[0];var word=Enum.GetNames<DocumentUsage>().First(s=>s.ToUpperInvariant().Contains(target));var pos=word.ToUpperInvariant().IndexOf(target);var accepted=entry.Value.EnumerateArray().Select(n=>n.GetInt32()).ToHashSet();var chars=word.ToCharArray();
            for(var c=0;c<=65535;c++)
            {
                chars[pos]=(char)c;var text=new string(chars);var expected=accepted.Contains(c);var actual=DocumentUsages.TryParse(text,out var value);
                if(actual!=expected||actual&&value.ToString()!=word||DocumentUsages.GetInstance(text)!=(expected?Enum.Parse<DocumentUsage>(word):DocumentUsage.Normal))throw new Exception($"Java fold mismatch {target} U+{c:X4}");
            }
        }
    }
    static void Defaults()
    {
        using var oracle=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","DocUsage","java-cases.json")));
        foreach(var c in oracle.RootElement.EnumerateArray())Eq(c.GetProperty("expected").GetString(),DocumentUsages.GetInstance(c.GetProperty("value").ValueKind==JsonValueKind.Null?null:c.GetProperty("value").GetString()).ToString());
        foreach(var word in Enum.GetNames<DocumentUsage>()){Eq(word,DocumentUsages.GetInstance(word).ToString());Eq(word,DocumentUsages.GetInstance("\0\t "+word.ToLowerInvariant()+"\u001f").ToString());}
        foreach(var unknown in new string?[]{null,""," ","future-category","EMagazine","\u00a0EBook\u00a0","EBook\u2003","\ud800"})Eq(DocumentUsage.Normal,DocumentUsages.GetInstance(unknown));
        Eq(DocumentUsage.EBook,DocumentUsages.GetInstance("EBoo\u212a"));Eq(DocumentUsage.ENewsPaper,DocumentUsages.GetInstance("ENew\u017fPaper"));Eq(DocumentUsage.EMagzine,DocumentUsages.GetInstance("EMagz\u0130ne"));Eq(DocumentUsage.EMagzine,DocumentUsages.GetInstance("EMagz\u0131ne"));
        Eq(false,DocumentUsages.TryParse(null,out _));Eq(false,DocumentUsages.TryParse("EMagazine",out _));
    }
    static void Roundtrip()
    {
        foreach(var raw in new string?[]{null,""," \t eBoOk\n","ENewsPaper","EMagzine","未来分类 & <exact> 𠀀"})
        {
            var source=new DocumentInfo("usage-roundtrip"){DocUsage=raw};var result=Parsed(source);Eq(raw,result.DocUsage);Eq(DocumentUsages.GetInstance(raw),result.EffectiveDocUsage);Eq(raw!=null,DocumentMetadata.HasExtended(result));Eq(raw is null?0:1,Xml(result).Descendants(OfdXml.Namespace+"DocUsage").Count());
        }
        Eq(false,JsonSerializer.Serialize(new DocumentInfo("absent")).Contains("DocUsage"));
        var basis=new DocumentInfo("typed");Eq("Normal",basis.WithDocUsage(null).DocUsage);Eq("EBook",basis.WithDocUsage(DocumentUsage.EBook).DocUsage);Eq<string?>(null,basis.DocUsage);Refuse(()=>basis.WithDocUsage((DocumentUsage)99));
    }
    static void Malformed()
    {
        foreach(Action<XElement> mutate in new Action<XElement>[] {e=>e.Add(OfdXml.Element("DocUsage","EBook")),e=>e.Element(OfdXml.Namespace+"DocUsage")!.Add(new XAttribute("x","y")),e=>e.Element(OfdXml.Namespace+"DocUsage")!.Add(OfdXml.Element("Nested","x")),e=>e.Element(OfdXml.Namespace+"DocUsage")!.Name=XNamespace.Get("urn:foreign")+"DocUsage"})
        {var x=Xml(new("bad"){DocUsage="EBook"});mutate(x.Descendants(OfdXml.Namespace+"DocInfo").Single());Refuse(()=>OfdRoot.Parse(x));}
        foreach(var bad in new[]{new string('u',257),"\ud800","a\0b"})Refuse(()=>Xml(new("bad"){DocUsage=bad}));
        var exact=new DocumentInfo("exact"){Keywords=Enumerable.Repeat(new string('k',4096),7).ToArray(),Subject=new string('s',3840),DocUsage=new string('u',256)};Eq(32768L,DocumentMetadata.ExtendedCharacterCount(exact));_=Xml(exact);Refuse(()=>Xml(exact with{Subject=new string('s',3841)}));
    }
    static OfdPackageBuilder Source(DocumentInfo? info=null)
    {
        var f=new FixedDocumentBuilder(info??new("usage-source",Title:"中文文档分类",CreationDate:new(2026,10,31)){DocUsage=" \t eBoOk\n"},new(0,0,100,80));var font=f.AddEmbeddedFont("Owned OFL",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));
        for(var i=0;i<2;i++)f.AddPage().AddText("中文测试",new(5,8,80,12),font,4,x:2,y:7,advances:[4,4,4]);return f.BuildPackage();
    }
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void Workflow()
    {
        using var source=Open(Source());var raw=source.Root.Documents[0].Info.DocUsage;var editor=new OfdEditor(source,modificationDate:new(2026,10,31)).DuplicatePage(1,2).RotatePage(2,90);using var edited=Open(editor.Build());Eq(raw,edited.Root.Documents[0].Info.DocUsage);Eq(3,edited.GetPageCount());
        using var merged=Open(OfdMerger.BuildWithMetadata([new(source),new(edited)],source.Root.Documents[0].Info));Eq(raw,merged.Root.Documents[0].Info.DocUsage);Eq(5,merged.GetPageCount());_=PdfExporter.Build(merged);_=PageRasterizer.Render(source,1,200,160);
        Refuse(()=>OfdMerger.Build([new(source)]));
        using var unknown=Open(Source(new("raw"){DocUsage="future-category"}));using var kept=Open(new OfdEditor(unknown,modificationDate:new(2026,10,31)).Build());Eq("future-category",kept.Root.Documents[0].Info.DocUsage);Eq(DocumentUsage.Normal,kept.Root.Documents[0].Info.EffectiveDocUsage);
    }
    static void Identity()
    {
        using var source=Open(Source());var editor=new OfdEditor(source,modificationDate:new(2026,10,31));var previous=editor.Metadata;Refuse(()=>editor.SetMetadata(previous with{DocUsage=new string('u',257)}));Eq(true,ReferenceEquals(previous,editor.Metadata));
        using var one=Open(OfdMerger.BuildWithMetadata([new(source)],previous));using var two=Open(OfdMerger.BuildWithMetadata([new(source)],previous with{DocUsage="EMagzine"}));Eq(false,one.Root.Documents[0].Info.DocId==two.Root.Documents[0].Info.DocId);
        using var a=new MemoryStream();using var b=new MemoryStream();Source().Write(a);Source().Write(b);Eq(true,a.ToArray().SequenceEqual(b.ToArray()));
    }
}
