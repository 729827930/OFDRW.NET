using System.Buffers.Binary;
using System.Text.Json;
using Ofdrw.Font;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;
internal static class LegacyKernTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Legacy kern spacing applies after ligatures with additive and override semantics",Spacing),
        ("Legacy kern malformed range order glyph flags and table budgets refuse",Invalid),
        ("Legacy kern is TrueType only and GPOS precedence remains unchanged",Precedence),
        ("Chinese form shaped legacy kern preserves explicit positions through PDF SVG edit merge",Documents)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures/LegacyKern");
    static byte[] Font(string name)=>File.ReadAllBytes(Path.Combine(Root,name+".ttf"));
    static void Yes(bool v){if(!v)throw new Exception("Legacy kern assertion failed");}
    static void Same(byte[] a,byte[] b){if(!a.AsSpan().SequenceEqual(b))throw new Exception("Legacy kern pixels differ");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected legacy kern refusal");}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Spacing()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"legacy-kern");Directory.CreateDirectory(dir);var results=new List<object>();
        foreach(var(name,expected)in new[]{("basic",480d),("additive",450d),("override",575d)})
        {
            var bytes=Font(name);var snapshot=bytes.ToArray();var f=SfntFont.Load(bytes);var av=f.ShapeSimpleHorizontal("AV",1000);Yes(av.Glyphs[0].Advance==expected&&av.Advance==expected+600);var ava=f.ShapeSimpleHorizontal("AVA",1000);Yes(ava.Glyphs[1].Advance==(name=="override"?600:520));var lig=f.ShapeSimpleHorizontal("office",1000);Yes(lig.Glyphs.Count==4&&lig.Glyphs[1].Utf16Length==3&&lig.Glyphs[1].Advance==960);Same(snapshot,bytes);
            foreach(var text in new[]{"AV","AVA","To","office","AV office","Toto AVA"}){var run=f.ShapeSimpleHorizontal(text,1000);results.Add(new{name,text,glyphs=run.Glyphs,advance=run.Advance});}
        }
        File.WriteAllText(Path.Combine(dir,"shapes.json"),JsonSerializer.Serialize(results));
    }
    static byte[] Kern(byte[] font)=>TableBytes(font,"kern");
    static byte[] TableBytes(byte[] font,string tag){var count=BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));for(var i=0;i<count;i++){var r=12+i*16;if(System.Text.Encoding.ASCII.GetString(font,r,4)==tag)return font.AsSpan((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(r+8)),(int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(r+12))).ToArray();}throw new Exception("Missing test kern");}
    static void Put(byte[] b,int at,int v)=>BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(at),unchecked((ushort)v));
    static void Invalid()
    {
        var font=Font("basic");var original=Kern(font);
        foreach(var at in new[]{0,4,6,8,10,12,14,16,18,20})
        {var b=original.ToArray();Put(b,at,at is 0 or 4?1:65535);Reject(()=>SfntFont.Load(FourthTests.WithTable(font,"kern",b)).ShapeSimpleHorizontal("AV",10));}
        foreach(var coverage in new[]{0,3,5,17,257,513}){var b=original.ToArray();Put(b,8,coverage);Reject(()=>SfntFont.Load(FourthTests.WithTable(font,"kern",b)).ShapeSimpleHorizontal("AV",10));}
        var many=original.ToArray();Put(many,2,33);Reject(()=>SfntFont.Load(FourthTests.WithTable(font,"kern",many)).ShapeSimpleHorizontal("AV",10));
        var duplicate=original.ToArray();duplicate.AsSpan(18,4).CopyTo(duplicate.AsSpan(24,4));Reject(()=>SfntFont.Load(FourthTests.WithTable(font,"kern",duplicate)).ShapeSimpleHorizontal("AV",10));
        for(var n=0;n<original.Length;n++)Reject(()=>SfntFont.Load(FourthTests.WithTable(font,"kern",original[..n])).ShapeSimpleHorizontal("AV",10));
        Reject(()=>SfntFont.Load(FourthTests.WithTable(font,"kern",original.Concat(new byte[]{0}).ToArray())).ShapeSimpleHorizontal("AV",10));Reject(()=>SfntFont.Load(font).ShapeSimpleHorizontal(new string('A',16385),10));
        // Zero-pair tables are valid, including the exact subtable-count boundary.
        var empty=new byte[4+32*14];Put(empty,2,32);for(var i=0;i<32;i++){Put(empty,4+i*14+2,14);Put(empty,4+i*14+4,1);}Yes(SfntFont.Load(FourthTests.WithTable(font,"kern",empty)).ShapeSimpleHorizontal("AV",1000).Advance==1200);
        // A metrics-only synthetic 300-glyph font lets otherwise valid sorted
        // tables reach the aggregate pair limit before any malformed field.
        var maxp=TableBytes(font,"maxp");Put(maxp,4,300);var hhea=TableBytes(font,"hhea");Put(hhea,34,300);var hmtx=new byte[1200];for(var i=0;i<300;i++)Put(hmtx,i*4,600);
        var wide=FourthTests.WithTable(FourthTests.WithTable(FourthTests.WithTable(font,"maxp",maxp),"hhea",hhea),"hmtx",hmtx);
        byte[] Repeated(int count){const int pairs=3300,length=14+6*pairs;var b=new byte[4+count*length];Put(b,2,count);for(var i=0;i<count;i++){var start=4+i*length;Put(b,start+2,length);Put(b,start+4,1);Put(b,start+6,pairs);Put(b,start+8,2048*6);Put(b,start+10,11);Put(b,start+12,(pairs-2048)*6);for(var j=0;j<pairs;j++){Put(b,start+14+j*6,j/300);Put(b,start+16+j*6,j%300);}}return b;}
        Yes(SfntFont.Load(FourthTests.WithTable(wide,"kern",Repeated(19))).ShapeSimpleHorizontal("AV",1000).Advance==1200);
        try{SfntFont.Load(FourthTests.WithTable(wide,"kern",Repeated(20))).ShapeSimpleHorizontal("AV",1000);throw new Exception("Pair budget accepted");}catch(InvalidDataException e){Yes(e.Message=="Legacy kern pair limit exceeded.");}
        var d=new FixedDocumentBuilder(new("kern-refusal"));var bad=original.ToArray();Put(bad,8,3);var id=d.AddEmbeddedFont("Bad flags",FourthTests.WithTable(font,"kern",bad));var page=d.AddPage();Reject(()=>page.AddShapedText("AV",new(0,0,30,20),id,5));using var r=Open(d.BuildPackage());Yes(r.GetPage(1).TextObjects.Count==0);
    }
    static void Precedence()
    {
        Yes(SfntFont.Load(Font("none")).ShapeSimpleHorizontal("AV",1000).Advance==1200);Yes(SfntFont.Load(Font("gpos")).ShapeSimpleHorizontal("AV",1000).Advance==1000);
        var cff=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));var changed=FourthTests.WithTable(cff,"kern",Kern(Font("basic")));
        // Rename the GPOS directory entry in this negative fixture only: no GPOS fallback can mask the CFF admission check.
        var count=BinaryPrimitives.ReadUInt16BigEndian(changed.AsSpan(4));for(var i=0;i<count;i++){var at=12+16*i;if(System.Text.Encoding.ASCII.GetString(changed,at,4)=="GPOS")System.Text.Encoding.ASCII.GetBytes("xxxx").CopyTo(changed,at);}
        Reject(()=>SfntFont.Load(changed).ShapeSimpleHorizontal("AV",10));
    }
    static OfdPackageBuilder Document(bool control)
    {
        var d=new FixedDocumentBuilder(new("kern214",Title:"中文表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("Owned legacy kern",Font("basic"));var cjk=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate();t.AddText("中文表单",new(5,3,65,10),cjk,5,y:7);
        for(var i=0;i<2;i++)
        {
            var p=d.AddPage().UseTemplate(t.Id);var b=new Box(5,20,65,25);var style=new GraphicStyle(Transform:new(1,.1,-.1,1,1,0),Alpha:211,FillColor:new([40,80,160]));
            if(!control)p.AddOrientedShapedText("AVA",b,font,10,i*90,x:3,y:15,style:style);
            else p.AddOrientedText("AVA",b,font,10,i*90,x:3,y:15,advances:new[]{4.8,5.2},style:style);
        }
        return d.BuildPackage();
    }
    static void Documents()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"legacy-kern");Directory.CreateDirectory(dir);Document(false).Write(Path.Combine(dir,"source.ofd"),overwrite:true);Document(true).Write(Path.Combine(dir,"control.ofd"),overwrite:true);
        using var a=Open(Document(false));using var c=Open(Document(true));using var ar=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var cr=Open(new OfdEditor(c,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var am=Open(OfdMerger.Build([new(a),new(ar)]));using var cm=Open(OfdMerger.Build([new(c),new(cr)]));foreach(var(left,right)in new[]{(a,c),(ar,cr),(am,cm)}){for(var n=1;n<=left.GetPageCount();n++)Same(PageRasterizer.Render(left,n,160,120),PageRasterizer.Render(right,n,160,120));_=PdfExporter.Build(left);_=SvgPageExporter.Build(left,1);}
    }
}
