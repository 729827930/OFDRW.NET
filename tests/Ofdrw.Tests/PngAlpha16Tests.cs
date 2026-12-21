using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using PngImage=Ofdrw.Imaging.PngImage;

internal static class PngAlpha16Tests
{
    internal static readonly(string,Action)[] Cases=[
        ("PNG16 straight GrayAlpha RGBA byte filters and Adam7 preserve upper sample bytes including hidden colors",Pixels),
        ("PNG16 Alpha all65536 source codes and thin empty Adam7 passes",AlphaRange),
        ("PNG16 Alpha invalid depths tRNS metadata and malformed scanlines refuse",Malformed),
        ("PNG16 Alpha keeps16MiB decoded and20MiB raw preinflate admission limits",Bounds),
        ("PNG16 Alpha raw import retains bytes and normalization charges deduplicated processing",Import),
        ("PNG16 Alpha Chinese templates annotations clips all edited merged pages match explicit RGBA8",Pipeline),
        ("PNG16 Alpha Canvas cropped hidden RGB and flow cells share the decoder",Layout)
    ];
    internal sealed record Input(byte[] Png,byte[] Rgba,ushort[] Words,int Type,int Width,int Height,bool Adam);
    static readonly(int X,int Y,int Dx,int Dy)[] Passes=[(0,0,8,8),(4,0,8,8),(0,4,4,8),(2,0,4,4),(0,2,2,4),(1,0,2,2),(0,1,1,2)];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static void Same(byte[] a,byte[] b,string context="bytes"){if(!a.AsSpan().SequenceEqual(b))throw new Exception("Exact comparison failed: "+context);}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is IOException or ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected refusal");}
    static byte[] Wire(int w,int h,int type,int depth,bool adam,byte[] raw,string? extra=null)
    {
        var header=new byte[13];BinaryPrimitives.WriteUInt32BigEndian(header,(uint)w);BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4),(uint)h);header[8]=(byte)depth;header[9]=(byte)type;header[12]=(byte)(adam?1:0);using var packed=new MemoryStream();using(var z=new ZLibStream(packed,CompressionLevel.Optimal,true))z.Write(raw);
        return new byte[]{137,80,78,71,13,10,26,10}.Concat(PngWideTests.Chunk("IHDR",header)).Concat(extra==null?[]:PngWideTests.Chunk(extra,extra=="tRNS"?new byte[type==4?2:6]:[0,0,0,1])).Concat(PngWideTests.Chunk("IDAT",packed.ToArray())).Concat(PngWideTests.Chunk("IEND",[])).ToArray();
    }
    internal static Input Create(int type=6,int w=9,int h=9,bool adam=false,bool exhaustive=false)
    {
        var channels=type==4?2:4;var words=new ushort[w*h*channels];var rgba=new byte[w*h*4];ushort[] alpha=[0,1,255,256,257,32767,32768,65280,65534,65535];
        for(var i=0;i<w*h;i++)
        {
            for(var c=0;c<channels-1;c++)words[i*channels+c]=(ushort)((0x12ab+i*719+c*1731)&65535);
            words[i*channels+channels-1]=exhaustive?(ushort)i:alpha[i%alpha.Length];
            for(var c=0;c<3;c++)rgba[i*4+c]=(byte)(words[i*channels+(type==4?0:c)]>>8);rgba[i*4+3]=(byte)(words[i*channels+channels-1]>>8);
        }
        using var raw=new MemoryStream();var passNumber=0;
        foreach(var(fx,fy,dx,dy)in adam?Passes:[(0,0,1,1)])
        {
            var ww=w<=fx?0:(w-fx+dx-1)/dx;var hh=h<=fy?0:(h-fy+dy-1)/dy;if(ww==0||hh==0)continue;byte[]? previous=null;var bpp=channels*2;
            for(var y=0;y<hh;y++)
            {
                var row=new byte[ww*bpp];for(var x=0;x<ww;x++)for(var c=0;c<channels;c++)BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(x*bpp+c*2),words[((fy+y*dy)*w+fx+x*dx)*channels+c]);var filter=(passNumber+y)%5;raw.WriteByte((byte)filter);
                for(var i=0;i<row.Length;i++){var left=i<bpp?0:row[i-bpp];var up=previous==null?0:previous[i];var ul=previous==null||i<bpp?0:previous[i-bpp];var p=left+up-ul;var pa=Math.Abs(p-left);var pb=Math.Abs(p-up);var pc=Math.Abs(p-ul);var predict=filter switch{0=>0,1=>left,2=>up,3=>(left+up)/2,_=>pa<=pb&&pa<=pc?left:pb<=pc?up:ul};raw.WriteByte(unchecked((byte)(row[i]-predict)));}previous=row;
            }
            passNumber++;
        }
        return new(Wire(w,h,type,16,adam,raw.ToArray()),rgba,words,type,w,h,adam);
    }
    static string? Assets(){var path=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(path==null)return null;path=Path.Combine(path,"png-alpha16");Directory.CreateDirectory(path);return path;}
    static void Pixels()
    {
        var assets=Assets();var rows=new List<object>();
        foreach(var type in new[]{4,6})foreach(var adam in new[]{false,true})
        {
            var s=Create(type,adam:adam);var d=PngImage.Decode(s.Png);Eq(s.Width,d.Width);Eq(s.Height,d.Height);Same(s.Rgba,d.Rgba);Eq((byte)0,d.Rgba[3]);Eq((byte)0x12,d.Rgba[0]);Eq((byte)1,d.Rgba[15]);Eq((byte)255,d.Rgba[39]);
            if(assets!=null){var name=$"type{type}-adam{(adam?1:0)}";File.WriteAllBytes(Path.Combine(assets,name+".png"),s.Png);File.WriteAllBytes(Path.Combine(assets,name+"-expected.png"),PngEncoder.EncodeRgba(s.Width,s.Height,s.Rgba));File.WriteAllBytes(Path.Combine(assets,name+".words"),s.Words.SelectMany(v=>new[]{(byte)(v>>8),(byte)v}).ToArray());rows.Add(new{name,type,adam,width=s.Width,height=s.Height,sha256=Convert.ToHexString(SHA256.HashData(s.Png)).ToLowerInvariant()});}
        }
        if(assets!=null)File.WriteAllText(Path.Combine(assets,"cases.json"),System.Text.Json.JsonSerializer.Serialize(rows));
    }
    static void AlphaRange()
    {
        foreach(var type in new[]{4,6}){var s=Create(type,256,256,type==4,true);Same(s.Rgba,PngImage.Decode(s.Png).Rgba);}
        foreach(var(w,h)in new[]{(1,1),(1,9),(9,1),(3,2)})foreach(var type in new[]{4,6}){var s=Create(type,w,h,true);Same(s.Rgba,PngImage.Decode(s.Png).Rgba);}
    }
    static void Malformed()
    {
        foreach(var type in new[]{4,6})
        {var bpp=type==4?4:8;foreach(var depth in new[]{1,2,4,12})Refuse(()=>PngImage.Decode(Wire(1,1,type,depth,false,new byte[bpp+1])));foreach(var extra in new[]{"tRNS","iCCP","gAMA","acTL"})Refuse(()=>PngImage.Decode(Wire(1,1,type,16,false,new byte[bpp+1],extra)));Refuse(()=>PngImage.Decode(Wire(1,1,type,16,false,new byte[bpp])));Refuse(()=>PngImage.Decode(Wire(1,1,type,16,false,new byte[bpp+2])));var filter=new byte[bpp+1];filter[0]=5;Refuse(()=>PngImage.Decode(Wire(1,1,type,16,false,filter)));}
        Same(new byte[4],PngImage.Decode(Wire(1,1,4,16,false,new byte[5])).Rgba);Same(new byte[4],PngImage.Decode(Wire(1,1,6,16,false,new byte[9])).Rgba);
        var bad=Create().Png;bad[^1]^=1;Refuse(()=>PngImage.Decode(bad));Refuse(()=>PngImage.Decode(Create().Png,80));
    }
    static void Bounds()
    {
        const int w=16*1024*1024/8;foreach(var adam in new[]{false,true})
        {var bad=Wire(w+1,1,6,16,adam,[]);var start=GC.GetAllocatedBytesForCurrentThread();for(var n=0;n<8;n++){try{_=PngImage.Decode(bad);}catch(InvalidDataException e)when(e.Message.Contains("envelope",StringComparison.Ordinal)){continue;}throw new Exception("Expected refusal before inflate");}if(GC.GetAllocatedBytesForCurrentThread()-start>512*1024)throw new Exception("Rejection allocated large arrays");}
        var exact=PngImage.Decode(Wire(w,1,6,16,false,new byte[w*8+1]));Eq(w,exact.Width);Eq((byte)0,exact.Rgba[^1]);
    }
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static byte[] Stored(ImageConversionResult result){using var r=Open(result.Package);return r.GetPageResources(1).ReadImageData(result.Pages[0].ResourceId);}
    static void Import()
    {
        var s=Create();var raw=ImageConverter.Build([new(s.Png)]);Same(s.Png,Stored(raw));var norm=ImageConverter.Build([new(s.Png)],new(){NormalizePng=true});Same(s.Rgba,PngImage.Decode(Stored(norm)).Rgba);var limits=new ImageConversionLimits(MaxDecodeWork:norm.DecodeWork){MaxTranscodedBytes=(int)norm.TranscodedBytes};Same(Stored(norm),Stored(ImageConverter.Build([new(s.Png)],new(Limits:limits){NormalizePng=true})));Refuse(()=>ImageConverter.Build([new(s.Png)],new(Limits:limits with{MaxDecodeWork=limits.MaxDecodeWork-1}){NormalizePng=true}));Refuse(()=>ImageConverter.Build([new(s.Png)],new(Limits:limits with{MaxTranscodedBytes=limits.MaxTranscodedBytes-1}){NormalizePng=true}));var twice=ImageConverter.Build([new(s.Png),new(s.Png)],new(){NormalizePng=true});Eq(norm.DecodeWork,twice.DecodeWork);Eq(norm.TranscodedBytes,twice.TranscodedBytes);Eq(2*norm.InputPixels,twice.InputPixels);
    }
    internal static OfdPackageBuilder Document(bool control)
    {
        var s=Create(adam:true);var image=control?PngEncoder.EncodeRgba(s.Width,s.Height,s.Rgba):s.Png;var d=new FixedDocumentBuilder(new("png-alpha16-207",Title:"中文透明图片表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var template=d.AddTemplate("表头");template.AddText("中文表单",new(5,5,60,10),font,5,y:7);var id=d.AddEncodedImage(image,"PNG");for(var i=0;i<2;i++)d.AddPage().UseTemplate(template.Id).AddImage(id,new(10,20,40,25),new(Alpha:179,Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 30 0 L 30 20 L 0 20 C"))));using var r=Open(d.BuildPackage());var e=new OfdAnnotationEditor(r,new(2026,11,5));e.AddImage(1,new(new(55,20,18,18),203,"owned",new(2026,11,5)),image);return e.Build();
    }
    static void Pipeline()
    {
        using var a=Open(Document(false));using var c=Open(Document(true));Same(PageRasterizer.Render(a,1,160,120),PageRasterizer.Render(c,1,160,120),"Native source/control");var pdfA=PdfExporter.Build(a,flattenAnnotations:true);var pdfC=PdfExporter.Build(c,flattenAnnotations:true);var failureAssets=Assets();if(failureAssets!=null){File.WriteAllBytes(Path.Combine(failureAssets,"source-first.pdf"),pdfA);File.WriteAllBytes(Path.Combine(failureAssets,"control-first.pdf"),pdfC);}// Encoded16/8-bit assets give annotation edits different content-derived DocIDs.
        // Keep each same-input byte gate; the independent probe compares all page content/SMask pixels.
        Same(pdfA,PdfExporter.Build(a,flattenAnnotations:true),"Repeated source PDF");Same(pdfC,PdfExporter.Build(c,flattenAnnotations:true),"Repeated control PDF");using var ae=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,3).Build());using var ce=Open(new OfdEditor(c,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,3).Build());using var am=Open(OfdMerger.Build([new(ae),new(a)]));using var cm=Open(OfdMerger.Build([new(ce),new(c)]));Eq(5,am.GetPageCount());for(var i=1;i<=5;i++)Same(PageRasterizer.Render(am,i,160,160),PageRasterizer.Render(cm,i,160,160));var assets=Assets();if(assets!=null){File.WriteAllBytes(Path.Combine(assets,"source.ofd"),Bytes(Document(false)));File.WriteAllBytes(Path.Combine(assets,"control.ofd"),Bytes(Document(true)));}
    }
    static void Layout()
    {
        var s=Create(adam:true);var canvas=new VectorCanvas(new(0,0,50,40));canvas.DrawImage(new FlowImageAsset(s.Png),new(1,1,2,2),new(2,3,20,20));var actual=PngImage.Decode(canvas.BuildDrawing().Single().Image!.GetPngBytes());var expected=new List<byte>();for(var y=1;y<3;y++)for(var x=1;x<3;x++)expected.AddRange(s.Rgba.AsSpan((y*s.Width+x)*4,4).ToArray());Same(expected.ToArray(),actual.Rgba);var flow=new FlowDocument();flow.AddImage(s.Png,width:40);using var r=Open(flow.Build().Package);_=PdfExporter.Build(r);
    }
}
