using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class BmpExportTests
{
    internal static readonly(string,Action)[] Cases=[
        ("BMP RGB24 writes exact independent header bottom-up BGR and zero row padding",Encoding),
        ("BMP encoder rejects dimensions length and exact work output budgets before allocation",Budgets),
        ("BMP exports source order repeats quarter turns and independent PNG pixels",Rotation),
        ("BMP plans all page names pixels and uncompressed bytes before rendering",Admission),
        ("BMP archive repeats raw bytes owns no reader or stream and exposes copies",Ownership),
        ("BMP late failure signatures tags and permissions preserve preexisting stream bytes",Failures),
        ("BMP file commit refuses overwrite and cleans own staging file",Files),
        ("BMP exported image reimports with real embedded pixels and editing",Reimport)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static FixedDocumentBuilder Source()
    {var d=new FixedDocumentBuilder(new("bmp144"),new(-3,7,10.2,4.1));d.AddPage().AddPath(PathData.Parse("M 0 0 L 4 0 L 4 2 L 0 2 C"),new(-2,8,4,2),false,true,fillColor:new(20,140,220));d.AddPage();return d;}
    static void Encoding()
    {
        foreach(var w in new[]{1,2,3,4})
        {
            var rgb=Enumerable.Range(0,w*2*3).Select(n=>(byte)(n*7+3)).ToArray();var original=(byte[])rgb.Clone();var b=BmpEncoder.EncodeRgb(w,2,rgb,2500);var stride=(w*3+3)&~3;Eq(54+stride*2,b.Length);Eq((byte)'B',b[0]);Eq((byte)'M',b[1]);Eq((uint)b.Length,BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(2)));Eq(54,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(10)));Eq(40,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(14)));Eq(w,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(18)));Eq(2,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(22)));Eq((ushort)1,BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(26)));Eq((ushort)24,BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(28)));Eq(0,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(30)));Eq(2500,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(38)));Eq(2500,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(42)));
            for(var y=0;y<2;y++){for(var x=0;x<w;x++)for(var c=0;c<3;c++)Eq(rgb[(y*w+x)*3+c],b[54+(1-y)*stride+x*3+2-c]);for(var n=w*3;n<stride;n++)Eq((byte)0,b[54+y*stride+n]);}
            Eq(true,rgb.SequenceEqual(original));var image=BmpDecoder.Decode(b);Eq(true,rgb.SequenceEqual(image.Rgba.Where((_,n)=>n%4!=3)));Eq(true,image.Rgba.Where((_,n)=>n%4==3).All(v=>v==255));
        }
    }
    static void Budgets()
    {
        Refuse<ArgumentOutOfRangeException>(()=>BmpEncoder.EncodeRgb(0,1,[]));Refuse<ArgumentOutOfRangeException>(()=>BmpEncoder.EncodeRgb(1,1,[1,2,3],-1));Refuse<InvalidDataException>(()=>BmpEncoder.EncodeRgb(int.MaxValue,int.MaxValue,[]));Refuse<ArgumentException>(()=>BmpEncoder.EncodeRgb(1,1,[1,2]));Refuse<InvalidDataException>(()=>BmpEncoder.EncodeRgb(1,1,[1,2,3],limits:new(MaxOutputBytes:57)));Refuse<InvalidDataException>(()=>BmpEncoder.EncodeRgb(1,1,[1,2,3],limits:new(MaxWork:60)));Eq(58,BmpEncoder.EncodeRgb(1,1,[1,2,3],limits:new(MaxOutputBytes:58,MaxWork:61)).Length);Refuse<ArgumentOutOfRangeException>(()=>BmpEncoder.EncodeRgb(1,1,[1,2,3],limits:new(MaxPixels:4*1024*1024+1)));
    }
    static void Rotation()
    {
        using var r=Open(Source().BuildPackage());var basis=PngImage.Decode(CanvasPngExporter.Build(r,new(PageIndexes:[0],PixelsPerMillimeter:2.5){Background=new(17,31,47)})[0].GetPngBytes());
        foreach(var degree in new[]{0,90,180,270})
        {
            var v=CanvasBmpExporter.Build(r,new(PageIndexes:[1,0,1],PixelsPerMillimeter:2.5,Rotation:degree,IndexBase:ImageIndexBase.Sequence){Background=new(17,31,47)});Eq("1,0,1",string.Join(',',v.Select(p=>p.Info.PageIndex)));Eq("page-0.bmp,page-1.bmp,page-2.bmp",string.Join(',',v.Select(p=>p.Info.EntryName)));var actual=BmpDecoder.Decode(v[1].GetBmpBytes());Eq(degree is 90 or 270?11:26,actual.Width);Eq(degree is 90 or 270?26:11,actual.Height);Eq((uint)2500,v[1].Info.PixelsPerMeter);Eq(24,v[1].Info.BitsPerPixel);
            for(var y=0;y<basis.Height;y++)for(var x=0;x<basis.Width;x++){var(xx,yy)=degree switch{90=>(basis.Height-1-y,x),180=>(basis.Width-1-x,basis.Height-1-y),270=>(y,basis.Width-1-x),_=>(x,y)};for(var c=0;c<4;c++)Eq(basis.Rgba[(y*basis.Width+x)*4+c],actual.Rgba[(yy*actual.Width+xx)*4+c]);}
        }
    }
    static void Admission()
    {
        using var r=Open(Source().BuildPackage());foreach(var o in new[]{new CanvasBmpOptions(PixelsPerMillimeter:double.NaN),new(PixelsPerMillimeter:0),new(PixelsPerMillimeter:1001),new(Rotation:45),new(IndexBase:(ImageIndexBase)3),new(PageIndexes:[0,2]),new(PageIndexes:[-1]),new(PageIndexes:[0,0]),new(PageIndexes:Enumerable.Repeat(0,33).ToArray(),IndexBase:ImageIndexBase.Sequence)})Refuse<ArgumentException>(()=>CanvasBmpExporter.Build(r,o));
        var payload=CanvasBmpExporter.Build(r).Sum(p=>p.Info.Bytes);Refuse<InvalidDataException>(()=>CanvasBmpExporter.Build(r,new(MaxOutputBytes:65536+payload)));
        Refuse<InvalidDataException>(()=>CanvasBmpExporter.Build(r,new(MaxTotalPixels:1)));Refuse<InvalidDataException>(()=>CanvasBmpExporter.Build(r,new(MaxOutputBytes:1)));Eq(2,CanvasBmpExporter.Build(r,new(PageIndexes:[])).Count);Refuse<NotSupportedException>(()=>CanvasBmpExporter.Build(r,new(){Background=null}));Refuse<NotSupportedException>(()=>CanvasBmpExporter.Build(r,new(){Background=new(1,2,3,254)}));
    }
    sealed class BrokenStream:MemoryStream{public override void Write(ReadOnlySpan<byte>b){base.Write(b[..5]);throw new IOException("Injected stream failure");}}
    static void Ownership()
    {
        using var r=Open(Source().BuildPackage());using var a=new MemoryStream();using var b=new MemoryStream();CanvasBmpExporter.WriteArchive(r,a);CanvasBmpExporter.WriteArchive(r,b);Eq(true,a.ToArray().SequenceEqual(b.ToArray()));a.Position=0;using(var z=new ZipArchive(a,ZipArchiveMode.Read,true)){Eq("manifest.json,page-0.bmp,page-1.bmp",string.Join(',',z.Entries.Select(e=>e.FullName)));using var s=z.GetEntry("manifest.json")!.Open();using var m=JsonDocument.Parse(s);Eq("OFDRW.NET.BMP/1",m.RootElement.GetProperty("Schema").GetString());}a.WriteByte(1);Eq(2,r.GetPageCount());var pages=CanvasBmpExporter.Build(r);Eq(true,((IList<ExportedBmpPage>)pages).IsReadOnly);var first=pages[0].GetBmpBytes();first[0]=0;Eq((byte)'B',pages[0].GetBmpBytes()[0]);using var broken=new BrokenStream();Refuse<IOException>(()=>CanvasBmpExporter.WriteArchive(r,broken));Eq(5L,broken.Length);broken.WriteByte(42);
    }
    static void Failures()
    {
        using var good=Open(Source().BuildPackage());foreach(var mode in new[]{"late","signed","tagged","permission"})
        {
            var b=new OfdPackageBuilder();foreach(var n in good.Parts){var bytes=good.ReadPart(n);if(mode=="late"&&n==good.GetPagePath(2)){var x=good.ReadXmlPart(n);x.Root!.Add(new XElement(OfdXml.Namespace+"Unknown"));b.AddXml(n,x);}else if(mode=="signed"&&n=="OFD.xml"){var x=good.ReadXmlPart(n);x.Root!.Element(OfdXml.Namespace+"DocBody")!.Add(new XElement(OfdXml.Namespace+"Signatures","not-followed"));b.AddXml(n,x);}else if(mode=="tagged"&&n==good.GetDocumentPath()){var x=good.ReadXmlPart(n);x.Root!.Add(new XElement(OfdXml.Namespace+"CustomTags","not-followed"));b.AddXml(n,x);}else b.AddPart(n,bytes);}
            using var r=mode=="permission"?Open(new OfdPermissionsEditor(good).Build(new(export:false))):Open(b);using var target=new MemoryStream();target.WriteByte(99);Refuse<NotSupportedException>(()=>CanvasBmpExporter.WriteArchive(r,target));Eq(1L,target.Length);Eq((byte)99,target.ToArray()[0]);
        }
    }
    static void Files()
    {
        var dir=Path.Combine(Path.GetTempPath(),"bmp144-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);try{using var r=Open(Source().BuildPackage());var path=Path.Combine(dir,"result.zip");CanvasBmpExporter.WriteArchive(r,path);var before=File.ReadAllBytes(path);Refuse<IOException>(()=>CanvasBmpExporter.WriteArchive(r,path));Eq(true,before.SequenceEqual(File.ReadAllBytes(path)));Refuse<InvalidDataException>(()=>CanvasBmpExporter.WriteArchive(r,Path.Combine(dir,"bad.zip"),new(MaxOutputBytes:1)));Eq(1,Directory.GetFiles(dir).Length);}finally{Directory.Delete(dir,true);}
    }
    static void Reimport()
    {
        using var source=Open(Source().BuildPackage());var bytes=CanvasBmpExporter.Build(source,new(PageIndexes:[0],PixelsPerMillimeter:2.5))[0].GetBmpBytes();var input=ImageConverter.Build([new(bytes)],new(PageWidth:26,PageHeight:11,PixelsPerMillimeter:1),new("bmp144-import"));Eq("BMP",input.Pages[0].InputFormat);using var read=Open(input.Package);Eq(1,read.GetPageCount());using var edited=Open(new OfdEditor(read,modificationDate:new(2026,11,3)).RotatePage(1,90).Build());Eq(1,edited.GetPageCount());Eq(new Box(0,0,11,26),edited.GetPageBox(1));
    }
}
