using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;

internal static class PositionedReplacementTests
{
    internal static readonly(string,Action)[] Cases=[
        ("fixed-position text replacement preserves all independent reading and character directions",Directions),
        ("fixed-position replacement counts Unicode scalars and retains empty-anchor delta lexical values",Scalars),
        ("fixed-position replacement rejects unsupported semantics wrong counts scripts and malformed deltas",Refusals),
        ("fixed-position replacement failures retain content and consume attempt work font budgets",AtomicBudgets),
        ("fixed-position ink guard matches native binary64 multiplication at an exact boundary",Precision),
        ("Chinese positioned field replacement keeps template metadata and explicit control pixels",Pipeline),
        ("positioned replacement survives rotation duplication and merge with source text and geometry",Editing)
    ];
    static readonly DateOnly Date=new(2026,11,5);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Positioned replacement bytes differ");}
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected positioned replacement refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static OfdPackageBuilder Change(OfdPackageBuilder source,Action<string,XDocument> edit)
    {using var r=Open(source);var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);edit(n,x);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return b;}
    static XElement Xml(TextObject text)=>OfdPage.Create(new(999999),[text]).Objects.Single().ToXml();
    static byte[] Cjk()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static TextCode[] Codes(int read,string left="中文",string right="表单")
    {var x=read==180?24:8;var y=read==270?24:8;var dx=read==0?" 8.000 ":read==180?"-8":null;var dy=read==90?" g +1 +8.0 ":read==270?"-8.000":"0";return[new(left,x,y,dx,dy),new("",x+12,null),new(right,null,null,dx,dy)];}
    static OfdPackageBuilder Single(int read=90,int character=0,byte[]? bytes=null,TextCode[]? codes=null,Box? box=null,double size=4,double hscale=.9)
    {
        var d=new FixedDocumentBuilder(new("positioned-single",CreationDate:Date),new(0,0,100,80));var f=d.AddEmbeddedFont("caller",bytes??Cjk());d.AddPage().AddText("中文",new(5,15,50,35),f,4,y:8);
        return Change(d.BuildPackage(),(n,x)=>{foreach(var t in x.Descendants(OfdXml.Namespace+"TextObject").ToArray()){var id=OfdId.Parse(t.RequireAttribute("ID"));t.ReplaceWith(Xml(new TextObject(id,box??new(5,15,50,35),f,size,codes??Codes(read),new(Transform:AffineMatrix.Identity),hscale){ReadDirection=read,CharDirection=character}));}});
    }
    static OfdId Id(OfdReader r)=>r.GetPage(1).Objects.Single().Id!.Value;
    static string Attributes(XElement c)=>string.Join('|',c.Attributes().Where(a=>!a.IsNamespaceDeclaration).OrderBy(a=>a.Name.ToString()).Select(a=>a.Name+"="+a.Value));
    static string[] Slots(GraphicObject g)=>g.ToXml().Elements(OfdXml.Namespace+"TextCode").Select(Attributes).ToArray();
    static void Directions()
    {
        foreach(var read in new[]{0,90,180,270})foreach(var character in new[]{0,90,180,270})
        {
            using var a=Open(Single(read,character));var old=a.GetPage(1).Objects.Single();using var b=Open(new OfdEditor(a,modificationDate:Date).ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]).Build());var actual=b.GetPage(1).Objects.Single();Eq(true,Slots(old).SequenceEqual(Slots(actual)));Eq(read,TextOrientation.ParseReading((string?)actual.ToXml().Attribute("ReadDirection")));Eq(character,TextOrientation.Parse((string?)actual.ToXml().Attribute("CharDirection")));Eq("单表文中",string.Concat(b.GetPageText(1)));Reject(()=>new OfdEditor(a).ReplaceTextCodes(1,Id(a),["单表","","文中"]));
        }
    }
    static void Scalars()
    {
        var font=SyntheticFont.Create(supplementary:0x20000);var codes=new TextCode[]{new("AB",8,12," g +1 9.0 ","-1"),new("",25,null),new("AB中",null,null,"g +1 8","g +1 -1")};using var a=Open(Single(bytes:font,codes:codes));var replacement=new[]{"中\U00020000","","中BA"};using var b=Open(new OfdEditor(a,modificationDate:Date).ReplaceTextCodesKeepingPositions(1,Id(a),replacement).Build());var actual=b.GetPage(1).Objects.Single();Eq(true,Slots(a.GetPage(1).Objects.Single()).SequenceEqual(Slots(actual)));Eq("中\U00020000中BA",string.Concat(b.GetPageText(1)));Eq(3,actual.ToXml().Elements(OfdXml.Namespace+"TextCode").First().Value.Length);Eq(true,PdfExporter.Build(b).Length>1000);Eq(200*160*3,PageRasterizer.Render(b,1,200,160).Length);
    }
    static void Refusals()
    {
        using var a=Open(Single());foreach(var text in new[]{new[]{"单","表","文中"},new[]{"单表","","文"},new[]{"\u0301中","","文中"},new[]{"\uD800中","","文中"},new[]{"😀中","","文中"}})Reject(()=>new OfdEditor(a).ReplaceTextCodesKeepingPositions(1,Id(a),text));
        foreach(var kind in new[]{"clip","map","stroke","read","delta","extent","origin"})
        {
            using var bad=Open(Change(Single(),(n,x)=>{var t=x.Descendants(OfdXml.Namespace+"TextObject").ToArray().FirstOrDefault();if(t==null)return;var c=t.Elements(OfdXml.Namespace+"TextCode").First();switch(kind){case"clip":t.Add(ClipSet.Polygon(PathData.Parse("M 0 0 L 1 0 L 1 1 C")).ToXml());break;case"map":t.Add(new OfdGlyphTransform(0,[1]).ToXml());break;case"stroke":t.SetAttributeValue("Stroke","true");break;case"read":t.SetAttributeValue("ReadDirection",45);break;case"delta":c.SetAttributeValue("DeltaY","g 16385 1");break;case"extent":c.SetAttributeValue("DeltaY",1e9);break;case"origin":c.Attribute("X")!.Remove();break;}}));Reject(()=>new OfdEditor(bad).ReplaceTextCodesKeepingPositions(1,Id(bad),["单表","","文中"]));
        }
    }
    static void AtomicBudgets()
    {
        using var a=Open(Single());var e=new OfdEditor(a,modificationDate:Date);Reject(()=>e.ReplaceTextCodesKeepingPositions(1,Id(a),["单","","文中"]));using(var unchanged=Open(e.Build()))Eq("中文表单",string.Concat(unchanged.GetPageText(1)));e.ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]);using(var changed=Open(e.Build()))Eq("单表文中",string.Concat(changed.GetPageText(1)));
        var attempts=new OfdEditor(a,modificationDate:Date,limits:new(MaxOperations:1));Reject(()=>attempts.ReplaceTextCodesKeepingPositions(1,Id(a),["单","","文中"]));using(var unchanged=Open(attempts.Build()))Eq("中文表单",string.Concat(unchanged.GetPageText(1)));Reject(()=>attempts.ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]));
        var pending=new OfdEditor(a,modificationDate:Date).ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]);Reject(()=>pending.ReplaceTextCodesKeepingPositions(1,Id(a),["中文","","表单"]));using(var kept=Open(pending.Build())){Eq("单表文中",string.Concat(kept.GetPageText(1)));using var reopened=Open(new OfdEditor(kept,modificationDate:Date).ReplaceTextCodesKeepingPositions(1,Id(kept),["中文","","表单"]).Build());Eq("中文表单",string.Concat(reopened.GetPageText(1)));}
        using(var horizontal=Open(Change(Single(0),(n,x)=>{foreach(var t in x.Descendants(OfdXml.Namespace+"TextObject")){t.Attribute("ReadDirection")?.Remove();foreach(var c in t.Elements(OfdXml.Namespace+"TextCode"))c.Attribute("DeltaY")?.Remove();}})))
        {var mixed=new OfdEditor(horizontal,modificationDate:Date).ReplaceTextCodes(1,Id(horizontal),["单表","","文中"]);Reject(()=>mixed.ReplaceTextCodesKeepingPositions(1,Id(horizontal),["中文","","表单"]));using var retained=Open(mixed.Build());Eq("单表文中",string.Concat(retained.GetPageText(1)));}
        Reject(()=>new OfdEditor(a,limits:new(MaxFontBytes:1)).ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]));
        bool Accept(int cap){try{_=new OfdEditor(a,modificationDate:Date,limits:new(MaxOperationWork:cap)).ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]).Build();return true;}catch(Exception x)when(x is InvalidDataException or ArgumentException){return false;}}
        var low=1;var high=1000000;Eq(true,Accept(high));while(low<high){var mid=low+(high-low)/2;if(Accept(mid))high=mid;else low=mid+1;}Eq(true,Accept(low));Eq(false,Accept(low-1));
        var exhausted=new OfdEditor(a,limits:new(MaxOperationWork:10));Reject(()=>exhausted.ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]));using var stream=new MemoryStream();stream.Write([7,8]);stream.Position=1;Reject(()=>exhausted.ClearNavigation());Reject(()=>new OfdEditor(a,limits:new(MaxOperationWork:10)).ReplaceTextCodesKeepingPositions(1,Id(a),["单表","","文中"]).Write(stream));Eq(1L,stream.Position);Same([7,8],stream.ToArray());
    }
    static byte[] NarrowFont()
    {
        var f=SyntheticFont.Create();var glyf=SyntheticFont.TableOffset(f,"glyf");var hmtx=SyntheticFont.TableOffset(f,"hmtx");for(var i=0;i<5;i++){var at=glyf+i*36;SyntheticFont.Put16(f,at+6,79);SyntheticFont.Put16(f,at+20,79);SyntheticFont.Put16(f,at+24,-79);SyntheticFont.Put16(f,hmtx+i*4+2,0);}var head=SyntheticFont.TableOffset(f,"head");SyntheticFont.Put16(f,head+40,79);SyntheticFont.Put32(f,head+8,0);
        uint Sum(ReadOnlySpan<byte> v){uint sum=0;for(var i=0;i<v.Length;i+=4){uint word=0;for(var j=0;j<4;j++)word=(word<<8)|(i+j<v.Length?v[i+j]:0u);sum=unchecked(sum+word);}return sum;}
        for(var i=0;i<BinaryPrimitives.ReadUInt16BigEndian(f.AsSpan(4));i++){var at=12+i*16;var offset=(int)BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(at+8));var length=(int)BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(at+12));SyntheticFont.Put32(f,at+4,Sum(f.AsSpan(offset,length)));}SyntheticFont.Put32(f,head+8,unchecked(0xb1b0afbau-Sum(f)));return f;
    }
    static void Precision()
    {
        var font=NarrowFont();Eq(79d,SfntFont.Load(font).GetOutline(1).Commands.SelectMany(c=>c.Values.Where((_,i)=>i%2==0)).Max());var limit=79*((7d/1000)*.75);var actual=(79*(7d/1000))*.75;Eq(true,actual>limit);
        using var a=Open(Single(0,0,font,[new("A",0,5)],new(0,0,limit,10),7,.75));Reject(()=>new OfdEditor(a).ReplaceTextCodesKeepingPositions(1,Id(a),["A"]));using var b=Open(Single(0,0,font,[new("A",0,5)],new(0,0,actual,10),7,.75));using var accepted=Open(new OfdEditor(b).ReplaceTextCodesKeepingPositions(1,Id(b),["A"]).Build());Eq("A",string.Concat(accepted.GetPageText(1)));
    }
    static OfdPackageBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("positioned-forms-202",Title:"中文固定字位",CreationDate:Date),new(0,0,120,100));var f=d.AddEmbeddedFont("OFL CJK",Cjk());var t=d.AddTemplate("中文表头");t.AddText("中文表单",new(5,2,105,12),f,5,y:8);
        for(var page=0;page<2;page++){var p=d.AddPage().UseTemplate(t.Id);for(var i=0;i<4;i++)p.AddText("中文",new(5+i%2*55,18+i/2*38,50,35),f,4,y:8);}
        return Change(d.BuildPackage(),(n,x)=>{var i=0;foreach(var t in x.Descendants(OfdXml.Namespace+"TextObject").ToArray()){if(n.Contains("Templates",StringComparison.Ordinal))continue;var item=new TextObject(OfdId.Parse(t.RequireAttribute("ID")),Box.Parse(t.RequireAttribute("Boundary")),f,4,Codes(i*90),new(Transform:new(.95,.02,.03,.95,1,1)),.9){ReadDirection=i*90,CharDirection=((i+(n.Contains("Page_1",StringComparison.Ordinal)?1:0))%4)*90};t.ReplaceWith(Xml(item));i++;}});
    }
    static OfdEditor Edit(OfdReader r)
    {var e=new OfdEditor(r,modificationDate:Date);for(var page=1;page<=2;page++)foreach(var t in r.GetPage(page).Objects)e.ReplaceTextCodesKeepingPositions(page,t.Id!.Value,["单表","","文中"]);return e;}
    static OfdPackageBuilder Control()=>Change(Document(),(n,x)=>{if(n.Contains("Templates",StringComparison.Ordinal))return;foreach(var t in x.Descendants(OfdXml.Namespace+"TextObject").ToArray()){var c=t.Elements(OfdXml.Namespace+"TextCode").ToArray();c[0].Value="单表";c[2].Value="文中";}});
    static void Pipeline()
    {
        using var a=Open(Document());using var b=Open(Control());using var output=Open(Edit(a).Build());for(var page=1;page<=2;page++){Same(PageRasterizer.Render(b,page,240,200),PageRasterizer.Render(output,page,240,200));Eq(string.Concat(b.GetPageTextWithTemplates(page)),string.Concat(output.GetPageTextWithTemplates(page)));}Eq(true,PdfExporter.Build(output).Length>1000);Eq(true,SvgPageExporter.Build(output,1).Length>1000);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"positioned.ofd"),Bytes(Document()));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"positioned-control.ofd"),Bytes(Control()));
    }
    static void Editing()
    {
        using var a=Open(Document());using var b=Open(Control());using var edited=Open(Edit(a).RotatePage(1,90).DuplicatePage(1,3).Build());using var control=Open(new OfdEditor(b,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());using var merged=Open(OfdMerger.Build([new(edited),new(edited)]));using var reference=Open(OfdMerger.Build([new(control),new(control)]));Eq(6,merged.GetPageCount());for(var page=1;page<=6;page++){var box=merged.GetPageBox(page);Same(PageRasterizer.Render(reference,page,(int)box.Width*2,(int)box.Height*2),PageRasterizer.Render(merged,page,(int)box.Width*2,(int)box.Height*2));}
    }
}
