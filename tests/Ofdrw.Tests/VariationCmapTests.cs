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
internal static class VariationCmapTests
{
    internal static readonly (string, Action)[] Cases = [
        ("Unicode variation sequences resolve default and non-default BMP and supplementary glyphs", Maps),
        ("Variation shaping retains UTF16 clusters and refuses undeclared or isolated selectors", Clusters),
        ("Variation cmap malformed offsets ranges ordering glyphs and aggregate budgets refuse", Invalid),
        ("Chinese variation glyphs preserve source text and explicit outlines through PDF SVG edit merge", Documents),
        ("SVG whole-code glyph clusters need no delta but multiple glyph positions remain strict", SvgOffsets)
    ];
    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf"));
    static string Asset => Path.Combine(ThirdTests.AssetDirectory,"variation-cmap");
    static void Yes(bool value){if(!value)throw new Exception("Variation cmap assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected UVS refusal");}
    static OfdReader Open(OfdPackageBuilder package){using var m=new MemoryStream();package.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Maps()
    {
        var bytes=Font();var original=bytes.ToArray();var f=SfntFont.Load(bytes);
        foreach(var(cp,vs,g)in new[]{(0x41,0xfe00,1),(0x4e00,0xe0100,2),(0x4e8c,0xe0100,6),(0x4e00,0xe0101,5),(0x20000,0xe0101,7),(0x20000,0xe01ef,4)})Yes(f.GetGlyphId(cp,vs)==g);
        Yes(f.GetGlyphId(0x4e00)==2&&f.GetGlyphId(0x4e00,0xfe00)==0&&f.GetGlyphId(0x4e00,0xe0102)==0);
        Reject(()=>f.GetGlyphId(0xd800,0xfe00));Reject(()=>f.GetGlyphId(0x41,0x41));Reject(()=>f.GetGlyphId(0xe0100,0xfe00));Same(bytes,original);
        var plain=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LegacyKern/none.ttf"));Yes(SfntFont.Load(plain).GetGlyphId(0x41,0xfe00)==0);
    }
    const string Text="一\U000E0101二\U000E0100\U00020000\U000E0101A\uFE00";
    static void Clusters()
    {
        var f=SfntFont.Load(Font());var run=f.ShapeSimpleHorizontal(Text,1000,"hani");Yes(run.Glyphs.Count==4&&run.Advance==2760);
        var starts=new[]{0,3,6,10};var lengths=new[]{3,3,4,2};var ids=new[]{5,6,7,1};
        for(var i=0;i<4;i++)Yes(run.Glyphs[i].GlyphId==ids[i]&&run.Glyphs[i].Utf16Start==starts[i]&&run.Glyphs[i].Utf16Length==lengths[i]);
        foreach(var s in new[]{"\uFE00","一\U000E0102","一\U000E0101\U000E0100","一\ud800","\udc00","A\u0301"})Reject(()=>f.ShapeSimpleHorizontal(s,10,"hani"));
        Yes(f.ShapeSimpleHorizontal("",10).Glyphs.Count==0);Reject(()=>f.ShapeSimpleHorizontal(new string('A',16385),10));
        Directory.CreateDirectory(Asset);var rows=new[]{Text,"一\U000E0100","一\U000E0101","二\U000E0100","\U00020000\U000E01EF","\U00020000\U000E0101","A\uFE00","一二A"}.Select(text=>new{text,glyphs=f.ShapeSimpleHorizontal(text,1000,"hani").Glyphs}).ToArray();File.WriteAllText(Path.Combine(Asset,"shapes.json"),JsonSerializer.Serialize(rows));
    }
    static int U16(byte[] b,int p)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p));
    static int U32(byte[] b,int p)=>checked((int)BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(p)));
    static void W(byte[] b,int p,int v)=>BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(p),checked((ushort)v));
    static void L(byte[] b,int p,int v)=>BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(p),checked((uint)v));
    static void T(byte[] b,int p,int v){b[p]=(byte)(v>>16);b[p+1]=(byte)(v>>8);b[p+2]=(byte)v;}
    static byte[] Cmap(){var b=Font();for(var i=0;i<U16(b,4);i++){var p=12+16*i;if(System.Text.Encoding.ASCII.GetString(b,p,4)=="cmap")return b.AsSpan(U32(b,p+8),U32(b,p+12)).ToArray();}throw new Exception("No cmap");}
    static byte[] Sub(int format){var c=Cmap();for(var i=0;i<U16(c,2);i++){var p=U32(c,8+i*8);if(U16(c,p)==format)return c.AsSpan(p,U32(c,p+(format==14?2:4))).ToArray();}throw new Exception("No subtable");}
    static byte[] With(byte[] variation,bool duplicate=false)
    {
        var basic=Sub(12);var header=duplicate?28:20;var c=new byte[header+basic.Length+variation.Length];W(c,2,duplicate?3:2);W(c,4,0);W(c,6,5);L(c,8,header+basic.Length);W(c,12,3);W(c,14,10);L(c,16,header);
        if(duplicate){W(c,20,0);W(c,22,5);L(c,24,header+basic.Length);}basic.CopyTo(c,header);variation.CopyTo(c,header+basic.Length);return FourthTests.WithTable(Font(),"cmap",c);
    }
    static void Invalid()
    {
        var original=Sub(14);
        void Bad(Action<byte[]> change){var b=original.ToArray();change(b);var f=SfntFont.Load(With(b));Yes(f.GetGlyphId(0x41)==1);Reject(()=>f.GetGlyphId(0x41,0xfe00));}
        Bad(b=>W(b,0,13));Bad(b=>L(b,2,9));Bad(b=>L(b,2,int.MaxValue));Bad(b=>L(b,6,65537));Bad(b=>T(b,10,0x1234));Bad(b=>T(b,21,0xfe00));Bad(b=>L(b,13,10));Bad(b=>L(b,17,int.MaxValue));
        var def=U32(original,13);Bad(b=>L(b,def,65536));Bad(b=>T(b,def+4,0xd800));Bad(b=>{T(b,def+4,0x10ffff);b[def+7]=1;});
        var map=U32(original,39);Bad(b=>W(b,map+7,8));Bad(b=>T(b,map+9,0x4e00));Bad(b=>T(b,map+4,0xdfff));
        // Selector E0100 has default U+4E00 and a non-default U+4E8C: make them overlap.
        var map2=U32(original,28);Bad(b=>T(b,map2+4,0x4e00));
        for(var n=0;n<original.Length;n++){var b=original[..n];Reject(()=>SfntFont.Load(With(b)).GetGlyphId(0x41,0xfe00));}
        Reject(()=>SfntFont.Load(With(original,true)).GetGlyphId(0x41,0xfe00));
        // Four selectors, three default ranges and three non-default mappings = ten aggregate records.
        Yes(SfntFont.Load(Font(),new(MaxCmapGroups:10)).GetGlyphId(0x4e00,0xe0101)==5);
        Reject(()=>SfntFont.Load(Font(),new(MaxCmapGroups:9)).GetGlyphId(0x4e00,0xe0101));
        var d=new FixedDocumentBuilder(new("UVS refusal"));var font=d.AddEmbeddedFont("Owned UVS",Font());var p=d.AddPage();Reject(()=>p.AddShapedText("一\U000E0102",new(0,0,20,20),font,5,script:"hani"));using var r=Open(d.BuildPackage());Yes(r.GetPage(1).TextObjects.Count==0);
    }
    static OfdPackageBuilder Document(bool control)
    {
        var d=new FixedDocumentBuilder(new("ivs216",Title:"中文异体字表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var id=d.AddEmbeddedFont("Owned variation font",Font());var cjk=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate();t.AddText("中文表单",new(5,3,65,10),cjk,5,y:7);
        for(var page=0;page<2;page++)
        {
            var p=d.AddPage().UseTemplate(t.Id);var box=new Box(5,18,65,35);var style=new GraphicStyle(Alpha:211,FillColor:new([40,80,160]));
            if(!control)p.AddOrientedShapedText(Text,box,id,8,page*90,x:3,y:10,style:style,script:"hani");
            else
            {
                var starts=new[]{0,3,6,10};var lengths=new[]{3,3,4,2};var glyphs=new[]{5,6,7,1};var x=3d;
                for(var i=0;i<4;i++){p.AddOrientedText(Text.Substring(starts[i],lengths[i]),box,id,8,page*90,x:x,y:10,style:style).SetLastTextGlyphTransforms([new(0,[(ushort)glyphs[i]],lengths[i])]);x+=(500+glyphs[i]*40)*.008;}
            }
        }
        return d.BuildPackage();
    }
    static void Documents()
    {
        Directory.CreateDirectory(Asset);Document(false).Write(Path.Combine(Asset,"source.ofd"),overwrite:true);Document(true).Write(Path.Combine(Asset,"control.ofd"),overwrite:true);
        using var a=Open(Document(false));using var c=Open(Document(true));using var ar=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var cr=Open(new OfdEditor(c,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var am=Open(OfdMerger.Build([new(a),new(ar)]));using var cm=Open(OfdMerger.Build([new(c),new(cr)]));
        foreach(var(left,right)in new[]{(a,c),(ar,cr),(am,cm)})for(var page=1;page<=left.GetPageCount();page++){Same(PageRasterizer.Render(left,page,160,120),PageRasterizer.Render(right,page,160,120));Yes(string.Concat(left.GetPage(page).TextObjects.SelectMany(x=>x.Codes).Select(x=>x.Text)).Contains(Text));_=PdfExporter.Build(left);_=SvgPageExporter.Build(left,page);}
    }
    static void SvgOffsets()
    {
        OfdPackageBuilder Build(int mode)
        {
            var d=new FixedDocumentBuilder(new("SVG cluster"));var id=d.AddEmbeddedFont("Owned UVS",Font());var p=d.AddPage();p.AddText("AA",new(0,0,30,20),id,5,advances:mode==4?[3d]:null);
            if(mode is 1 or 2)p.SetLastTextGlyphTransforms([new(0,[1],2)]);
            if(mode is 3 or 4)p.SetLastTextGlyphTransforms([new(0,[1]),new(1,[1])]);
            if(mode==4)return d.BuildPackage();
            // The writer intentionally supplies automatic deltas. Remove them
            // in this external-wire fixture to test absent-offset admission.
            using var stream=new MemoryStream();d.BuildPackage().Write(stream);stream.Position=0;using var zip=new System.IO.Compression.ZipArchive(stream);var result=new OfdPackageBuilder();
            foreach(var entry in zip.Entries)
            {
                using var input=entry.Open();using var content=new MemoryStream();input.CopyTo(content);var data=content.ToArray();
                if(entry.FullName.EndsWith("Content.xml",StringComparison.Ordinal)){var xml=OfdXml.Parse(System.Text.Encoding.UTF8.GetString(data));foreach(var code in xml.Descendants(OfdXml.Namespace+"TextCode")){code.Attribute("DeltaX")?.Remove();code.Attribute("DeltaY")?.Remove();}if(mode==2)xml.Descendants(OfdXml.Namespace+"Glyphs").Single().Value="65534";data=OfdXml.Serialize(xml);}
                result.AddPart(entry.FullName,data);
            }
            return result;
        }
        foreach(var mode in new[]{0,2,3}){using var r=Open(Build(mode));Reject(()=>SvgPageExporter.Build(r,1));}
        foreach(var mode in new[]{1,4}){using var r=Open(Build(mode));_=SvgPageExporter.Build(r,1);}
    }
}
