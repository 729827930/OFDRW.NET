using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Tool;
using System.Security.Cryptography;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
internal static class JpegExportTests
{
    internal static readonly(string,Action)[] Cases=[
        ("JPEG encoder baseline dimensions quality density and original RGB ownership",Encoding),
        ("JPEG encoder exact bytes pixels work and hostile options refuse",Budgets),
        ("JPEG exact rational RGB half values have independently verified DC coefficients",HalfValues),
        ("JPEG zero AC gray DC blocks decode exactly and entropy bytes are stuffed",Gray),
        ("JPEG page export keeps selected repeats rotations and source raster mapping",Rotation),
        ("JPEG plans encoding work and rejects unsafe output admission",Admission),
        ("JPEG archives are deterministic owned copies and preserve caller stream lifetime",Ownership),
        ("JPEG late semantic failure preserves caller bytes and final I/O is partial",Failures),
        ("JPEG atomic paths refuse overwrite and preserve previous PNG BMP exports",Files)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Same(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Exact bytes differ");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or IOException){return;}throw new Exception("Expected refusal");}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static FixedDocumentBuilder Source(){var d=new FixedDocumentBuilder(new("jpeg206"),new(-3,7,10.2,4.1));d.AddPage().AddPath(PathData.Parse("M 0 0 L 4 0 L 4 2 L 0 2 C"),new(-2,8,4,2),false,true,fillColor:new(20,140,220));d.AddPage();return d;}
    static string? Assets(string folder){var root=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(root==null)return null;var p=Path.Combine(root,folder);Directory.CreateDirectory(p);return p;}
    static void Encoding()
    {
        var dir=Assets("jpeg-encoder");var records=new List<object>();var index=0;
        foreach(var w in new[]{1,7,8,9,17})foreach(var h in new[]{1,9})foreach(var quality in new[]{1,50,92,100})
        {
            var rgb=Enumerable.Range(0,w*h*3).Select(n=>(byte)((n*37+n/7*13)&255)).ToArray();var copy=rgb.ToArray();var j=JpegEncoder.EncodeRgbWithWork(w,h,rgb,quality,150);var info=Ofdrw.Imaging.JpegImageInfo.Read(j.Bytes);Eq(w,info.Width);Eq(h,info.Height);Eq(3,info.Components);Eq((int?)1,info.ColorTransform);Same(rgb,copy);Same(j.Bytes,JpegEncoder.EncodeRgb(w,h,rgb,quality,150));var d=JpegDecoder.Decode(j.Bytes);Eq(w,d.Width);Eq(h,d.Height);if(d.Rgba.Where((_,i)=>i%4==3).Any(v=>v!=255))throw new Exception("JPEG alpha must be opaque");
            if(dir!=null){var name="pattern-"+index++;File.WriteAllBytes(Path.Combine(dir,name+".rgb"),rgb);File.WriteAllBytes(Path.Combine(dir,name+".jpg"),j.Bytes);records.Add(new{name,width=w,height=h,quality,dpi=150,j.WorkUnits,sha256=Convert.ToHexString(SHA256.HashData(j.Bytes)).ToLowerInvariant()});}
        }
        if(dir!=null)File.WriteAllText(Path.Combine(dir,"cases.json"),JsonSerializer.Serialize(records));
    }
    static void HalfValues()
    {
        byte[] rgb=[0,36,12,0,80,110,0,118,81,0,152,134,0,156,52,0,170,15,0,190,105,0,201,201];
        var encoded=JpegEncoder.EncodeRgb(8,1,rgb,100,150);var dir=Assets("jpeg-half-values");
        if(dir!=null){File.WriteAllBytes(Path.Combine(dir,"half.rgb"),rgb);File.WriteAllBytes(Path.Combine(dir,"half.jpg"),encoded);}
        Eq(8,Ofdrw.Imaging.JpegImageInfo.Read(encoded).Width);
        Eq("-292,-11,-519",string.Join(',',ReadSingleMcuDC(encoded)));
    }
    static int[] ReadSingleMcuDC(byte[] jpeg)
    {
        var at=2;while(jpeg[at+1]!=0xda)at+=2+(jpeg[at+2]<<8)+jpeg[at+3];at+=2+(jpeg[at+2]<<8)+jpeg[at+3];
        var raw=new List<byte>();while(at<jpeg.Length-2){var b=jpeg[at++];raw.Add(b);if(b==255)Eq((byte)0,jpeg[at++]);}
        var bit=0;int Read(int n){var v=0;while(n-->0){v=v*2+((raw[bit/8]>>(7-bit%8))&1);bit++;}return v;}
        var dc=new int[3];for(var c=0;c<3;c++)
        {
            var n=Read(4);var amplitude=Read(n);dc[c]=n==0||amplitude>=(1<<(n-1))?amplitude:amplitude-((1<<n)-1);
            var k=1;while(k<64){var symbol=Read(8);if(symbol==0)break;if(symbol==1){k+=16;continue;}var code=symbol-2;var size=code%10+1;k+=code/10+1;Read(size);}
        }
        return dc;
    }
    static void Budgets()
    {
        var rgb=Enumerable.Range(0,9*9*3).Select(i=>(byte)i).ToArray();var good=JpegEncoder.EncodeRgbWithWork(9,9,rgb);Same(good.Bytes,JpegEncoder.EncodeRgb(9,9,rgb,limits:new(MaxPixels:81,MaxBytes:good.Bytes.Length,MaxWork:good.WorkUnits)));
        Refuse(()=>JpegEncoder.EncodeRgb(9,9,rgb,limits:new(MaxWork:good.WorkUnits-1)));Refuse(()=>JpegEncoder.EncodeRgb(9,9,rgb,limits:new(MaxBytes:good.Bytes.Length-1)));Refuse(()=>JpegEncoder.EncodeRgb(9,9,rgb,limits:new(MaxPixels:80)));
        foreach(var q in new[]{0,101})Refuse(()=>JpegEncoder.EncodeRgb(9,9,rgb,q));Refuse(()=>JpegEncoder.EncodeRgb(0,1,[]));Refuse(()=>JpegEncoder.EncodeRgb(65536,1,[]));Refuse(()=>JpegEncoder.EncodeRgb(1,1,[1,2]));Refuse(()=>JpegEncoder.EncodeRgb(9,9,rgb,densityDpi:65536));Refuse(()=>JpegEncoder.EncodeRgb(9,9,rgb,limits:new(MaxBytes:1)));Refuse(()=>JpegEncoder.EncodeRgb(9,9,rgb,limits:new(MaxPixels:4194305)));
    }
    static void Gray()
    {
        foreach(var gray in new byte[]{0,64,128,192,255}){var raw=Enumerable.Repeat(gray,8*8*3).ToArray();var d=JpegDecoder.Decode(JpegEncoder.EncodeRgb(8,8,raw,50));Same(raw,d.Rgba.Where((_,i)=>i%4!=3).ToArray());}
        var raw2=Enumerable.Range(0,3*31*17).Select(i=>(byte)((i*173+i/3)&255)).ToArray();var bytes=JpegEncoder.EncodeRgb(31,17,raw2,100);Eq(true,bytes.AsSpan().IndexOf(new byte[]{255,0})>=0);
    }
    static void Rotation()
    {
        using var r=Open(Source().BuildPackage());var basePng=PngImage.Decode(CanvasPngExporter.Build(r,new(PageIndexes:[0],PixelsPerMillimeter:2.5){Background=new(17,31,47)})[0].GetPngBytes());
        foreach(var degree in new[]{0,90,180,270})
        {
            var o=new CanvasJpegOptions(PageIndexes:[1,0,1],PixelsPerMillimeter:2.5,Rotation:degree,IndexBase:ImageIndexBase.Sequence){Background=new(17,31,47),Quality=92};var result=CanvasJpegExporter.Build(r,o);Eq("1,0,1",string.Join(',',result.Select(v=>v.Info.PageIndex)));Eq("page-0.jpg,page-1.jpg,page-2.jpg",string.Join(',',result.Select(v=>v.Info.EntryName)));var p=result[1];Eq(degree is 90 or 270?11:26,p.Info.Width);Eq(degree is 90 or 270?26:11,p.Info.Height);Eq(64,p.Info.DensityDpi);
            var rgb=new byte[basePng.Width*basePng.Height*3];for(var y=0;y<basePng.Height;y++)for(var x=0;x<basePng.Width;x++){var(xx,yy)=degree switch{90=>(basePng.Height-1-y,x),180=>(basePng.Width-1-x,basePng.Height-1-y),270=>(y,basePng.Width-1-x),_=>(x,y)};for(var c=0;c<3;c++)rgb[(yy*p.Info.Width+xx)*3+c]=basePng.Rgba[(y*basePng.Width+x)*4+c];}
            Same(JpegEncoder.EncodeRgb(p.Info.Width,p.Info.Height,rgb,92,64),p.GetJpegBytes());
        }
    }
    static void Admission()
    {
        using var r=Open(Source().BuildPackage());foreach(var o in new[]{new CanvasJpegOptions(PageIndexes:[0,0]),new(PageIndexes:[-1]),new(Rotation:45),new(PixelsPerMillimeter:double.NaN),new(){Quality=0},new(){MaxEncodingWork=1},new(MaxTotalPixels:1),new(MaxOutputBytes:1),new(){Background=null},new(){Background=new(1,2,3,254)},new(PixelsPerMillimeter:.001)})Refuse(()=>CanvasJpegExporter.Build(r,o));
        Eq(2,CanvasJpegExporter.Build(r,new(PageIndexes:[])).Count);
    }
    sealed class Broken:MemoryStream{public override void Write(ReadOnlySpan<byte>b){base.Write(b[..5]);throw new IOException("Injected finalIO failure");}}
    static void Ownership()
    {
        using var r=Open(Source().BuildPackage());using var a=new MemoryStream();using var b=new MemoryStream();CanvasJpegExporter.WriteArchive(r,a);CanvasJpegExporter.WriteArchive(r,b);Same(a.ToArray(),b.ToArray());Eq(true,a.CanWrite);Eq(2,r.GetPageCount());var p=CanvasJpegExporter.Build(r)[0];var first=p.GetJpegBytes();var h=Convert.ToHexString(SHA256.HashData(first)).ToLowerInvariant();first[0]=0;Eq(h,Convert.ToHexString(SHA256.HashData(p.GetJpegBytes())).ToLowerInvariant());
        using var zip=new ZipArchive(new MemoryStream(a.ToArray()),ZipArchiveMode.Read);using var input=zip.GetEntry("manifest.json")!.Open();using var manifest=JsonDocument.Parse(input);Eq(true,manifest.RootElement.GetProperty("Lossy").GetBoolean());Eq(92,manifest.RootElement.GetProperty("Quality").GetInt32());
    }
    static void Failures()
    {
        using var good=Open(Source().BuildPackage());
        foreach(var mode in new[]{"late","signed","tagged","permission"})
        {
            var b=new OfdPackageBuilder();foreach(var n in good.Parts)
            {
                if(mode=="late"&&n==good.GetPagePath(2)){var x=good.ReadXmlPart(n);x.Root!.Add(new XElement(OfdXml.Namespace+"Unknown"));b.AddXml(n,x);}
                else if(mode=="signed"&&n=="OFD.xml"){var x=good.ReadXmlPart(n);x.Root!.Element(OfdXml.Namespace+"DocBody")!.Add(new XElement(OfdXml.Namespace+"Signatures","not-followed"));b.AddXml(n,x);}
                else if(mode=="tagged"&&n==good.GetDocumentPath()){var x=good.ReadXmlPart(n);x.Root!.Add(new XElement(OfdXml.Namespace+"CustomTags","not-followed"));b.AddXml(n,x);}
                else b.AddPart(n,good.ReadPart(n));
            }
            using var bad=mode=="permission"?Open(new OfdPermissionsEditor(good).Build(new(export:false))):Open(b);using var target=new MemoryStream();target.WriteByte(99);Refuse(()=>CanvasJpegExporter.WriteArchive(bad,target));Eq(1L,target.Length);Eq((byte)99,target.ToArray()[0]);
        }
        using var r=Open(Source().BuildPackage());using var stream=new MemoryStream();stream.Write([1,2,3]);var before=stream.ToArray();Refuse(()=>CanvasJpegExporter.WriteArchive(r,stream,new(){MaxEncodingWork=1}));Same(before,stream.ToArray());using var broken=new Broken();Refuse(()=>CanvasJpegExporter.WriteArchive(r,broken));Eq(5L,broken.Length);Eq(true,broken.CanWrite);
    }
    static void Files()
    {
        using var r=Open(Source().BuildPackage());var dir=Assets("jpeg-files");if(dir==null)return;var path=Path.Combine(dir,"images.zip");if(File.Exists(path))throw new Exception("Fresh test root required");CanvasJpegExporter.WriteArchive(r,path);var before=File.ReadAllBytes(path);Refuse(()=>CanvasJpegExporter.WriteArchive(r,path));Same(before,File.ReadAllBytes(path));Eq(0,Directory.GetFiles(dir,".ofdrw-jpeg-*").Length);
        Eq(2,CanvasPngExporter.Build(r).Count);Eq(2,CanvasBmpExporter.Build(r).Count);
    }
}
