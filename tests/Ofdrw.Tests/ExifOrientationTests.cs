using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Tool;
using Ofdrw.Writer;
using PngImage=Ofdrw.Imaging.PngImage;
using JpegImageInfo=Ofdrw.Imaging.JpegImageInfo;

internal static class ExifOrientationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Explicit JPEG EXIF orientation permutes all eight non-square pixel grids in either byte order",Permutations),
        ("Explicit JPEG EXIF orientation preserves default contracts no-op bytes and refusal",Legacy),
        ("Explicit JPEG EXIF orientation rejects ambiguous invalid and cyclic metadata",Malformed),
        ("Explicit JPEG EXIF orientation counts unique decode encode budgets and occurrence pixels",Budgets),
        ("Explicit JPEG EXIF orientation uses final pixel geometry and explicit extents",Placement),
        ("Explicit JPEG EXIF orientation survives Chinese template editing merge native and PDF",Workflow),
        ("Explicit JPEG EXIF orientation scans metadata after entropy and preserves caller bytes",LateMetadata),
        ("Explicit JPEG EXIF orientation bounds metadata graph and public decode preallocation",MetadataBudget)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.AsSpan().SequenceEqual(b));
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected refusal");}
    internal static byte[] Gray()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/ExifOrientation/gray.jpg"));
    static ImageConversionOptions Opt(ImageConversionLimits? limits=null,double ppm=1)
    {var o=new ImageConversionOptions(40,30,ppm,limits);var p=typeof(ImageConversionOptions).GetProperty("ApplyJpegExifOrientation")??throw new Exception("Explicit JPEG orientation option missing");p.SetValue(o,true);return o;}
    internal static byte[] Exif(byte[] jpeg,int orientation,bool little=true,bool late=false,int count=1,int tag=274)
    {
        var t=new byte[8+2+count*12+4];t[0]=t[1]=little?(byte)73:(byte)77;
        void U16(int at,int v){if(little)BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(at),(ushort)v);else BinaryPrimitives.WriteUInt16BigEndian(t.AsSpan(at),(ushort)v);}
        void U32(int at,uint v){if(little)BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(at),v);else BinaryPrimitives.WriteUInt32BigEndian(t.AsSpan(at),v);}
        U16(2,42);U32(4,8);U16(8,count);for(var i=0;i<count;i++){var at=10+i*12;U16(at,tag);U16(at+2,3);U32(at+4,1);U16(at+8,orientation);}
        var app=new byte[t.Length+10];app[0]=255;app[1]=225;BinaryPrimitives.WriteUInt16BigEndian(app.AsSpan(2),(ushort)(app.Length-2));"Exif\0\0"u8.CopyTo(app.AsSpan(4));t.CopyTo(app,10);var split=late?jpeg.Length-2:2;return jpeg[..split].Concat(app).Concat(jpeg[split..]).ToArray();
    }
    static byte[] Package(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Package(p),false));
    internal static byte[] Stored(ImageConversionResult r,int page=1){using var reader=Open(r.Package);return reader.GetPageResources(page).ReadImageData(r.Pages[page-1].ResourceId);}
    static (int W,int H,byte[] Pixels) Expected(byte[] rgba,int w,int h,int n)
    {var ow=n>=5?h:w;var oh=n>=5?w:h;var b=new byte[rgba.Length];for(var y=0;y<h;y++)for(var x=0;x<w;x++){var(xx,yy)=n switch{1=>(x,y),2=>(w-1-x,y),3=>(w-1-x,h-1-y),4=>(x,h-1-y),5=>(y,x),6=>(h-1-y,x),7=>(h-1-y,w-1-x),_=>(y,w-1-x)};Array.Copy(rgba,(y*w+x)*4,b,(yy*ow+xx)*4,4);}return(ow,oh,b);}
    static void Permutations()
    {var jpeg=Gray();var d=JpegDecoder.Decode(jpeg);for(var n=1;n<=8;n++)foreach(var little in new[]{true,false}){var raw=Exif(jpeg,n,little);var copy=raw.ToArray();var r=ImageConverter.Build([new(raw)],Opt());var page=r.Pages[0];var e=Expected(d.Rgba,d.Width,d.Height,n);Eq(e.W,page.PixelWidth);Eq(e.H,page.PixelHeight);var stored=Stored(r);var actual=n==1?JpegDecoder.Decode(stored).Rgba:PngImage.Decode(stored).Rgba;Same(e.Pixels,actual);Same(raw,copy);Eq(n==1?"JPEG":"PNG",page.Format);var report=JsonSerializer.Serialize(page);Eq(n!=1,report.Contains("AppliedExifOrientation"));if(n!=1){Eq("JPEG",page.InputFormat);Eq(Convert.ToHexString(SHA256.HashData(raw)),page.InputEncodedSHA256);}}}
    static void Legacy()
    {var jpeg=Gray();foreach(var raw in new[]{jpeg,Exif(jpeg,1)}){var a=ImageConverter.Build([new(raw)],new(40,30,1));var b=ImageConverter.Build([new(raw)],Opt());Same(Package(a.Package),Package(b.Package));Same(raw,Stored(b));Eq(0L,b.TranscodedBytes);}for(var n=2;n<=8;n++)Refuse(()=>ImageConverter.Build([new(Exif(jpeg,n))]));Eq(false,JsonSerializer.Serialize(new ImageConversionOptions()).Contains("ApplyJpegExifOrientation"));var(w,h,p,l)=new ImageConversionOptions();Eq(210d,w);Eq(297d,h);Eq(15d,p);}
    static void Malformed()
    {var j=Gray();foreach(var n in new[]{0,9,65535})Refuse(()=>ImageConverter.Build([new(Exif(j,n))],Opt()));Refuse(()=>ImageConverter.Build([new(Exif(j,1,count:2))],Opt()));Refuse(()=>ImageConverter.Build([new(Exif(Exif(j,1),1))],Opt()));var wrong=Exif(j,6);wrong[24]=4;Refuse(()=>ImageConverter.Build([new(wrong)],Opt()));var cycle=Exif(j,1);cycle[22]=0x69;cycle[23]=0x87;cycle[24]=4;BinaryPrimitives.WriteUInt32LittleEndian(cycle.AsSpan(30),8);Refuse(()=>ImageConverter.Build([new(cycle)],Opt()));var color=Exif(j,2,tag:0xa001);Refuse(()=>ImageConverter.Build([new(color)],Opt()));var truncated=Exif(j,6);truncated[14]=255;Refuse(()=>ImageConverter.Build([new(truncated)],Opt()));}
    static void Budgets()
    {var raw=Exif(Gray(),6);var a=ImageConverter.Build([new(raw)],Opt());var twice=ImageConverter.Build([new(raw),new(raw)],Opt());Eq(a.DecodeWork,twice.DecodeWork);Eq(a.TranscodedBytes,twice.TranscodedBytes);Eq(a.InputPixels*2,twice.InputPixels);Eq(a.Pages[0].ResourceId,twice.Pages[1].ResourceId);var l=new ImageConversionLimits(1,raw.Length,a.InputPixels,a.DecodeWork){MaxTranscodedBytes=(int)a.TranscodedBytes};Eq(a.DecodeWork,ImageConverter.Build([new(raw)],Opt(l)).DecodeWork);foreach(var bad in new[]{l with{MaxDecodeWork=l.MaxDecodeWork-1},l with{MaxInputBytes=raw.Length-1},l with{MaxPixels=l.MaxPixels-1},l with{MaxTranscodedBytes=l.MaxTranscodedBytes-1}})Refuse(()=>ImageConverter.Build([new(raw)],Opt(bad)));Refuse(()=>ImageConverter.Build([new(raw),new(Exif(Gray(),8))],Opt(new(){MaxTranscodedBytes=(int)a.TranscodedBytes})));}
    static void Placement()
    {var raw=Exif(Gray(),6);var a=ImageConverter.Build([new(raw)],Opt(ppm:2));Eq(4.5,a.Pages[0].Boundary.Width);Eq(8.5,a.Pages[0].Boundary.Height);var b=ImageConverter.Build([new(raw,12,7)],Opt());Eq(12d,b.Pages[0].Boundary.Width);Eq(7d,b.Pages[0].Boundary.Height);}
    static void Workflow()
    {var raw=Exif(Gray(),6);var a=ImageConverter.Build([new(raw)],Opt());var control=ImageConverter.Build([new(Stored(a))],new(40,30,1));using var s=Open(a.Package);using var c=Open(control.Package);Same(PageRasterizer.Render(s,1,80,60),PageRasterizer.Render(c,1,80,60));using var e=Open(new OfdEditor(s,modificationDate:new(2026,11,5)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merged=Open(OfdMerger.Build([new(s),new(e)]));Eq(3,merged.GetPageCount());_=PdfExporter.Build(merged);var d=new FixedDocumentBuilder(new("exif193",Title:"中文方向表单",CreationDate:new(2026,11,5)),new(0,0,40,30));var f=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("表头");t.AddText("中文表单",new(2,2,30,6),f,3,y:4);var id=d.AddEncodedImage(Stored(a),"PNG");d.AddPage().UseTemplate(t.Id).AddImage(id,new(10,10,9,17));Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"exif-chinese.ofd"),Package(d.BuildPackage()));}
    static void MetadataBudget()
    {
        var j=Gray();var nextCycle=Exif(j,6);BinaryPrimitives.WriteUInt32LittleEndian(nextCycle.AsSpan(34),8);Eq(6,JpegExifDecoder.Decode(nextCycle).Orientation); // next-IFD/thumbnail graph is explicitly not traversed.
        var raw=Exif(j,6,false);var copy=raw.ToArray();var a=JpegExifDecoder.Decode(raw);Eq(9,a.Width);Eq(17,a.Height);Eq(17,a.SourceInfo.Width);Eq(9,a.SourceInfo.Height);Eq(6,a.Orientation);Same(raw,copy);
        var exact=new JpegDecodeLimits(MaxBytes:raw.Length,MaxPixels:153,MaxWork:a.WorkUnits);Eq(a.WorkUnits,JpegExifDecoder.Decode(raw,exact).WorkUnits);
        foreach(var l in new[]{exact with{MaxBytes=raw.Length-1},exact with{MaxPixels=152},exact with{MaxWork=a.WorkUnits-1},exact with{MaxWork=1}})Refuse(()=>JpegExifDecoder.Decode(raw,l));
        // Two reachable non-overlapping600-entry directories exceed the aggregate1024 gate.
        var t=new byte[8+2*(2+600*12+4)];t[0]=t[1]=73;BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(2),42);BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(4),8);
        var second=8+2+600*12+4;BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(8),600);BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(second),600);BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(10),0x8769);BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(12),4);BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(14),1);BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(18),(uint)second);
        byte[] Wrap(){var segment=new byte[t.Length+10];segment[0]=255;segment[1]=225;BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2),(ushort)(segment.Length-2));"Exif\0\0"u8.CopyTo(segment.AsSpan(4));t.CopyTo(segment,10);return j[..2].Concat(segment).Concat(j[2..]).ToArray();}
        Refuse(()=>JpegExifDecoder.Decode(Wrap()));
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(8),1);BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(second),1);BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(second+2),274);BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(second+4),3);BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(second+6),1);BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(second+10),1);Refuse(()=>JpegExifDecoder.Decode(Wrap()));
    }
    static void LateMetadata(){var raw=Exif(Gray(),8,late:true);var r=ImageConverter.Build([new(raw)],Opt());Eq(9,r.Pages[0].PixelWidth);Eq(17,r.Pages[0].PixelHeight);Refuse(()=>JpegImageInfo.Read(raw));}
}
