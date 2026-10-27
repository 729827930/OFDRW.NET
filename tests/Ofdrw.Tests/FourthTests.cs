using System.Text;
using System.Buffers.Binary;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class FourthTests
{
    public static readonly (string Name, Action Run)[] Cases =
    [
        ("real licensed CID CFF Chinese curves decode with per-FD local/global subroutines", CjkOutlines),
        ("TrueType simple outlines empty loca and composite translations are real", TtfOutlines),
        ("TrueType malformed loca repeated flags and composite cycles are bounded", TtfMalformed),
        ("CFF malformed header and INDEX offsets fail before outline execution", CffMalformed),
        ("real CJK font liga and kern produce UTF16 clusters and measured glyph origins", Shape),
        ("GPOS second value record skips overlapping pairs in glyph and class forms", PairRecords),
        ("aliased feature arrays and too-long ligatures consume the shaping budget", LayoutBudgets),
        ("simple shaping explicitly rejects combining RTL missing glyphs and huge input", ShapeUnsupported),
        ("supplementary Han before a ligature uses exact UTF16 cluster positions", Utf16Clusters),
        ("shaped OFD preserves original text with explicit cluster glyph mappings", ShapedWriter),
        ("mixed real CJK OTF text curved fill and PNG draw actual pixels", Draw),
        ("drawing refuses name-only fonts strokes arcs masks and unsupported object properties", Unsupported),
        ("repeated templates are bounded before reader scene materialization", SceneExpansion),
        ("empty unsupported page content is rejected before scene enumeration", EmptyUnsupported),
        ("PNG decoder validates CRC chunks dimensions and exact inflate extent", PngBounds),
        ("PNG decoder round trips RGB pixels and renderer honors image transformation", Image),
        ("text deltas repeated grammar and inherited origins are honored", TextPositions),
        ("malformed glyph mappings and repeated deltas are rejected", BadText)
    ];
    internal static byte[] CjkBytes => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LicensedFonts","OfdrwTestCJK-Regular.otf"));
    private static OfdReader Open(OfdPackageBuilder builder) { using var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream); }
    private static void CjkOutlines()
    {
        var font=SfntFont.Load(CjkBytes); Equal(true,font.IsCff);Equal((ushort)1000,font.UnitsPerEm);
        foreach(var r in "中文绘制测试é".EnumerateRunes()){var o=font.GetOutline(font.GetGlyphId(r.Value));Equal(true,o.Commands.Count>10);Equal('M',o.Commands[0].Operator);Equal('C',o.Commands[^1].Operator);}
        Equal(true,font.GetOutline(font.GetGlyphId('测')).Commands.Any(c=>c.Operator=='B'));
        Equal(0,font.GetOutline(font.GetGlyphId(' ')).Commands.Count);
    }
    private static int Table(byte[] b,string tag){for(var i=0;i<BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(4));i++){var at=12+i*16;if(System.Text.Encoding.ASCII.GetString(b,at,4)==tag)return (int)BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at+8));}throw new Exception("table missing");}
    private static void Put16(byte[] b,int at,int v)=>BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(at),unchecked((ushort)v));
    private static void Put32(byte[] b,int at,uint v)=>BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(at),v);
    private static void TtfOutlines()
    {
        var b=SyntheticFont.Create();var font=SfntFont.Load(b);Equal(5,font.GetOutline(1).Commands.Count);Equal(20d,font.GetOutline(1).Commands[0].Values[0]);
        var glyf=Table(b,"glyf");var loca=Table(b,"loca");Put16(b,glyf,65535);Put16(b,glyf+10,3);Put16(b,glyf+12,1);Put16(b,glyf+14,100);Put16(b,glyf+16,200);
        var compound=SfntFont.Load(b).GetOutline(0);Equal(100d,compound.Commands[0].Values[0]);Equal(200d,compound.Commands[0].Values[1]);
        Put32(b,loca,36);Equal(0,SfntFont.Load(b).GetOutline(0).Commands.Count);
        b=SyntheticFont.Create();glyf=Table(b,"glyf");loca=Table(b,"loca");Put16(b,glyf,0);Put32(b,loca+4,10);Equal(0,SfntFont.Load(b).GetOutline(0).Commands.Count);
    }
    private static void TtfMalformed()
    {
        var b=SyntheticFont.Create();Put32(b,Table(b,"loca")+8,uint.MaxValue);Throws<InvalidDataException>(()=>SfntFont.Load(b).GetOutline(1));
        b=SyntheticFont.Create();var at=Table(b,"glyf")+36;b[at+14]=9;b[at+15]=255;Throws<InvalidDataException>(()=>SfntFont.Load(b).GetOutline(1));
        b=SyntheticFont.Create();at=Table(b,"glyf");Put16(b,at,65535);Put16(b,at+10,3);Put16(b,at+12,0);Throws<InvalidDataException>(()=>SfntFont.Load(b).GetOutline(0));
    }
    private static void CffMalformed()
    {
        var b=CjkBytes;var at=Table(b,"CFF ");b[at]=2;Throws<NotSupportedException>(()=>SfntFont.Load(b).GetOutline(1));
        b=CjkBytes;at=Table(b,"CFF ");b[at+b[at+2]+3]=0;Throws<InvalidDataException>(()=>SfntFont.Load(b).GetOutline(1));
    }
    private static void Shape()
    {
        var f=SfntFont.Load(CjkBytes);var run=f.ShapeSimpleHorizontal("AV office",1000);Equal(7,run.Glyphs.Count);Equal(3,run.Glyphs[4].Utf16Length);Equal(4,run.Glyphs[4].Utf16Start);
        Equal(true,run.Glyphs[0].Advance<f.GetGlyphMetrics(f.GetGlyphId('A')).AdvanceWidth);
        Equal(6000d,f.ShapeSimpleHorizontal("中文绘制测试",1000,"hani").Advance);
    }
    internal static byte[] WithTable(byte[] input,string tag,byte[] replacement)
    {
        var tables=new SortedDictionary<string,byte[]>(StringComparer.Ordinal);var count=BinaryPrimitives.ReadUInt16BigEndian(input.AsSpan(4));
        for(var i=0;i<count;i++){var at=12+i*16;var name=System.Text.Encoding.ASCII.GetString(input,at,4);var offset=(int)BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(at+8));var length=(int)BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(at+12));tables[name]=input.AsSpan(offset,length).ToArray();}
        tables[tag]=replacement;var result=new byte[12+tables.Count*16+tables.Values.Sum(v=>(v.Length+3)&~3)];input.AsSpan(0,4).CopyTo(result);Put16(result,4,tables.Count);var cursor=12+tables.Count*16;var index=0;
        foreach(var(name,data)in tables){var at=12+index++*16;System.Text.Encoding.ASCII.GetBytes(name).CopyTo(result,at);Put32(result,at+8,(uint)cursor);Put32(result,at+12,(uint)data.Length);data.CopyTo(result,cursor);cursor+=(data.Length+3)&~3;}return result;
    }
    private static void LayoutHeader(byte[] b,string feature,int type)
    {
        Put32(b,0,0x10000);Put16(b,4,10);Put16(b,6,30);Put16(b,8,44);Put16(b,10,1);System.Text.Encoding.ASCII.GetBytes("DFLT").CopyTo(b,12);Put16(b,16,8);Put16(b,18,4);Put16(b,24,65535);Put16(b,26,1);
        Put16(b,30,1);System.Text.Encoding.ASCII.GetBytes(feature).CopyTo(b,32);Put16(b,36,8);Put16(b,40,1);Put16(b,44,1);Put16(b,46,4);Put16(b,48,type);Put16(b,52,1);Put16(b,54,8);
    }
    private static void PairRecords()
    {
        foreach(var classes in new[]{false,true})
        {
            var b=new byte[160];LayoutHeader(b,"kern",2);var sub=56;Put16(b,sub,classes?2:1);Put16(b,sub+4,4);Put16(b,sub+6,4);
            if(!classes)
            {
                Put16(b,sub+2,30);Put16(b,sub+8,2);Put16(b,sub+10,14);Put16(b,sub+12,22);
                Put16(b,70,1);Put16(b,72,2);Put16(b,74,-50);Put16(b,76,-20);Put16(b,78,1);Put16(b,80,1);Put16(b,82,-60);Put16(b,84,-30);Put16(b,86,1);Put16(b,88,2);Put16(b,90,1);Put16(b,92,2);
            }
            else
            {
                Put16(b,sub+2,72);Put16(b,sub+8,52);Put16(b,sub+10,62);Put16(b,sub+12,3);Put16(b,sub+14,3);
                Put16(b,92,-50);Put16(b,94,-20);Put16(b,100,-60);Put16(b,102,-30);
                foreach(var at in new[]{108,118}){Put16(b,at,1);Put16(b,at+2,1);Put16(b,at+4,2);Put16(b,at+6,1);Put16(b,at+8,2);}
                Put16(b,128,1);Put16(b,130,2);Put16(b,132,1);Put16(b,134,2);
            }
            var run=SfntFont.Load(WithTable(SyntheticFont.Create(),"GPOS",b)).ShapeSimpleHorizontal("ABA",1000);Equal(550d,run.Glyphs[0].Advance);Equal(680d,run.Glyphs[1].Advance);Equal(600d,run.Glyphs[2].Advance);
        }
    }
    private static void LayoutBudgets()
    {
        var b=new byte[4200];Put32(b,0,0x10000);Put16(b,4,10);Put16(b,6,2076);Put16(b,8,4136);Put16(b,10,1);System.Text.Encoding.ASCII.GetBytes("DFLT").CopyTo(b,12);Put16(b,16,8);Put16(b,18,4);Put16(b,24,65535);Put16(b,26,1024);
        Put16(b,2076,1);System.Text.Encoding.ASCII.GetBytes("liga").CopyTo(b,2078);Put16(b,2082,8);Put16(b,2086,1024);Put16(b,4136,1);Put16(b,4138,4);
        Throws<InvalidDataException>(()=>SfntFont.Load(WithTable(SyntheticFont.Create(),"GSUB",b)).ShapeSimpleHorizontal("A",1000));
        b=new byte[34000];LayoutHeader(b,"liga",4);Put16(b,56,1);Put16(b,58,8);Put16(b,60,1);Put16(b,62,14);Put16(b,64,1);Put16(b,66,1);Put16(b,68,1);Put16(b,70,16384);
        // All candidates alias one valid but too-long 256-component ligature.
        for(var j=0;j<16384;j++)Put16(b,72+j*2,32770);var lig=70+32770;Put16(b,lig,2);Put16(b,lig+2,256);
        Throws<InvalidDataException>(()=>SfntFont.Load(WithTable(SyntheticFont.Create(),"GSUB",b)).ShapeSimpleHorizontal(new string('A',128),1000));
    }
    private static void ShapeUnsupported()
    {
        var f=SfntFont.Load(CjkBytes);foreach(var text in new[]{"a\u0301","العربية","😀",new string('A',16385)}){if(text.Length>16384)Throws<InvalidDataException>(()=>f.ShapeSimpleHorizontal(text,10));else Throws<NotSupportedException>(()=>f.ShapeSimpleHorizontal(text,10));}
        Throws<NotSupportedException>(()=>f.ShapeSimpleHorizontal("A",10,"arab"));
    }
    private static void Utf16Clusters()
    {
        var b=SyntheticFont.Create();var cmap=Table(b,"cmap");var count=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(cmap+2));
        for(var i=0;i<count;i++)
        {
            var sub=cmap+(int)BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(cmap+8+i*8));if(BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(sub))!=12)continue;
            var n=BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(sub+12));for(var j=0;j<n;j++){var at=sub+16+j*12;if(BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at))==0x1f600){Put32(b,at,0x20000);Put32(b,at+4,0x20000);}}
        }
        var layout=new byte[80];LayoutHeader(layout,"liga",4);Put16(layout,56,1);Put16(layout,58,8);Put16(layout,60,1);Put16(layout,62,14);Put16(layout,64,1);Put16(layout,66,1);Put16(layout,68,1);Put16(layout,70,1);Put16(layout,72,4);Put16(layout,74,4);Put16(layout,76,2);Put16(layout,78,2);
        b=WithTable(b,"GSUB",layout);var text="𠀀AB";var run=SfntFont.Load(b).ShapeSimpleHorizontal(text,4);Equal(2,run.Glyphs.Count);Equal(2,run.Glyphs[1].Utf16Start);Equal(2,run.Glyphs[1].Utf16Length);
        var d=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,20,10));var f=d.AddEmbeddedFont("Own UTF16 test",b);d.AddPage().AddShapedText(text,new Box(1,1,18,8),f,4);
        using var r=Open(d.BuildPackage());var xml=r.GetPage(1).Objects.Single().ToXml();Equal(2,(int)xml.Elements(OfdXml.Namespace+"CGTransform").Last().Attribute("CodePosition")!);Equal(text,string.Concat(r.ExtractText()));_ = PageRasterizer.Render(r,1,100,50);
    }
    internal static FixedDocumentBuilder Document()
    {
        var d=new FixedDocumentBuilder(new DocumentInfo("real-cjk-test"),new Box(0,0,120,80));var f=d.AddEmbeddedFont("Ofdrw Test CJK",CjkBytes);var im=d.AddRgbImage(2,1,[255,0,0,0,255,0]);
        d.AddPage().AddShapedText("中文绘制测试",new Box(8,4,104,20),f,10,y:13,script:"hani")
            .AddShapedText("AV office",new Box(8,25,104,15),f,8,y:10)
            .AddPath(PathData.Parse("M 0 10 B 0 0 20 0 20 10 Q 10 24 0 10 C"),new Box(8,46,22,25),stroke:false,fill:true,fillColor:new(0,70,220))
            .AddImage(im,new Box(50,48,40,20));return d;
    }
    private static void ShapedWriter()
    {
        using var reader=Open(Document().BuildPackage());Equal("中文绘制测试AV office",string.Concat(reader.ExtractText()));var text=reader.GetPage(1).Objects.Where(g=>g.Kind=="TextObject").Last().ToXml();
        var mapping=text.Elements(OfdXml.Namespace+"CGTransform").Single(e=>(int)e.Attribute("CodeCount")! ==3);Equal(4,(int)mapping.Attribute("CodePosition")!);
        Equal("ffi",text.Elements(OfdXml.Namespace+"TextCode").Single(e=>e.Value=="ffi").Value);
    }
    private static void Draw()
    {
        var d=Document();using var reader=Open(d.BuildPackage());var pixels=PageRasterizer.Render(reader,1,960,640);Equal(true,pixels.Take(960*180*3).Any(v=>v==0));
        Equal((byte)255,pixels[(420*960+450)*3]);Equal((byte)0,pixels[(420*960+450)*3+1]);Equal((byte)255,pixels[(420*960+650)*3+1]);
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);d.Write(Path.Combine(dir,"drawing.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(dir,"drawing.png"),PngEncoder.EncodeRgb(960,640,pixels));
    }
    private static void Unsupported()
    {
        var d=new FixedDocumentBuilder();var f=d.AddFont("Missing");d.AddPage().AddText("A",Box.A4,f,4);using(var r=Open(d.BuildPackage()))Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,30,40));
        foreach(var path in new[]{"M 0 0 L 1 0 L 1 1 C","M 0 0 A 1 1 0 0 0 2 2 C"}){var w=new FixedDocumentBuilder();w.AddPage().AddPath(PathData.Parse(path),Box.A4,stroke:path.Contains('A')?false:true,fill:true);using var r=Open(w.BuildPackage());Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,30,40));}
        using var rr=Open(Document().BuildPackage());Throws<ArgumentOutOfRangeException>(()=>PageRasterizer.Render(rr,1,2000,2000));
        using var altered=TextReader("<TextCode X='1' Y='2'>A</TextCode>"," ReadDirection='90'");Throws<NotSupportedException>(()=>PageRasterizer.Render(altered,1,100,100));
    }
    private static void SceneExpansion()
    {
        var template=OfdXml.Element("Page",OfdXml.Element("Content",Enumerable.Range(0,50).Select(i=>OfdXml.Element("Layer",new XAttribute("ID",i+10)))));
        var host=OfdXml.Element("Page",Enumerable.Range(0,100).Select(_=>OfdXml.Element("Template",new XAttribute("TemplateID",2))),OfdXml.Element("Content"));
        var builder=new OfdPackageBuilder().AddXml("OFD.xml",new OfdRoot([new(new DocumentInfo("expanded"),"D.xml")]).ToXml())
            .AddXml("D.xml",new OfdDocument(100,new Box(0,0,4,4),[new(new OfdId(1),"P.xml")],templates:[new(new OfdId(2),"T.xml")]).ToXml())
            .AddXml("P.xml",OfdXml.Document(host)).AddXml("T.xml",OfdXml.Document(template));
        using var reader=Open(builder);Throws<InvalidDataException>(()=>reader.GetDrawingSequence(1));Throws<InvalidDataException>(()=>PageRasterizer.Render(reader,1,20,20));
    }
    private static void EmptyUnsupported()
    {
        foreach(var body in new[]{"<Content><Foreign/></Content>","<Content><f:Layer xmlns:f='urn:other'/></Content>","<Actions/>","<Content><Layer ID='2' Alpha='0'/></Content>"})
        {
            var builder=new OfdPackageBuilder().AddXml("OFD.xml",new OfdRoot([new(new DocumentInfo("empty"),"D.xml")]).ToXml())
                .AddXml("D.xml",new OfdDocument(2,new Box(0,0,4,4),[new(new OfdId(1),"P.xml")]).ToXml())
                .AddXml("P.xml",OfdXml.Parse("<Page xmlns='http://www.ofdspec.org/2016'>"+body+"</Page>"));
            using var reader=Open(builder);Throws<NotSupportedException>(()=>PageRasterizer.Render(reader,1,20,20));
        }
    }
    private static void PngBounds()
    {
        var png=PngEncoder.EncodeRgb(1,1,[1,2,3]);png[29]^=1;Throws<InvalidDataException>(()=>PngImage.Decode(png));Throws<NotSupportedException>(()=>PngImage.Decode(new byte[10]));
        var huge=PngEncoder.EncodeRgb(1,1,[0,0,0]);Put32(huge,16,uint.MaxValue);Put32(huge,20,uint.MaxValue);uint crc=0xffffffff;
        foreach(var v in huge.AsSpan(12,17)){crc^=v;for(var j=0;j<8;j++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}Put32(huge,29,~crc);Throws<InvalidDataException>(()=>PngImage.Decode(huge));
        var shortPng=PngEncoder.EncodeRgb(2,1,[0,0,0,0,0,0]);Array.Resize(ref shortPng,shortPng.Length-1);Throws<InvalidDataException>(()=>PngImage.Decode(shortPng));
    }
    private static void Image()
    {
        var bytes=new byte[]{255,0,0,0,255,0};var decoded=PngImage.Decode(PngEncoder.EncodeRgb(2,1,bytes));Equal(2,decoded.Width);Equal(true,decoded.Rgba.SequenceEqual(new byte[]{255,0,0,255,0,255,0,255}));
        var d=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,4,2));var id=d.AddRgbImage(2,1,bytes);d.AddPage().AddImage(id,new Box(0,0,4,2));using var r=Open(d.BuildPackage());var pixels=PageRasterizer.Render(r,1,4,2);Equal(true,pixels.Take(3).SequenceEqual(new byte[]{255,0,0}));Equal(true,pixels.Skip(9).Take(3).SequenceEqual(new byte[]{0,255,0}));
    }
    private static OfdReader TextReader(string codes,string attributes="")
    {
        var root=new OfdRoot([new(new DocumentInfo("positions"),"D.xml")]);var document=new OfdDocument(4,new Box(0,0,20,20),[new(new OfdId(1),"P.xml")],["R.xml"]);
        var p=new OfdPackageBuilder().AddXml("OFD.xml",root.ToXml()).AddXml("D.xml",document.ToXml()).AddXml("R.xml",OfdResources.CreateFonts([new(new OfdId(4),"Synthetic",FontFile:"f.ttf")],"."))
            .AddPart("f.ttf",SyntheticFont.Create()).AddXml("P.xml",OfdXml.Parse("<Page xmlns='http://www.ofdspec.org/2016'><Content><Layer ID='2'><TextObject ID='3' Boundary='0 0 20 20' Font='4' Size='2'"+attributes+">"+codes+"</TextObject></Layer></Content></Page>"));return Open(p);
    }
    private static void TextPositions()
    {
        using var a=TextReader("<TextCode X='1' Y='3' DeltaX='g 2 3'>AAA</TextCode><TextCode Y='6'>A</TextCode>");var pixels=PageRasterizer.Render(a,1,200,200);Equal((byte)0,pixels[(20*200+12)*3]);Equal((byte)0,pixels[(20*200+72)*3]);Equal((byte)0,pixels[(50*200+12)*3]);Equal((byte)255,pixels[(50*200+72)*3]);
    }
    private static void BadText()
    {
        foreach(var body in new[]{"<TextCode X='1' Y='3' DeltaX='g 99999999 1'>AA</TextCode>","<CGTransform CodePosition='0' CodeCount='3'><Glyphs>1</Glyphs></CGTransform><TextCode>A</TextCode>","<CGTransform CodePosition='1' CodeCount='1'><Glyphs>1</Glyphs></CGTransform><TextCode>😀A</TextCode>"}){using var r=TextReader(body);Throws<InvalidDataException>(()=>PageRasterizer.Render(r,1,100,100));}
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
