using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class SeventeenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("multicode edits preserve inherited axes empty anchors node order and measured scalar spacing",Anchors),
        ("multicode count null combined characters and late run glyph failures leave editor unchanged",Atomic),
        ("multicode replacement snapshots diverge and remain valid under page object transforms",Copies),
        ("multicode source eligibility and aggregate code work budgets reject without output",Limits),
        ("single replacement remains strict and inherited multicode survives materialized reopen",Reopen),
        ("public multicode source produces two real owned CJK vector image pages",Fixture)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Multi(double scale=1)
    {
        var d=new FixedDocumentBuilder(new("owned-multicode"),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL Layout CJK",Font);d.AddPage().AddText("中文",new(10,10,80,50),font,6,x:2,y:9,horizontalScale:scale);using var r=Open(d.BuildPackage());return Mutate(r,p=>Append(p.Descendants(OfdXml.Namespace+"TextObject").Single(),scale));
    }
    private static void Append(XElement text,double scale)
    {
        var metrics=SfntFont.Load(Font);XElement Code(string value,double? x,double? y)=>OfdXml.Element("TextCode",x is{}xx?new XAttribute("X",OfdXml.Number(xx)):null,y is{}yy?new XAttribute("Y",OfdXml.Number(yy)):null,new XAttribute("DeltaX",string.Join(' ',metrics.Measure(value,6).Glyphs.SkipLast(1).Select(g=>OfdXml.Number(g.Advance*scale)))),value);
        text.Add(new XComment("owned code-order marker"),Code("测试",null,21),Code("OFDRW.NET",36,null),Code("中文",null,33));
    }
    private static OfdReader Mutate(OfdReader r,Action<XElement> action)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p==r.GetPagePath(1)){var x=r.ReadXmlPart(p);action(x.Root!);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    private static OfdId Id(OfdReader r,int page=1)=>r.GetPage(page).TextObjects.Single().Id;
    private static IReadOnlyList<TextCode> Codes(OfdReader r,int page=1)=>r.GetPage(page).TextObjects.Single().Codes;
    private static OfdEditor Edit(OfdReader r,EditLimits? limits=null)=>new(r,modificationDate:new(2026,10,28),limits:limits);
    private static void Anchors()
    {
        using var r=Multi(1.1);var texts=new[]{"测试中文","中文","","测试"};var e=Edit(r).ReplaceTextCodes(1,Id(r),texts);texts[0]="mutated input";using var o=Open(e.Build());var c=Codes(o);Equal(4,c.Count);Equal("测试中文",c[0].Text);Equal("6.6000000000000005 6.6000000000000005 6.6000000000000005",c[0].DeltaX!);Equal(true,c[1].X==null);Equal(21d,c[1].Y!.Value);Equal(36d,c[2].X!.Value);Equal(true,c[2].Y==null);Equal("",c[2].Text);Equal(true,c[2].DeltaX==null);Equal(true,c[3].X==null);Equal(33d,c[3].Y!.Value);
        var nodes=o.GetPage(1).Objects.Single().ToXml().Nodes().Select(n=>n is XComment?"comment":n is XElement x?x.Name.LocalName:"other").ToArray();Equal("TextCode,comment,TextCode,TextCode,TextCode",string.Join(',',nodes));
    }
    private static void Atomic()
    {
        using var r=Multi();var e=Edit(r);Throws<ArgumentException>(()=>e.ReplaceTextCodes(1,Id(r),["中文"]));Throws<ArgumentException>(()=>e.ReplaceTextCodes(1,Id(r),["中文",null!,"NET","测试"]));Throws<NotSupportedException>(()=>e.ReplaceTextCodes(1,Id(r),["中文","测试","NET","ｶ"]));Throws<NotSupportedException>(()=>e.ReplaceTextCodes(1,Id(r),["中文","测试","NET",new string('文',20)]));using var o=Open(e.Build());Equal("中文|测试|OFDRW.NET|中文",string.Join('|',Codes(o).Select(c=>c.Text)));Throws<InvalidDataException>(()=>Edit(r,new(MaxTextCharacters:3)).ReplaceTextCodes(1,Id(r),["中文","测试","",""]));
    }
    private static void Copies()
    {
        using var r=Multi();var id=Id(r);var e=Edit(r).ReplaceTextCodes(1,id,["测试中文","中文","NET","测试"]).DuplicatePage(1,2).ReplaceTextCodes(2,id,["中文","","","测试中文"]).RotatePage(2,90).SetObjectAppearance(1,id,new(FillColor:new(20,40,120)));using var o=Open(e.Build());Equal("测试中文|中文|NET|测试",string.Join('|',Codes(o,1).Select(c=>c.Text)));Equal("中文|||测试中文",string.Join('|',Codes(o,2).Select(c=>c.Text)));Throws<NotSupportedException>(()=>e.TransformObject(1,id,new(1,0,0,1,100,0)));using var a=new MemoryStream();using var b=new MemoryStream();e.Build().Write(a);e.Build().Write(b);Equal(true,a.ToArray().SequenceEqual(b.ToArray()));
    }
    private static void Limits()
    {
        using var r=Multi();Throws<InvalidDataException>(()=>Edit(r,new(MaxTextCodes:3)).ReplaceTextCodes(1,Id(r),["a","b","c","d"]));Throws<InvalidDataException>(()=>Edit(r,new(MaxOperationWork:10)).ReplaceTextCodes(1,Id(r),["中文","测试","NET","中文"]));Throws<ArgumentOutOfRangeException>(()=>Edit(r,new(MaxTextCodes:1025)));
        using var bad=Mutate(r,p=>p.Descendants(OfdXml.Namespace+"TextCode").Skip(1).First().SetAttributeValue("DeltaY","0"));Throws<NotSupportedException>(()=>Edit(bad).ReplaceTextCodes(1,Id(bad),["中文","测试","NET","中文"]));using var missing=Mutate(r,p=>p.Descendants(OfdXml.Namespace+"TextCode").First().Attribute("X")!.Remove());Throws<NotSupportedException>(()=>Edit(missing).ReplaceTextCodes(1,Id(missing),["中文","测试","NET","中文"]));
    }
    private static void Reopen()
    {
        using var r=Multi();Throws<NotSupportedException>(()=>Edit(r).ReplaceText(1,Id(r),"中文"));using var turned=Open(Edit(r).ReplaceTextCodes(1,Id(r),["中文","测试","","中文"]).RotatePage(1,90).Build());using var o=Open(Edit(turned).ReplaceTextCodes(1,Id(turned),["测试","中文","","测试"]).Build());Equal("测试|中文||测试",string.Join('|',Codes(o).Select(c=>c.Text)));
    }
    private static void Fixture()
    {
        var d=new FixedDocumentBuilder(new("d0a9130252cc81bca518fc2b72f0da44",Title:"OFDRW.NET owned multi-code source",Author:"OFDRW.NET contributors",CreationDate:new(2020,1,2)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL Layout CJK",Font);var image=d.AddRgbImage(2,1,[255,0,0,0,255,0]);var header=d.AddTemplate("Header");header.AddText("OFDRW.NET",new(10,1,80,7),font,3,x:1,y:5);d.AddPage().UseTemplate(header.Id).AddText("中文",new(10,10,80,50),font,6,x:2,y:9).AddPath(PathData.Parse("M 2 2 L 28 2 L 28 8 L 2 8 C"),new(10,65,30,10),stroke:false,fill:true,fillColor:new(30,100,200)).AddImage(image,new(60,65,20,10));d.AddPage().UseTemplate(header.Id).AddText("中文",new(10,10,80,50),font,6,x:2,y:9,horizontalScale:1.1);using var r=Open(d.BuildPackage());var b=new OfdPackageBuilder();foreach(var path in r.Parts){if(path==r.GetPagePath(1)||path==r.GetPagePath(2)){var xml=r.ReadXmlPart(path);Append(xml.Root!.Descendants(OfdXml.Namespace+"TextObject").Single(),path==r.GetPagePath(1)?1:1.1);b.AddXml(path,xml);}else b.AddPart(path,r.ReadPart(path));}b.Write(Path.Combine(ThirdTests.AssetDirectory,"multicode-source.ofd"),overwrite:true);
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
