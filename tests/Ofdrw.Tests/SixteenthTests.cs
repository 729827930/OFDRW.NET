using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Font;

internal static class SixteenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("replacement measures CJK advances once under HScale and preserves baseline and source bytes",Measured),
        ("replacement rejects unsupported Unicode malformed surrogates and stale glyph layout source",Reject),
        ("replacement checks negative bearing ink and final advance separately",Geometry),
        ("replacement copies diverge and subsequent crop transform and rotation revalidate geometry",Composition),
        ("replacement font caches are reader scoped bounded and committed only after successful edits",Budgets),
        ("replacement supplementary Han uses scalar advances and empty clears old spacing",Scalars),
        ("existing simple shaping also rejects embedded halfwidth Kana Hangul and controls",ShapingBoundary),
        ("owned public text edit fixture generates actual two-page CJK font vector and image data",Fixture)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader One(byte[]? font=null,string text="中文测试",double width=80,double x=2,double horizontal=1)
    {var d=new FixedDocumentBuilder(new("owned-measured-edit"),new(0,0,100,80));var id=d.AddEmbeddedFont("Owned or OFL test font",font??Font);d.AddPage().AddText(text,new(10,12,width,12),id,6,x:x,y:9,horizontalScale:horizontal);return Open(d.BuildPackage());}
    private static OfdReader Mutate(OfdReader r,Action<XElement> action)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p==r.GetPagePath(1)){var xml=r.ReadXmlPart(p);action(xml.Root!);b.AddXml(p,xml);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    private static OfdId Id(OfdReader r,int page=1)=>r.GetPage(page).TextObjects.Single().Id;
    private static TextCode Code(OfdReader r,int page=1)=>r.GetPage(page).TextObjects.Single().Codes.Single();
    private static OfdEditor Edit(OfdReader r,EditLimits? limits=null)=>new(r,modificationDate:new(2026,10,28),limits:limits);
    private static void Measured()
    {
        using var original=One(horizontal:1.25);using var r=Mutate(original,p=>p.Descendants(OfdXml.Namespace+"TextCode").Single().SetAttributeValue("DeltaX","1 2 3"));var before=r.Parts.ToDictionary(p=>p,p=>r.ReadPart(p));using var o=Open(Edit(r).ReplaceText(1,Id(r),"测试中文").Build());Equal("测试中文",Code(o).Text);Equal(2d,Code(o).X!.Value);Equal(9d,Code(o).Y!.Value);Equal("7.5 7.5 7.5",Code(o).DeltaX!);Equal(1.25,o.GetPage(1).TextObjects.Single().HorizontalScale);foreach(var(p,b)in before)Exact(b,r.ReadPart(p));
        var hashes=o.Parts.Where(p=>!p.EndsWith(".xml")).Select(p=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(o.ReadPart(p)))).Order().ToArray();Equal(true,hashes.SequenceEqual(r.Parts.Where(p=>!p.EndsWith(".xml")).Select(p=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(r.ReadPart(p)))).Order()));
    }
    private static void Reject()
    {
        using var simple=One(SyntheticFont.Create(),"A");var e=Edit(simple);foreach(var value in new[]{"Z","a\u0301","\u0627","\u202e","\n","\U0001f600"})Throws<NotSupportedException>(()=>e.ReplaceText(1,Id(simple),value));Throws<ArgumentException>(()=>e.ReplaceText(1,Id(simple),"\ud800"));using var unchanged=Open(e.Build());Equal("A",Code(unchanged).Text);
        using var r=One();foreach(var value in new[]{"ｶ","ﾡ","ｶﾞ","ﾾ"})Throws<NotSupportedException>(()=>Edit(r).ReplaceText(1,Id(r),value));foreach(var which in new[]{"multi","deltaY","mapping","missingX","clip","stroke"})
        {using var bad=Mutate(r,p=>{var text=p.Descendants(OfdXml.Namespace+"TextObject").Single();var c=text.RequireElement("TextCode");switch(which){case"multi":text.Add(new XElement(c));break;case"deltaY":c.SetAttributeValue("DeltaY","0");break;case"mapping":text.Add(OfdXml.Element("CGTransform",OfdXml.Element("Glyphs","1")));break;case"missingX":c.Attribute("X")!.Remove();break;case"clip":text.Add(OfdXml.Element("Clips"));break;case"stroke":text.SetAttributeValue("Stroke","true");break;}});Throws<NotSupportedException>(()=>Edit(bad).ReplaceText(1,Id(bad),"中文"));}
    }
    private static void Geometry()
    {using var negative=One(SyntheticFont.Create(),"A",width:10,x:0);Throws<NotSupportedException>(()=>Edit(negative).ReplaceText(1,Id(negative),"B"));using var narrow=One(SyntheticFont.Create(),"A",width:3.3,x:0);Throws<NotSupportedException>(()=>Edit(narrow).ReplaceText(1,Id(narrow),"A"));}
    private static void Composition()
    {
        using var r=One();var id=Id(r);var e=Edit(r).ReplaceText(1,id,"测试中文").DuplicatePage(1,2).ReplaceText(2,id,"中文").SetObjectAppearance(2,id,new(FillColor:new(100,10,60))).RotatePage(2,90);using var o=Open(e.Build());Equal("测试中文",Code(o,1).Text);Equal("中文",Code(o,2).Text);using var a=new MemoryStream();using var b=new MemoryStream();e.Build().Write(a);e.Build().Write(b);Exact(a.ToArray(),b.ToArray());Throws<NotSupportedException>(()=>e.CropPage(1,new(30,0,70,80)));Throws<NotSupportedException>(()=>e.TransformObject(1,id,new(1,0,0,1,100,0)));using var after=Open(e.Build());Equal("测试中文",Code(after).Text);
        using var turned=Open(Edit(r).RotatePage(1,90).Build());using var again=Open(Edit(turned).ReplaceText(1,Id(turned),"中文").Build());Equal("中文",Code(again).Text);
    }
    private static void Budgets()
    {
        var first=SyntheticFont.Create();var second=SyntheticFont.Create();SyntheticFont.Put16(second,SyntheticFont.TableOffset(second,"hmtx")+4,800);using var a=One(first,"A");using var b=One(second,"A");var e=Edit(a,new(MaxFonts:1)).InsertPages(2,b);Throws<NotSupportedException>(()=>e.ReplaceText(1,Id(a),"Z"));e.ReplaceText(2,Id(b),"AA");using var o=Open(e.Build());Equal("4.8",Code(o,2).DeltaX!);Equal("A",Code(o).Text);Throws<InvalidDataException>(()=>Edit(a,new(MaxFontBytes:first.Length-1)).ReplaceText(1,Id(a),"A"));Throws<InvalidDataException>(()=>Edit(a,new(MaxTextCharacters:1)).ReplaceText(1,Id(a),"AA"));var limited=Edit(a,new(MaxOperationWork:1));Throws<InvalidDataException>(()=>limited.ReplaceText(1,Id(a),"A"));using var unmodified=Open(limited.Build());Equal("A",Code(unmodified).Text);Throws<ArgumentOutOfRangeException>(()=>Edit(a,new(MaxTextCharacters:16385)));
    }
    private static void Scalars()
    {
        var bytes=SyntheticFont.Create(format4:false);var at=SyntheticFont.TableOffset(bytes,"cmap");SyntheticFont.Put32(bytes,at+12+40,0x20000);SyntheticFont.Put32(bytes,at+12+44,0x20000);using var r=One(bytes,"A");using var o=Open(Edit(r).ReplaceText(1,Id(r),"\U00020000A").Build());Equal("\U00020000A",Code(o).Text);Equal("5.4",Code(o).DeltaX!);using var empty=Open(Edit(r).ReplaceText(1,Id(r),"").Build());Equal("",Code(empty).Text);Equal(true,Code(empty).DeltaX==null);
    }
    private static void Fixture()
    {
        var d=new FixedDocumentBuilder(new("b07318a4102d8f0a85ceea7a080a039f",Title:"OFDRW.NET owned source",Author:"OFDRW.NET contributors",CreationDate:new(2020,1,2)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL Layout CJK",Font);var image=d.AddRgbImage(2,1,[255,0,0,0,255,0]);var header=d.AddTemplate("Header");header.AddText("OFDRW.NET",new(10,1,80,7),font,3,x:1,y:5);d.AddPage().UseTemplate(header.Id).AddText("中文测试",new(10,12,80,12),font,6,x:2,y:9).AddPath(PathData.Parse("M 2 2 L 28 2 L 28 18 L 2 18 C"),new(10,35,30,20),stroke:true,fill:true,style:new(LineWidth:.75),fillColor:new(30,100,200)).AddImage(image,new(60,40,20,10));d.AddPage().UseTemplate(header.Id).AddText("OFDRW.NET",new(10,12,80,12),font,6,x:2,y:9).AddText("中文测试",new(10,35,80,12),font,6,x:2,y:9,horizontalScale:1.25);d.Write(Path.Combine(ThirdTests.AssetDirectory,"text-replacement-source.ofd"),overwrite:true);
    }
    private static void ShapingBoundary()
    {var font=SfntFont.Load(Font);foreach(var text in new[]{"ｶ","ﾡ","ｶﾞ","ﾾ","\u007f"})Throws<NotSupportedException>(()=>font.ShapeSimpleHorizontal(text,6));}
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Exact(byte[] e,byte[] a){if(!e.SequenceEqual(a))throw new Exception("Byte mismatch.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
