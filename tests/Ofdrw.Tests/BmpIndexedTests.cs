using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class BmpIndexedTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Indexed BMP MSB-first pixels arbitrary palette and DWORD rows match exact authored RGBA",Pixels),
        ("Indexed BMP short palettes important colors and unused nibble padding do not create pixels",ShortPalettes),
        ("Indexed BMP malformed palette indices counts extents and reserved alpha refuse",Malformed),
        ("Indexed BMP bounded bytes pixels work and caller ownership precede output",Budgets),
        ("Indexed BMP writer registration failure consumes no ID and snapshots source",Registration),
        ("Indexed BMP template nested composite transforms clipping and edit merge match RGB24",Pipeline),
        ("Indexed BMP flow table direct canvas and PNG controls retain exact opaque pixels",Consumers),
        ("Indexed BMP malformed shared resource refuses semantic output atomically",Refusal)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Expected identical bytes");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or EndOfStreamException){return;}throw new Exception("Expected bounded BMP refusal");}
    static void Put(byte[] b,int at,int v)=>BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at),v);
    static byte[] Rgb(int index)=>[(byte)(255-index*17),(byte)(index*73+11),(byte)(index*29+23)];
    static int Index(int x,int y,int colors)=>(x*7+y*13+x/3)%colors;
    static byte[] Expected(int w,int h,int colors)
    {var b=new byte[w*h*4];for(var y=0;y<h;y++)for(var x=0;x<w;x++){var c=Rgb(Index(x,y,colors));var at=(y*w+x)*4;Array.Copy(c,0,b,at,3);b[at+3]=255;}return b;}
    internal static byte[] Bmp(int bits=1,bool top=false,int w=17,int h=9,int used=0)
    {
        var colors=used==0?1<<bits:used;var stride=((w*bits+31)/32)*4;var offset=54+4*colors;var b=new byte[offset+stride*h];b[0]=66;b[1]=77;Put(b,2,b.Length);Put(b,10,offset);Put(b,14,40);Put(b,18,w);Put(b,22,top?-h:h);b[26]=1;b[28]=(byte)bits;Put(b,34,stride*h);Put(b,46,used);
        for(var i=0;i<colors;i++){var c=Rgb(i);b[54+i*4]=c[2];b[55+i*4]=c[1];b[56+i*4]=c[0];}
        for(var y=0;y<h;y++)for(var x=0;x<w;x++){var at=offset+(top?y:h-1-y)*stride+x*bits/8;var index=Index(x,y,colors);b[at]|=(byte)(index<<(8-bits-(x*bits&7)));}
        return b;
    }
    static byte[] Control(int bits,bool top=false,int used=0)
    {var rgba=Expected(17,9,used==0?1<<bits:used);return BmpEncoder.EncodeRgb(17,9,rgba.Where((_,i)=>i%4!=3).ToArray(),0);}
    static void Pixels()
    {
        Directory.CreateDirectory(ThirdTests.AssetDirectory);
        foreach(var bits in new[]{1,4,8})foreach(var top in new[]{false,true})foreach(var w in new[]{1,2,3,4,7,8,9,15,16,17,31,32,33})
        {var bytes=Bmp(bits,top,w,3);var snapshot=bytes.ToArray();var d=BmpDecoder.Decode(bytes);Eq(w,d.Width);Eq(3,d.Height);Same(Expected(w,3,1<<bits),d.Rgba);Same(snapshot,bytes);Put(bytes,34,0);Same(d.Rgba,BmpDecoder.Decode(bytes).Rgba);}
        foreach(var bits in new[]{1,4,8})foreach(var top in new[]{false,true})File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,$"indexed-{bits}-{(top?"top":"bottom")}.bmp"),Bmp(bits,top));
    }
    static void ShortPalettes()
    {
        foreach(var bits in new[]{1,4,8})foreach(var colors in new[]{1,Math.Min(3,1<<bits)})foreach(var top in new[]{false,true})
        {var b=Bmp(bits,top,5,3,colors);Put(b,50,colors);Same(Expected(5,3,colors),BmpDecoder.Decode(b).Rgba);var offset=54+4*colors;var stride=((5*bits+31)/32)*4;for(var y=0;y<3;y++){var end=(5*bits+7)/8;if((5*bits&7)!=0)b[offset+y*stride+end-1]|=(byte)((1<<(8-(5*bits&7)))-1);for(var x=end;x<stride;x++)b[offset+y*stride+x]=255;}Same(Expected(5,3,colors),BmpDecoder.Decode(b).Rgba);}
        foreach(var bits in new[]{4,8})File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,$"indexed-{bits}-short.bmp"),Bmp(bits,used:3));
    }
    static void Malformed()
    {
        foreach(var bits in new[]{1,4,8})
        {
            foreach(var(at,value)in new[]{(46,(1<<bits)+1),(46,-1),(50,(1<<bits)+1),(10,54),(10,55),(10,54+4*(1<<bits)+1),(30,1),(30,2),(30,3),(14,108),(28,2),(34,1),(18,int.MaxValue),(22,int.MinValue)}){var b=Bmp(bits);Put(b,at,value);Refuse(()=>BmpDecoder.Decode(b));}
            var nonzero=Bmp(bits);nonzero[57]=255;Refuse(()=>BmpDecoder.Decode(nonzero));
            for(var n=54;n<54+4*(1<<bits);n+=3){var b=Bmp(bits)[..n];Put(b,2,b.Length);Refuse(()=>BmpDecoder.Decode(b));}
            var truncated=Bmp(bits)[..^1];Put(truncated,2,truncated.Length);Refuse(()=>BmpDecoder.Decode(truncated));var extra=Bmp(bits).Concat(new byte[]{0}).ToArray();Put(extra,2,extra.Length);Refuse(()=>BmpDecoder.Decode(extra));
            var small=Bmp(bits,used:1);small[58]=255;for(var n=0;n<2;n++)Refuse(()=>BmpDecoder.Decode(small)); // index1..255 must not wrap into entry0.
        }
    }
    static void Budgets()
    {
        foreach(var bits in new[]{1,4,8}){var b=Bmp(bits);var expected=b.Length+17*9*4;Refuse(()=>BmpDecoder.Decode(b,new(MaxBytes:b.Length-1)));Refuse(()=>BmpDecoder.Decode(b,new(MaxPixels:152)));Refuse(()=>BmpDecoder.Decode(b,new(MaxWork:expected-1)));var v=BmpDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:153,MaxWork:expected));Eq((long)expected,v.WorkUnits);Same(Expected(17,9,1<<bits),v.Rgba);v.Rgba[0]=0;Eq((byte)255,BmpDecoder.Decode(b).Rgba[0]);}
        var image=Bmp(4,used:3);var r=ImageConverter.Build([new(image)]);Eq(r.DecodeWork,ImageConverter.Build([new(image)],new(Limits:new(MaxDecodeWork:r.DecodeWork))).DecodeWork);Refuse(()=>ImageConverter.Build([new(image)],new(Limits:new(MaxDecodeWork:r.DecodeWork-1))));
    }
    static FixedDocumentBuilder Builder()=>new(new("indexed-bmp178",Title:"索引扫描表单",CreationDate:new(2026,11,4)),new(-3,7,100,80));
    static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Save(OfdPackageBuilder b,string name){using var m=new MemoryStream();b.Write(m);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,name),m.ToArray());}
    static void Registration()
    {
        var d=Builder();var control=Builder();var bad=Bmp(4,used:3);bad[66]=255;Refuse(()=>d.AddEncodedImage(bad,"BMP"));Refuse(()=>d.AddEncodedImage(Bmp(),"PNG"));var bytes=Bmp();Eq(control.AddEncodedImage(Bmp(),"BMP"),d.AddEncodedImage(bytes,"bmp"));Array.Fill(bytes,(byte)0);d.AddPage().AddImage(new(1),new(0,10,34,18));control.AddPage().AddImage(new(1),new(0,10,34,18));using var a=new MemoryStream();using var b=new MemoryStream();d.BuildPackage().Write(a);control.BuildPackage().Write(b);Same(a.ToArray(),b.ToArray());
    }
    static OfdPackageBuilder Document(bool rgb=false)
    {
        var d=Builder();var images=new[]{1,4,8}.Select(bits=>d.AddEncodedImage(rgb?Control(bits):Bmp(bits,bits==4),"BMP")).ToArray();var f=d.AddEmbeddedFont("OfdrwLayoutCJK-Regular",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));var template=d.AddTemplate("扫描页眉",new(-3,7,100,80));template.AddText("中文表单测试",new(2,9,90,10),f,4,x:1,y:7);template.AddImage(images[0],new(65,10,17,9));var c=d.AddComposite(34,18,x=>x.AddImage(images[1],new(0,0,34,18)));var nested=d.AddComposite(34,18,x=>x.AddComposite(c,new(0,0,34,18)));
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(template.Id);p.AddImage(images[0],new(2,24,34,18));p.AddComposite(nested,new(44,24,34,18));p.AddImage(images[2],new(10,48,34,18),new(Transform:i==0?new(1,.1,.2,1,0,0):new(-1,0,0,1,34,0),Clips:ClipSet.Polygon(PathData.Parse("M 1 1 L 31 1 L 31 15 L 1 15 C"))));}
        return d.BuildPackage();
    }
    static void Pipeline()
    {
        var s=Document();var c=Document(true);using var r=Open(s);using var control=Open(c);for(var page=1;page<=2;page++){Same(PageRasterizer.Render(r,page,200,160),PageRasterizer.Render(control,page,200,160));Same(SvgPageExporter.Build(r,page),SvgPageExporter.Build(control,page));}Same(PdfExporter.Build(r),PdfExporter.Build(control));
        using var edited=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merge=Open(OfdMerger.Build([new(r),new(edited)]));Eq(5,merge.GetPageCount());_=PdfExporter.Build(merge);_=SvgPageExporter.Build(merge,5);Save(s,"indexed-bmp.ofd");Save(c,"indexed-bmp-control.ofd");
    }
    static void Consumers()
    {
        var b=Bmp(8,used:3);var rgba=Expected(17,9,3);var converted=ImageConverter.Build([new(b)],new(PageWidth:17,PageHeight:9,PixelsPerMillimeter:1));Eq("BMP",converted.Pages[0].InputFormat);using(var r=Open(converted.Package)){var stored=r.GetPageResources(1).ReadImageData(converted.Pages[0].ResourceId);Same(rgba,Ofdrw.Imaging.PngImage.Decode(stored).Rgba);}
        var a=new FlowImageAsset(b);var flow=new FlowDocument();var font=flow.AddFont("Owned",FourthTests.CjkBytes);flow.AddImageBlock(a,34,18).AddStyledTable([new[]{new FlowTableCell(""){Image=new(a,17,9)}}],[1],new(font));using var f=Open(flow.Build().Package);_=PdfExporter.Build(f);var canvas=new VectorCanvas(new(0,0,100,80));canvas.DrawImage(a,new(3,4,34,18));Same(rgba,Ofdrw.Imaging.PngImage.Decode(canvas.BuildDrawing().Single().Image!.GetPngBytes()).Rgba);canvas.DrawImage(new FlowImageAsset(PngEncoder.EncodeRgba(17,9,rgba)),new(3,4,34,18));var d=Builder();canvas.DrawTo(d.AddPage());using var cr=Open(d.BuildPackage());_=SvgPageExporter.Build(cr,1);
    }
    static void Refusal()
    {
        using var r=Open(Document());var changed=new OfdPackageBuilder();foreach(var path in r.Parts){var b=r.ReadPart(path);if(path.EndsWith(".bmp",StringComparison.OrdinalIgnoreCase))b[57]=1;changed.AddPart(path,b);}using var bad=Open(changed);for(var n=0;n<2;n++){Refuse(()=>PageRasterizer.Render(bad,1,200,160));foreach(var write in new Action<Stream>[]{s=>PdfExporter.Write(bad,s),s=>SvgPageExporter.Write(bad,1,s)}){using var o=new MemoryStream();o.Write([3,7]);o.Position=1;Refuse(()=>write(o));Eq(1L,o.Position);Same(new byte[]{3,7},o.ToArray());}}
        Save(changed,"indexed-bmp-refused.ofd");
    }
}
