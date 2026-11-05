using System.Buffers.Binary;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Tool;
using Ofdrw.Writer;
using PngImage=Ofdrw.Imaging.PngImage;

internal static class PngWideTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PNG16 Gray RGB full-word keys high-byte reduction all filters and Adam7 preserve hidden RGB",Pixels),
        ("PNG16 one-pixel and thin Adam7 passes have exact scanline extents",Tiny),
        ("PNG16 invalid indexed depth color metadata and malformed bytes refuse; former valid alpha input exact",Malformed),
        ("PNG16 existing raw decoded byte envelopes reject before inflate and admit maximum integral pixel boundary",Bounds),
        ("PNG16 image import retains source and explicit normalization budget identity",Import),
        ("PNG16 Chinese template annotation clip native PDF and page editmerge match explicit RGBA8 controls",Pipeline),
        ("PNG16 Canvas crop and flow images use the shared exact decoded code values",Layout)
    ];
    internal sealed record Case(byte[] Bytes,byte[] Rgba,int Width,int Height,ushort[] Words,int Type,bool Key,bool Interlaced);
    static readonly(int X,int Y,int Dx,int Dy)[] Passes=[(0,0,8,8),(4,0,8,8),(0,4,4,8),(2,0,4,4),(0,2,2,4),(1,0,2,2),(0,1,1,2)];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.AsSpan().SequenceEqual(b));
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected refusal");}
    static uint Crc(byte[] b){var v=uint.MaxValue;foreach(var a in b){v^=a;for(var i=0;i<8;i++)v=(v&1)==0?v>>1:0xedb88320^(v>>1);}return~v;}
    internal static byte[] Chunk(string name,byte[] data)
    {var result=new byte[data.Length+12];BinaryPrimitives.WriteUInt32BigEndian(result,(uint)data.Length);System.Text.Encoding.ASCII.GetBytes(name).CopyTo(result,4);data.CopyTo(result,8);BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(result.Length-4),Crc(result.AsSpan(4,data.Length+4).ToArray()));return result;}
    static byte[] Encode(int w,int h,int type,int depth,bool adam,byte[] raw,byte[]? key=null,string? extra=null)
    {var header=new byte[13];BinaryPrimitives.WriteUInt32BigEndian(header,(uint)w);BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4),(uint)h);header[8]=(byte)depth;header[9]=(byte)type;header[12]=(byte)(adam?1:0);using var packed=new MemoryStream();using(var z=new ZLibStream(packed,CompressionLevel.Optimal,true))z.Write(raw);return new byte[]{137,80,78,71,13,10,26,10}.Concat(Chunk("IHDR",header)).Concat(key==null?[]:Chunk("tRNS",key)).Concat(extra==null?[]:Chunk(extra,[0,0,0,1])).Concat(Chunk("IDAT",packed.ToArray())).Concat(Chunk("IEND",[])).ToArray();}
    internal static Case Create(int type=2,int w=9,int h=9,bool adam=false,bool key=true)
    {
        var channels=type==0?1:3;var words=new ushort[w*h*channels];var rgba=new byte[w*h*4];ushort[] match=type==0?[0x12ab]:[0x12ab,0x34cd,0x56ef];
        for(var i=0;i<w*h;i++)
        {
            for(var c=0;c<channels;c++)words[i*channels+c]=i%7==0?match[c]:i%7==1?(ushort)(match[c]+(c==0?1:0)):i%7==2?(ushort)1:i%7==3?ushort.MaxValue:i%7==4?(ushort)0xff00:(ushort)((i*719+c*1731)&65535);
            var equal=true;for(var c=0;c<channels;c++)equal&=words[i*channels+c]==match[c];for(var c=0;c<3;c++)rgba[i*4+c]=(byte)(words[i*channels+(type==0?0:c)]>>8);rgba[i*4+3]=(byte)(key&&equal?0:255);
        }
        using var raw=new MemoryStream();var passes=adam?Passes:[(0,0,1,1)];var ordinal=0;
        foreach(var(firstX,firstY,stepX,stepY)in passes)
        {
            var ww=w<=firstX?0:(w-firstX+stepX-1)/stepX;var hh=h<=firstY?0:(h-firstY+stepY-1)/stepY;if(ww==0||hh==0)continue;byte[]? previous=null;var bpp=channels*2;
            for(var y=0;y<hh;y++)
            {
                var row=new byte[ww*bpp];for(var x=0;x<ww;x++)for(var c=0;c<channels;c++)BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(x*bpp+c*2),words[((firstY+y*stepY)*w+firstX+x*stepX)*channels+c]);var filter=(ordinal+y)%5;raw.WriteByte((byte)filter);
                for(var i=0;i<row.Length;i++){var left=i<bpp?0:row[i-bpp];var up=previous==null?0:previous[i];var upper=previous==null||i<bpp?0:previous[i-bpp];var predict=filter switch{0=>0,1=>left,2=>up,3=>(left+up)/2,_=>Predict(left,up,upper)};raw.WriteByte(unchecked((byte)(row[i]-predict)));}previous=row;
            }
            ordinal++;
        }
        var keys=key?match.SelectMany(v=>new[]{(byte)(v>>8),(byte)v}).ToArray():null;return new(Encode(w,h,type,16,adam,raw.ToArray(),keys),rgba,w,h,words,type,key,adam);
    }
    static int Predict(int a,int b,int c){var p=a+b-c;var x=Math.Abs(p-a);var y=Math.Abs(p-b);var z=Math.Abs(p-c);return x<=y&&x<=z?a:y<=z?b:c;}
    static void Pixels()
    {foreach(var type in new[]{0,2})foreach(var adam in new[]{false,true})foreach(var key in new[]{false,true}){var s=Create(type,adam:adam,key:key);var d=PngImage.Decode(s.Bytes);Eq(s.Width,d.Width);Eq(s.Height,d.Height);Same(s.Rgba,d.Rgba);if(key){Eq((byte)0,d.Rgba[3]);Eq((byte)255,d.Rgba[7]);Same(d.Rgba[..3],d.Rgba[4..7]);}}}
    static void Tiny()
    {foreach(var(w,h)in new[]{(1,1),(1,9),(9,1),(3,2)})foreach(var type in new[]{0,2}){var s=Create(type,w,h,true);Same(s.Rgba,PngImage.Decode(s.Bytes).Rgba);}}
    static void Malformed()
    {foreach(var type in new[]{3,4})Refuse(()=>PngImage.Decode(Encode(1,1,type,16,false,new byte[9])));Same(new byte[4],PngImage.Decode(Encode(1,1,6,16,false,new byte[9])).Rgba);foreach(var extra in new[]{"gAMA","iCCP","acTL"})Refuse(()=>PngImage.Decode(Encode(1,1,0,16,false,[0,0,0],extra:extra)));Refuse(()=>PngImage.Decode(Encode(1,1,0,16,false,[0,0])));Refuse(()=>PngImage.Decode(Encode(1,1,0,16,false,[0,0,0,0])));var bad=Create().Bytes;bad[bad.Length-1]^=1;Refuse(()=>PngImage.Decode(bad));Refuse(()=>PngImage.Decode(Create(2,2,2).Bytes,3));}
    static void Bounds()
    {
        const int width=16*1024*1024/6;var bad=Encode(width+1,1,2,16,false,[]);var start=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<8;i++){try{_=PngImage.Decode(bad);}catch(InvalidDataException e)when(e.Message.Contains("envelope",StringComparison.Ordinal)){continue;}throw new Exception("Must refuse scanline bytes before inflate");}var allocated=GC.GetAllocatedBytesForCurrentThread()-start;if(allocated>512*1024)throw new Exception($"PNG16 rejection allocated {allocated}");
        var exact=Encode(width,1,2,16,false,new byte[width*6+1]);var d=PngImage.Decode(exact);Eq(width,d.Width);Eq((byte)255,d.Rgba[3]);Eq((byte)255,d.Rgba[^1]);
    }
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static byte[] Stored(ImageConversionResult r){using var p=Open(r.Package);return p.GetPageResources(1).ReadImageData(r.Pages[0].ResourceId);}
    static void Import()
    {var s=Create();var a=ImageConverter.Build([new(s.Bytes)]);Same(s.Bytes,Stored(a));Eq(0L,a.TranscodedBytes);var b=ImageConverter.Build([new(s.Bytes)],new(){NormalizePng=true});Same(s.Rgba,PngImage.Decode(Stored(b)).Rgba);Eq((byte)8,Stored(b)[24]);var l=new ImageConversionLimits(MaxDecodeWork:b.DecodeWork){MaxTranscodedBytes=(int)b.TranscodedBytes};Same(Stored(b),Stored(ImageConverter.Build([new(s.Bytes)],new(Limits:l){NormalizePng=true})));Refuse(()=>ImageConverter.Build([new(s.Bytes)],new(Limits:l with{MaxDecodeWork=l.MaxDecodeWork-1}){NormalizePng=true}));Refuse(()=>ImageConverter.Build([new(s.Bytes)],new(Limits:l with{MaxTranscodedBytes=l.MaxTranscodedBytes-1}){NormalizePng=true}));var duplicate=ImageConverter.Build([new(s.Bytes),new(s.Bytes)],new(){NormalizePng=true});Eq(b.DecodeWork,duplicate.DecodeWork);Eq(b.TranscodedBytes,duplicate.TranscodedBytes);Eq(2*b.InputPixels,duplicate.InputPixels);}
    static OfdPackageBuilder Document(bool control)
    {var s=Create(adam:true);var image=control?PngEncoder.EncodeRgba(s.Width,s.Height,s.Rgba):s.Bytes;var d=new FixedDocumentBuilder(new("png16-195",Title:"中文图像测试",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("表头");t.AddText("中文表单",new(5,5,60,10),font,5,y:7);var id=d.AddEncodedImage(image,"PNG");for(var i=0;i<2;i++)d.AddPage().UseTemplate(t.Id).AddImage(id,new(10,20,40,25),new(Alpha:179,Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 30 0 L 30 20 L 0 20 C"))));using var reader=Open(d.BuildPackage());var editor=new OfdAnnotationEditor(reader,new(2026,11,5));editor.AddImage(1,new(new(55,20,18,18),203,"owned",new(2026,11,5)),image);return editor.Build();}
    static void Pipeline()
    {var source=Document(false);var control=Document(true);using var a=Open(source);using var b=Open(control);Same(PageRasterizer.Render(a,1,160,120),PageRasterizer.Render(b,1,160,120));_=PdfExporter.Build(a,flattenAnnotations:true);using var edit=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,3).Build());using var merge=Open(OfdMerger.Build([new(edit),new(a)]));Eq(5,merge.GetPageCount());
        // Compare every merged occurrence with its pre-merge page, including annotation,
        // template, rotation and duplicate ordering. The external probe uses independent RGBA8 controls too.
        for(var page=1;page<=5;page++)
        {var expected=page<=3?edit:a;var expectedPage=page<=3?page:page-3;var box=expected.GetPageBox(expectedPage);Same(PageRasterizer.Render(expected,expectedPage,(int)(box.Width*2),(int)(box.Height*2)),PageRasterizer.Render(merge,page,(int)(box.Width*2),(int)(box.Height*2)));}
        _=PdfExporter.Build(merge,flattenAnnotations:true);Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"original64-gray16.png"),SixtyFourthTests.Make(0,16,1,1,[0]));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"png16.ofd"),Bytes(source));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"png16-control.ofd"),Bytes(control));foreach(var type in new[]{0,2})foreach(var adam in new[]{false,true})foreach(var key in new[]{false,true}){var s=Create(type,adam:adam,key:key);var name=$"png16-{type}-{(adam?1:0)}-{(key?1:0)}";File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,name+".png"),s.Bytes);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,name+"-rgba8.png"),PngEncoder.EncodeRgba(s.Width,s.Height,s.Rgba));}}
    static void Layout()
    {var s=Create(adam:true);var canvas=new VectorCanvas(new(0,0,50,40));canvas.DrawImage(new FlowImageAsset(s.Bytes),new(1,1,2,2),new(2,3,20,20));var actual=PngImage.Decode(canvas.BuildDrawing().Single().Image!.GetPngBytes());var expected=new List<byte>();for(var y=1;y<3;y++)for(var x=1;x<3;x++)expected.AddRange(s.Rgba.AsSpan((y*s.Width+x)*4,4).ToArray());Same(expected.ToArray(),actual.Rgba);var flow=new FlowDocument();flow.AddImage(s.Bytes,width:40);using var r=Open(flow.Build().Package);_=PdfExporter.Build(r);}
}
