using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class TwelfthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("editor batch deletion uses one snapshot and rejects invalid duplicate delete-all selections",Remove),
        ("editor move final-position duplicate and permutation preserve exact page order",Order),
        ("editor insertion rebinds colliding fonts images templates and independent source readers",Insert),
        ("editor metadata preserves supported fields updates ModDate and hashes new content identity",Metadata),
        ("editor physical crop preserves world coordinates and intersects all resolved page areas",Crop),
        ("editor crop refuses empty page-area intersections expansion and invalid rectangles",CropBounds),
        ("editor application-only and template-inherited areas materialize before cropping",Inherited),
        ("editor refuses declared signatures and unported document semantics before output",Unsupported),
        ("editor operation metadata work and merge limits preserve usable state on failure",Bounds),
        ("editor output protects original files streams and reader ownership",Ownership),
        ("ModDate compatibility strict parsing and canonical serialization match date policy",Dates),
        ("PDF page logical text is contiguous after visible Forms without interleaved Do operators",TextLayer),
        ("real edited CJK six-page fixture keeps metadata resources templates and cropped viewport",Fixtures)
    ];
    private static readonly DateOnly Modified=new(2026,10,27);
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static OfdReader Open(FixedDocumentBuilder b)=>Open(b.BuildPackage());
    private static OfdReader Mutate(OfdReader source,string part,Action<XElement> action)
    {var b=new OfdPackageBuilder();foreach(var path in source.Parts){if(path==part){var xml=source.ReadXmlPart(path);action(xml.Root!);b.AddXml(path,xml);}else b.AddPart(path,source.ReadPart(path));}return Open(b);}
    private static FixedDocumentBuilder Source(int count=4,bool other=false)
    {
        var d=new FixedDocumentBuilder(new(other?"source-B":"source-A",Title:other?"乙":"甲",Author:"Owned author",Creator:"Ofdrw test",CreatorVersion:"1",CreationDate:new(2020,1,2),ModificationDate:new(2020,2,3)),new(20,30,120,80));var font=d.AddEmbeddedFont("Licensed layout",Font);var image=d.AddRgbImage(2,1,other?[0,170,0,0,0,220]:[230,20,30,30,110,200]);var template=d.AddTemplate("Header",new(20,30,120,80));
        template.AddText(other?"OFDRW.NET B":"OFDRW.NET A",new(28,35,90,10),font,3.5,y:7);
        for(var i=0;i<count;i++)d.AddPage().SetArea(new(new(20,30,120,80),new(25,35,110,70),new(28,38,104,64),new(21,31,118,78))).UseTemplate(template.Id)
            .AddText((other?"测试":"中文")+(char)('A'+i),new(32,44,98,15),font,5,y:7).AddImage(image,new(40,65,40,15),new(Alpha:191));return d;
    }
    private static OfdEditor Editor(OfdReader source,EditLimits? limits=null)=>new(source,modificationDate:Modified,limits:limits);
    private static string Labels(OfdReader r)=>string.Join('|',Enumerable.Range(1,r.GetPageCount()).Select(n=>string.Concat(r.GetPageText(n))));
    private static void Remove()
    {
        using var source=Open(Source());var e=Editor(source);e.RemovePages([1,3]);using var result=Open(e.Build());Equal("中文B|中文D",Labels(result));Equal(4,source.GetPageCount());
        foreach(var selection in new[]{new[]{1,1},[0],[3],[1,2],Array.Empty<int>()})Throws<ArgumentException>(()=>e.RemovePages(selection));Equal(2,e.PageCount);using var unchanged=Open(e.Build());Equal("中文B|中文D",Labels(unchanged));
    }
    private static void Order()
    {
        using var source=Open(Source());var e=Editor(source).MovePage(4,1).DuplicatePage(2,5).Reorder([5,4,3,2,1]);using var r=Open(e.Build());Equal("中文A|中文C|中文B|中文A|中文D",Labels(r));
        Throws<ArgumentException>(()=>e.Reorder([1,2,3,4,4]));Throws<ArgumentException>(()=>e.Reorder([1]));Throws<ArgumentOutOfRangeException>(()=>e.MovePage(1,6));Equal(5,e.PageCount);
    }
    private static void Insert()
    {
        using var a=Open(Source());using var b=Open(Source(2,true));using var r=Open(Editor(a).InsertPages(2,b,numbers:[2,1,2]).Build());Equal("中文A|测试B|测试A|测试B|中文B|中文C|中文D",Labels(r));Equal(2,r.GetDocument().Templates.Count);Equal(2,b.GetPageCount());
        var ids=r.Parts.Where(p=>p.EndsWith(".xml",StringComparison.Ordinal)).SelectMany(p=>r.ReadXmlPart(p).Descendants().Attributes("ID")).Select(p=>OfdId.Parse(p.Value).Value).ToArray();Equal(ids.Length,ids.Distinct().Count());Equal(ids.Max(),r.GetDocument().MaxUnitId);Equal(true,PdfExporter.Build(r).Length>1000);
    }
    private static void Metadata()
    {
        using var source=Open(Source());var e=Editor(source);using var a=Open(e.Build());using var again=Open(e.Build());Equal(a.Root.Documents[0].Info.DocId,again.Root.Documents[0].Info.DocId);Equal(false,source.Root.Documents[0].Info.DocId==a.Root.Documents[0].Info.DocId);
        var info=a.Root.Documents[0].Info;Equal("甲",info.Title);Equal("Owned author",info.Author);Equal(new DateOnly(2020,1,2),info.CreationDate!.Value);Equal(Modified,info.ModificationDate!.Value);
        e.SetMetadata(e.Metadata with{Title="编辑 <test>&",DocId=source.Root.Documents[0].Info.DocId});using var b=Open(e.Build());Equal("编辑 <test>&",b.Root.Documents[0].Info.Title);Equal(false,info.DocId==b.Root.Documents[0].Info.DocId);Equal("甲",source.Root.Documents[0].Info.Title);
        var pdf=System.Text.Encoding.Latin1.GetString(PdfExporter.Build(b));Equal(true,pdf.Contains("/ModDate (D:20261027)",StringComparison.Ordinal));
    }
    private static void Crop()
    {
        using var source=Open(Source(1));var crop=new Box(30,40,80,50);using var result=Open(Editor(source).CropPage(1,crop).Build());Equal(crop,result.GetPageBox(1));Equal(new PageArea(crop,crop,crop,crop),result.GetPageArea(1));Equal("中文A",string.Concat(result.GetPageText(1)));Equal(new Box(20,30,120,80),source.GetPageBox(1));
        var full=PageRasterizer.Render(source,1,480,320);var cut=PageRasterizer.Render(result,1,320,200);for(var y=0;y<200;y++)for(var x=0;x<320;x++)for(var c=0;c<3;c++)Equal(full[((y+40)*480+x+40)*3+c],cut[(y*320+x)*3+c]);
        using var duplicate=Open(Editor(source).CropPage(1,crop).DuplicatePage(1,2).Build());Equal(crop,duplicate.GetPageBox(2));
    }
    private static void CropBounds()
    {
        using var source=Open(Source(1));var e=Editor(source);Throws<NotSupportedException>(()=>e.CropPage(1,new(20,30,3,3)));Throws<ArgumentException>(()=>e.CropPage(1,new(0,0,80,50)));Throws<ArgumentException>(()=>e.CropPage(1,default));e.CropPage(1,new(30,40,80,50));Throws<ArgumentException>(()=>e.CropPage(1,new(29,39,82,52)));using var r=Open(e.Build());Equal(new Box(30,40,80,50),r.GetPageBox(1));
    }
    private static void Inherited()
    {
        using var source=Open(Source(1));using var application=Mutate(source,source.GetPagePath(1),root=>{root.Element(OfdXml.Namespace+"Area")!.Remove();root.AddFirst(OfdXml.Element("Area",OfdXml.Element("ApplicationBox","20 30 120 80")));});using var a=Open(Editor(application).CropPage(1,new(30,40,80,50)).Build());Equal(new Box(30,40,80,50),a.GetPageBox(1));
        using var inherited=Mutate(source,source.GetPagePath(1),root=>root.Element(OfdXml.Namespace+"Area")!.Remove());using var b=Open(Editor(inherited).CropPage(1,new(30,40,80,50)).Build());Equal(new Box(30,40,80,50),b.GetPageBox(1));Equal(true,b.GetPage(1).HasTemplates);
    }
    private static void Unsupported()
    {
        using var source=Open(Source());using var signed=Mutate(source,"OFD.xml",r=>r.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","Signs.xml")));Throws<NotSupportedException>(()=>Editor(signed));var e=Editor(source);Throws<NotSupportedException>(()=>e.InsertPages(1,signed));Equal(4,e.PageCount);
        foreach(var part in new[]{"Doc_0/Document.xml",source.GetPagePath(1)})
        {using var bad=Mutate(source,part,r=>r.Add(OfdXml.Element("Actions")));using var stream=new MemoryStream();stream.WriteByte(7);Throws<NotSupportedException>(()=>Editor(bad).Write(stream));Equal((byte)7,stream.ToArray().Single());}
    }
    private static void Bounds()
    {
        using var source=Open(Source());using var other=Open(Source(2,true));var one=Editor(source,new(MaxOperations:1));one.MovePage(1,2);Throws<InvalidDataException>(()=>one.DuplicatePage(1,1));Equal(4,one.PageCount);
        var work=Editor(source,new(MaxOperationWork:1));Throws<InvalidDataException>(()=>work.MovePage(1,2));using var w=Open(work.Build());Equal("中文A|中文B|中文C|中文D",Labels(w));
        var count=Editor(source,new(Merge:new(MaxPages:4)));Throws<InvalidDataException>(()=>count.DuplicatePage(1,1));Throws<InvalidDataException>(()=>count.InsertPages(1,other));Equal(4,count.PageCount);
        var meta=Editor(source,new(MaxMetadataCharacters:100));Throws<InvalidDataException>(()=>meta.SetMetadata(meta.Metadata with{Title=new string('A',101)}));meta.SetMetadata(meta.Metadata with{Title="OK"});using var m=Open(meta.Build());Equal("OK",m.Root.Documents[0].Info.Title);
        var groups=Editor(source,new(Merge:new(MaxSources:1))).InsertPages(2,other,numbers:[1]);Throws<InvalidDataException>(()=>groups.Build());
    }
    private static void Ownership()
    {
        using var source=Open(Source());var originals=source.Parts.ToDictionary(p=>p,p=>source.ReadPart(p));var e=Editor(source);using var output=new MemoryStream();e.Write(output);output.WriteByte(1);Equal(4,source.GetPageCount());foreach(var(p,bytes)in originals)Equal(true,bytes.SequenceEqual(source.ReadPart(p)));
        var path=Path.Combine(ThirdTests.AssetDirectory,"protected-edit.ofd");File.WriteAllBytes(path,[42]);Throws<IOException>(()=>e.Write(path));Equal((byte)42,File.ReadAllBytes(path).Single());
    }
    private static void Dates()
    {
        var xml=new OfdRoot([new(new("A",ModificationDate:new(2023,7,2)),"Doc.xml")]).ToXml();xml.Descendants(OfdXml.Namespace+"ModDate").Single().Value="2023-7-2";var r=OfdRoot.Parse(xml);Equal(new DateOnly(2023,7,2),r.Documents[0].Info.ModificationDate!.Value);Equal("2023-7-2",r.Documents[0].Info.OriginalModificationDate);
        Throws<FormatException>(()=>OfdRoot.Parse(xml,new(){AllowNonPaddedDates=false}));Equal("2023-07-02",r.ToXml().Descendants(OfdXml.Namespace+"ModDate").Single().Value);
    }
    private static void Fixtures()
    {
        var a=Source();var b=Source(2,true);a.Write(Path.Combine(ThirdTests.AssetDirectory,"edit-source-a.ofd"),overwrite:true);b.Write(Path.Combine(ThirdTests.AssetDirectory,"edit-source-b.ofd"),overwrite:true);using var ra=Open(a);using var rb=Open(b);var e=Editor(ra).RemovePages([2]).MovePage(3,1).DuplicatePage(2,4).InsertPages(3,rb,numbers:[2,1]).CropPage(2,new(30,40,80,50));e.SetMetadata(e.Metadata with{Title="Edited CJK",Author="Owned author"});var package=e.Build();package.Write(Path.Combine(ThirdTests.AssetDirectory,"edit-sample.ofd"),overwrite:true);using var r=Open(package);Equal(6,r.GetPageCount());Equal("中文D|中文A|测试B|测试A|中文C|中文A",Labels(r));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"edit-sample.pdf"),PdfExporter.Build(r));
    }
    private static void TextLayer()
    {
        using var source=Open(Source(2));var bytes=PdfExporter.Build(source);var raw=System.Text.Encoding.Latin1.GetString(bytes);var at=0;var pages=0;
        while((at=raw.IndexOf("\nstream\n",at,StringComparison.Ordinal))>=0)
        {
            var lengthAt=raw.LastIndexOf("/Length ",at,StringComparison.Ordinal)+8;var end=lengthAt;while(end<raw.Length&&char.IsAsciiDigit(raw[end]))end++;var length=int.Parse(raw.AsSpan(lengthAt,end-lengthAt),System.Globalization.CultureInfo.InvariantCulture);at+=8;
            using var data=new MemoryStream(bytes,at,length);using var inflate=new System.IO.Compression.ZLibStream(data,System.IO.Compression.CompressionMode.Decompress);using var reader=new StreamReader(inflate);var text=reader.ReadToEnd();at+=length;
            if(!text.Contains("BT 3 Tr",StringComparison.Ordinal))continue;pages++;Equal(true,text.LastIndexOf(" Do",StringComparison.Ordinal)<text.IndexOf("BT 3 Tr",StringComparison.Ordinal));Equal(2,text.Split("BT 3 Tr",StringSplitOptions.None).Length-1);
        }
        Equal(2,pages);
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
