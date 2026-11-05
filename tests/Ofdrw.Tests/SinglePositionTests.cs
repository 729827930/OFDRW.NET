using System.Buffers.Binary;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
internal static class SinglePositionTests
{
    internal static readonly(string,Action)[] Cases=[("GPOS single positioning includes final and sole glyph with signed placement",Positioning),
        ("GPOS single extension and mixed pair lookups retain order and liga clusters",Combination),
        ("GPOS single malformed coverage counts formats flags and truncated records refuse",Invalid),
        ("GPOS single declared unsupported vertical and device records refuse without writer append",Unsupported),
        ("Shaped single-position Chinese form preserves glyph origins and original text",Documents)];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures/SinglePosition");
    static byte[] Font(string n)=>File.ReadAllBytes(Path.Combine(Root,n+".ttf"));
    static void Yes(bool b){if(!b)throw new Exception("Single positioning assertion failed");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-10)throw new Exception($"Expected{a};actual{b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected single positioning refusal");}
    static void Positioning()
    {
        var f=SfntFont.Load(Font("single1"));foreach(var text in new[]{"A","V","AVA"}){var s=f.ShapeSimpleHorizontal(text,1000);Yes(s.Glyphs.Count==text.Length);foreach(var g in s.Glyphs){Near(640,g.Advance);Near(20,g.OffsetX);Near(-30,g.OffsetY);}Near(640*text.Length,s.Advance);}
        Near(6.4,f.ShapeSimpleHorizontal("A",10).Advance);Yes(f.ShapeSimpleHorizontal("",10).Glyphs.Count==0);
    }
    static void Combination()
    {
        var z=SfntFont.Load(Font("subtables")).ShapeSimpleHorizontal("AV",1000);Near(600,z.Glyphs[0].Advance);Near(0,z.Glyphs[0].OffsetX);Near(550,z.Glyphs[1].Advance);
        var dir=Path.Combine(ThirdTests.AssetDirectory,"single-position");Directory.CreateDirectory(dir);var rows=new List<object>();
        foreach(var name in new[]{"single1","single2","extension","mixed","subtables"})foreach(var text in new[]{"A","V","AVA","office","AV office","Toto AVA"})
        {
            var bytes=Font(name);var hash=System.Security.Cryptography.SHA256.HashData(bytes);var f=SfntFont.Load(bytes);var run=f.ShapeSimpleHorizontal(text,1000);
            if(name=="mixed"&&text=="AVA"){Near(560,run.Glyphs[0].Advance);Near(490,run.Glyphs[1].Advance);Near(640,run.Glyphs[2].Advance);}
            if(text=="office"){Yes(run.Glyphs.Count==4&&run.Glyphs[1].Utf16Length==3);Near(name=="single1"?1000:name=="mixed"?985:1025,run.Glyphs[1].Advance);}
            Yes(hash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(bytes)));rows.Add(new{name,text,glyphs=run.Glyphs,advance=run.Advance});
        }
        File.WriteAllText(Path.Combine(dir,"shapes.json"),JsonSerializer.Serialize(rows));
    }
    static byte[] Table(byte[] f,string name="GPOS"){for(var i=0;i<BinaryPrimitives.ReadUInt16BigEndian(f.AsSpan(4));i++){var at=12+16*i;if(System.Text.Encoding.ASCII.GetString(f,at,4)==name)return f.AsSpan((int)BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(at+8)),(int)BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(at+12))).ToArray();}throw new Exception("GPOS absent");}
    static int Word(byte[] b,int at)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    static void Put(byte[] b,int at,int v)=>BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(at),checked((ushort)v));
    static (int Lookup,int Sub) Offsets(byte[] b){var list=Word(b,8);var lookup=list+Word(b,list+2);return(lookup,lookup+Word(b,lookup+6));}
    static void Invalid()
    {
        var f=Font("single2");var b=Table(f);var(l,s)=Offsets(b);Yes(Word(b,s)==2);
        foreach(var(field,value)in new[]{(s,3),(s+2,65535),(s+6,0),(s+6,65535),(l+2,1)}){var bad=b.ToArray();Put(bad,field,value);Refuse(()=>SfntFont.Load(FourthTests.WithTable(f,"GPOS",bad)).ShapeSimpleHorizontal("AVA",10));}
        for(var n=0;n<b.Length;n++)Refuse(()=>SfntFont.Load(FourthTests.WithTable(f,"GPOS",b[..n])).ShapeSimpleHorizontal("AVA",10));
        Refuse(()=>SfntFont.Load(f).ShapeSimpleHorizontal(new string('A',16385),10));
        // Same value array addressed through Coverage format2, including strict cardinality.
        var range=b.Concat(new byte[16]).ToArray();var at=b.Length;Put(range,s+2,at-s);Put(range,at,2);Put(range,at+2,2);
        var metrics=SfntFont.Load(f);var a=metrics.GetGlyphId('A');var v=metrics.GetGlyphId('V');var ffi=metrics.ShapeSimpleHorizontal("ffi",1000).Glyphs[0].GlyphId;
        Put(range,at+4,a);Put(range,at+6,v);Put(range,at+8,0);Put(range,at+10,ffi);Put(range,at+12,ffi);Put(range,at+14,2);
        var run=SfntFont.Load(FourthTests.WithTable(f,"GPOS",range)).ShapeSimpleHorizontal("AVA",1000);Near(640,run.Glyphs[0].Advance);Near(550,run.Glyphs[1].Advance);
        var wrong=range.ToArray();Put(wrong,at+14,1);Refuse(()=>SfntFont.Load(FourthTests.WithTable(f,"GPOS",wrong)).ShapeSimpleHorizontal("A",10));
        wrong=range.ToArray();Put(wrong,s+6,2);Refuse(()=>SfntFont.Load(FourthTests.WithTable(f,"GPOS",wrong)).ShapeSimpleHorizontal("A",10));
        // A valid large zero-value coverage consumes actual scan work, even at size zero records.
        var maxp=Table(f,"maxp");Put(maxp,4,300);var hhea=Table(f,"hhea");Put(hhea,34,300);var hmtx=new byte[1200];for(var i=0;i<300;i++)Put(hmtx,4*i,600);
        var wide=FourthTests.WithTable(FourthTests.WithTable(FourthTests.WithTable(f,"maxp",maxp),"hhea",hhea),"hmtx",hmtx);
        var budget=b.Concat(new byte[604]).ToArray();Put(budget,s,1);Put(budget,s+2,b.Length-s);Put(budget,s+4,0);Put(budget,b.Length,1);Put(budget,b.Length+2,300);for(var i=0;i<300;i++)Put(budget,b.Length+4+i*2,i);
        try{SfntFont.Load(FourthTests.WithTable(wide,"GPOS",budget)).ShapeSimpleHorizontal(new string('A',16384),10);throw new Exception("Uncharged single coverage work");}catch(InvalidDataException e){Yes(e.Message=="Shaping coverage work limit exceeded.");}

    }
    static void Unsupported()
    {
        var f=Font("single1");var b=Table(f);var(_,s)=Offsets(b);
        foreach(var format in new[]{8,16,256}){var bad=b.ToArray();Put(bad,s+4,format);var d=new FixedDocumentBuilder(new("single-refusal"));var id=d.AddEmbeddedFont("bad",FourthTests.WithTable(f,"GPOS",bad));var p=d.AddPage();Refuse(()=>p.AddShapedText("A",new(0,0,30,20),id,5));using var r=Open(d.BuildPackage());Yes(r.GetPage(1).TextObjects.Count==0);}
    }
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static OfdPackageBuilder Doc(bool control)
    {
        var d=new FixedDocumentBuilder(new("single225",Title:"中文表单字形定位",CreationDate:new(2026,11,5)),new(0,0,80,60));var id=d.AddEmbeddedFont("Owned positioning",Font("mixed"));var cjk=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate();t.AddText("中文表单",new(5,2,65,15),cjk,5);
        for(var turn=0;turn<2;turn++)
        {
            var p=d.AddPage().UseTemplate(t.Id);var box=new Box(5,20,65,30);var style=new GraphicStyle(Transform:new(1,.1,-.1,1,0,0),FillColor:new([40,80,160]),Alpha:211);
            if(!control)p.AddOrientedShapedText("AVA",box,id,10,turn*90,x:3,y:15,style:style);
            else p.AddPositionedText("AVA",box,id,10,new(3.2,14.7),[5.3,5.2],[.5,-.5],charDirection:turn*90,style:style);
        }
        return d.BuildPackage();
    }
    static void Documents()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"single-position");Directory.CreateDirectory(dir);Doc(false).Write(Path.Combine(dir,"source.ofd"),overwrite:true);Doc(true).Write(Path.Combine(dir,"control.ofd"),overwrite:true);
        using var a=Open(Doc(false));using var b=Open(Doc(true));for(var i=1;i<=2;i++)Yes(PageRasterizer.Render(a,i,160,120).SequenceEqual(PageRasterizer.Render(b,i,160,120)));_=PdfExporter.Build(a);_=SvgPageExporter.Build(a,1);
    }
}
