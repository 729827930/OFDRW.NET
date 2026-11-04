using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class SixtyFirstTests
{
    internal static readonly (string Name,Action Run)[] Cases=
    [
        ("BMP24 DWORD padding and either row order decode into exact opaque top-down RGB",Rows),
        ("BMP32 BI_RGB reserved X bytes cannot become alpha",Bgrx),
        ("BMP header dimensions extents image size and reserved fields reject malformed bytes",Malformed),
        ("BMP direct-color optimization palettes masks compressed modes and alternate headers refuse",Unsupported),
        ("BMP input pixel work limits precede allocation and do not mutate caller bytes",Budgets),
        ("BMP builder registration snapshots and failures leave resource identity unchanged",Registration),
        ("BMP page and mixed cell flow retain decoded source pixels and caller snapshots",Flow),
        ("BMP resources survive quarter-turn editing and collision-safe merge",EditMerge),
        ("cached shared image paths still enforce each declared codec and accept null aliases",Cache),
        ("BMP corruption refuses render PDF and unchanged output streams repeatedly",Refusal)
    ];
    internal static byte[] Bmp(int w=3,int h=2,int bits=24,bool top=false)
    {
        var stride=(w*(bits/8)+3)&~3;var b=new byte[54+stride*h];b[0]=66;b[1]=77;Put(b,2,b.Length);Put(b,10,54);Put(b,14,40);Put(b,18,w);Put(b,22,top?-h:h);b[26]=1;b[28]=(byte)bits;Put(b,34,stride*h);
        for(var y=0;y<h;y++)for(var x=0;x<w;x++){var at=54+(top?y:h-1-y)*stride+x*(bits/8);b[at]=(byte)(120+x);b[at+1]=(byte)(40+y);b[at+2]=(byte)(20+x+y);if(bits==32)b[at+3]=(byte)((x+y)%2==0?0:73);}
        return b;
    }
    private static void Put(byte[]b,int at,int v)=>BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at),v);
    private static void Rows()
    {
        foreach(var w in new[]{1,2,3,5})foreach(var top in new[]{false,true})
        {var b=Bmp(w,2,24,top);var stride=(w*3+3)&~3;for(var y=0;y<2;y++)for(var p=w*3;p<stride;p++)b[54+y*stride+p]=99;var d=BmpDecoder.Decode(b);Eq(w,d.Width);Eq(2,d.Height);for(var y=0;y<2;y++)for(var x=0;x<w;x++){var at=(y*w+x)*4;Eq((byte)(20+x+y),d.Rgba[at]);Eq((byte)(40+y),d.Rgba[at+1]);Eq((byte)(120+x),d.Rgba[at+2]);Eq((byte)255,d.Rgba[at+3]);}}
        var zeroSize=Bmp();Put(zeroSize,34,0);Eq(true,BmpDecoder.Decode(zeroSize).Rgba.SequenceEqual(BmpDecoder.Decode(Bmp()).Rgba));
    }
    private static void Bgrx(){foreach(var top in new[]{false,true})Eq(true,BmpDecoder.Decode(Bmp(bits:32,top:top)).Rgba.SequenceEqual(BmpDecoder.Decode(Bmp()).Rgba));}
    private static void Malformed()
    {
        var fields=new(int At,int Value)[]{(2,0),(6,1),(18,0),(18,-1),(18,int.MaxValue),(22,0),(22,int.MinValue),(26,2),(34,1)};
        foreach(var f in fields){var b=Bmp();Put(b,f.At,f.Value);Throws(()=>BmpDecoder.Decode(b));}
        for(var n=0;n<54;n++)Throws(()=>BmpDecoder.Decode(Bmp().AsSpan(0,n)));
        var shortData=Bmp()[..^1];Put(shortData,2,shortData.Length);Throws(()=>BmpDecoder.Decode(shortData));var trailing=Bmp().Concat(new byte[]{0}).ToArray();Put(trailing,2,trailing.Length);Throws(()=>BmpDecoder.Decode(trailing));
    }
    private static void Unsupported()
    {foreach(var f in new(int,int)[]{(14,12),(14,108),(14,124),(10,58),(46,1),(50,1),(30,1),(30,3),(30,6),(28,8)}){var b=Bmp();Put(b,f.Item1,f.Item2);Throws<NotSupportedException>(()=>BmpDecoder.Decode(b));}
        // Same original24-bit payload with only the depth header changed: still malformed.
        var malformed16=Bmp();Put(malformed16,28,16);Throws<InvalidDataException>(()=>BmpDecoder.Decode(malformed16));}
    private static void Budgets()
    {
        var b=Bmp();var original=b.ToArray();Throws(()=>BmpDecoder.Decode(b,new(MaxBytes:b.Length-1)));Throws(()=>BmpDecoder.Decode(b,new(MaxPixels:5)));var work=b.Length+24;Throws(()=>BmpDecoder.Decode(b,new(MaxWork:work-1)));Eq(work,(int)BmpDecoder.Decode(b,new(MaxPixels:6,MaxWork:work)).WorkUnits);Eq(true,b.SequenceEqual(original));
        Throws<ArgumentOutOfRangeException>(()=>BmpDecoder.Decode(b,new(MaxPixels:4*1024*1024+1)));Throws<ArgumentOutOfRangeException>(()=>BmpDecoder.Decode(b,new(MaxWork:0)));var one=BmpDecoder.Decode(b);one.Rgba[0]=0;Eq((byte)20,BmpDecoder.Decode(b).Rgba[0]);
    }
    private static FixedDocumentBuilder Builder()=>new(new("owned-bmp61"),new(0,0,30,20));
    private static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static OfdPackageBuilder Package(byte[] bytes,string format="BMP") {var b=Builder();var id=b.AddEncodedImage(bytes,format);b.AddPage().AddImage(id,new(0,0,30,20));return b.BuildPackage();}
    private static void Registration()
    {
        var b=Builder();var clean=Builder();var bad=Bmp();Put(bad,30,1);Throws(()=>b.AddEncodedImage(bad,"BMP"));Throws(()=>b.AddEncodedImage(Bmp(),"PNG"));var bytes=Bmp();Eq(clean.AddEncodedImage(bytes,"BMP"),b.AddEncodedImage(bytes,"bmp"));bytes[54]=0;b.AddPage().AddImage(new(1),new(0,0,30,20));clean.AddPage().AddImage(new(1),new(0,0,30,20));using var a=new MemoryStream();using var c=new MemoryStream();b.BuildPackage().Write(a);clean.BuildPackage().Write(c);Eq(true,a.ToArray().SequenceEqual(c.ToArray()));
    }
    private static void Flow()
    {
        var bytes=Bmp();var asset=new FlowImageAsset(bytes);var flow=new FlowDocument(new(60,70,5,5,5,5),new("owned-bmp-flow"));var font=flow.AddFont("Owned",SyntheticFont.Create());flow.AddImage(bytes,width:30);flow.AddStyledTable([new[]{new FlowTableCell(""){Image=new(asset,12,8)}}],[1],new(font,Size:4));bytes[54]=0;using var r=Open(flow.Build().Package);Eq(2,r.GetPage(1).Objects.Count(x=>x.Kind=="ImageObject"));Eq(true,PdfExporter.Build(r).Length>100);Eq(true,PageRasterizer.Render(r,1,60,70).Any(x=>x!=255));
    }
    private static void EditMerge()
    {
        using var one=Open(Package(Bmp()));using var two=Open(Package(Bmp(bits:32,top:true)));using var edit=Open(new OfdEditor(one,modificationDate:new(2026,10,30)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merge=Open(OfdMerger.Build([new(one),new(two),new(edit)]));Eq(4,merge.GetPageCount());Eq(true,PageRasterizer.Render(one,1,30,20).SequenceEqual(PageRasterizer.Render(merge,2,30,20)));Eq(true,PdfExporter.Build(merge).Length>100);
    }
    private static OfdPackageBuilder Rewrite(OfdPackageBuilder source,Action<XDocument> mutate,Action<byte[]>? binary=null)
    {
        using var stream=new MemoryStream();source.Write(stream);stream.Position=0;using var zip=new ZipArchive(stream,ZipArchiveMode.Read);var result=new OfdPackageBuilder();foreach(var e in zip.Entries){using var m=new MemoryStream();using(var s=e.Open())s.CopyTo(m);var bytes=m.ToArray();if(e.FullName.EndsWith("Res.xml")){var xml=OfdXml.Parse(System.Text.Encoding.UTF8.GetString(bytes));mutate(xml);bytes=OfdXml.Serialize(xml);}if(e.FullName.EndsWith(".bmp"))binary?.Invoke(bytes);result.AddPart(e.FullName,bytes);}return result;
    }
    private static void Cache()
    {
        var b=Builder();var a=b.AddEncodedImage(Bmp(),"BMP");var c=b.AddEncodedImage(Bmp(bits:32),"BMP");b.AddPage().AddImage(a,new(0,0,15,20)).AddImage(c,new(15,0,15,20));var source=b.BuildPackage();
        foreach(var format in new string?[]{null,"bmp","PNG","JPEG","GIF"})
        {using var r=Open(Rewrite(source,xml=>{var media=xml.Descendants(OfdXml.Namespace+"MultiMedia").ToArray();if(media.Length==2){media[1].Element(OfdXml.Namespace+"MediaFile")!.Value=media[0].Element(OfdXml.Namespace+"MediaFile")!.Value;media[1].SetAttributeValue("Format",format);}}));if(format is null or"bmp"){Eq(true,PageRasterizer.Render(r,1,30,20).Any(x=>x!=255));Eq(true,PdfExporter.Build(r).Length>100);}else{Throws(()=>PageRasterizer.Render(r,1,30,20));Throws(()=>PdfExporter.Build(r));}}
    }
    private static void Refusal()
    {for(var n=0;n<2;n++){using var r=Open(Rewrite(Package(Bmp()),_=>{},b=>Put(b,34,7)));Throws(()=>PageRasterizer.Render(r,1,30,20));using var output=new MemoryStream();output.WriteByte(42);Throws(()=>PdfExporter.Write(r,output));Eq(true,output.ToArray().SequenceEqual(new byte[]{42}));}}
    private static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}.");}
    private static void Throws(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected bounded image refusal.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
}
