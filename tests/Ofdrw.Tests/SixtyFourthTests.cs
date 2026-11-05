using System.Buffers.Binary;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Layout;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Png=Ofdrw.Imaging.PngImage;

internal static class SixtyFourthTests
{
    internal static readonly (string Name,Action Run)[] Cases=
    [
        ("packed gray MSB rows and all five byte filters ignore undefined padding",Gray),
        ("packed indexed colors preserve short alpha tables and default opaque entries",Indexed),
        ("PNG transparency masks unused upper bits before source-sample comparison",Transparency),
        ("packed PNG palette order counts invalid indices and compressed rows refuse",Malformed),
        ("packed PNG bounded pixels and caller-owned buffers remain explicit",Bounds),
        ("packed PNG real resource native PDF rotation and merge equal RGBA controls",Document),
        ("packed PNG paragraph and table images retain validated caller snapshots",Flow)
    ];
    internal static byte[] Make(int type,int depth,int w,int h,int[] samples,byte[]? palette=null,byte[]? transparency=null,bool filters=true)
    {
        var channels=type switch{2=>3,4=>2,6=>4,_=>1};var stride=(w*channels*depth+7)/8;var rows=new byte[stride*h];
        for(var y=0;y<h;y++)for(var x=0;x<w*channels;x++)
        {
            var sample=samples[y*w*channels+x];var bit=x*depth;
            if(depth==16)BinaryPrimitives.WriteUInt16BigEndian(rows.AsSpan(y*stride+x*2),(ushort)sample);
            else if(depth==8)rows[y*stride+x]=(byte)sample;
            else rows[y*stride+bit/8]|=(byte)(sample<<(8-depth-(bit&7)));
        }
        // Padding is deliberately nonzero and is included in filtering.
        if((w*channels*depth&7)!=0)for(var y=0;y<h;y++)rows[(y+1)*stride-1]|=(byte)((1<<(8-(w*channels*depth&7)))-1);
        var raw=new byte[(stride+1)*h];var bpp=Math.Max(1,(channels*depth+7)/8);
        for(var y=0;y<h;y++)
        {
            var filter=filters?y%5:0;raw[y*(stride+1)]=(byte)filter;
            for(var x=0;x<stride;x++)
            {
                var a=x>=bpp?rows[y*stride+x-bpp]:0;var b=y>0?rows[(y-1)*stride+x]:0;var c=y>0&&x>=bpp?rows[(y-1)*stride+x-bpp]:0;var p=a+b-c;var pa=Math.Abs(p-a);var pb=Math.Abs(p-b);var pc=Math.Abs(p-c);var predict=filter switch{0=>0,1=>a,2=>b,3=>(a+b)/2,_=>pa<=pb&&pa<=pc?a:pb<=pc?b:c};raw[y*(stride+1)+x+1]=unchecked((byte)(rows[y*stride+x]-predict));
            }
        }
        using var compressed=new MemoryStream();using(var z=new ZLibStream(compressed,CompressionLevel.SmallestSize,true))z.Write(raw);
        var header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,w);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),h);header[8]=(byte)depth;header[9]=(byte)type;
        var chunks=new List<(string,byte[])>{("IHDR",header)};if(palette!=null)chunks.Add(("PLTE",palette));if(transparency!=null)chunks.Add(("tRNS",transparency));chunks.Add(("IDAT",compressed.ToArray()));chunks.Add(("IEND",[]));return Encode(chunks);
    }
    private static byte[] Encode(IEnumerable<(string Name,byte[] Bytes)> chunks)
    {
        using var output=new MemoryStream();output.Write(new byte[]{137,80,78,71,13,10,26,10});Span<byte> n=stackalloc byte[4];foreach(var(name,data)in chunks){BinaryPrimitives.WriteInt32BigEndian(n,data.Length);output.Write(n);var tag=System.Text.Encoding.ASCII.GetBytes(name);output.Write(tag);output.Write(data);uint crc=uint.MaxValue;foreach(var value in tag.Concat(data)){crc^=value;for(var i=0;i<8;i++)crc=(crc&1)!=0?(crc>>1)^0xedb88320:crc>>1;}BinaryPrimitives.WriteUInt32BigEndian(n,~crc);output.Write(n);}return output.ToArray();
    }
    private static List<(string,byte[])> Chunks(byte[] bytes)
    {var list=new List<(string,byte[])>();for(var p=8;p<bytes.Length;){var n=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p));list.Add((System.Text.Encoding.ASCII.GetString(bytes,p+4,4),bytes.AsSpan(p+8,n).ToArray()));p+=n+12;}return list;}
    private static void Gray()
    {
        foreach(var depth in new[]{1,2,4})foreach(var w in new[]{1,3,7,9,17})
        {
            var max=(1<<depth)-1;var samples=Enumerable.Range(0,w*5).Select(i=>i%(max+1)).ToArray();var image=Png.Decode(Make(0,depth,w,5,samples));
            for(var i=0;i<samples.Length;i++){var expected=(byte)(samples[i]*255/max);Exact(new[]{expected,expected,expected,(byte)255},image.Rgba.AsSpan(i*4,4).ToArray());}
        }
    }
    private static byte[] Palette=>[20,40,60,200,150,100,50,170,230];
    private static void Indexed()
    {
        foreach(var depth in new[]{1,2,4,8})
        {var count=depth==1?2:3;var palette=Palette[..(count*3)];var samples=Enumerable.Range(0,45).Select(i=>i%count).ToArray();var input=Make(3,depth,9,5,samples,palette,[0,117]);var p=Png.Decode(input);Exact(p.Rgba,Ofdrw.Graphics.PngImage.Decode(input).Rgba);for(var i=0;i<samples.Length;i++){var s=samples[i];Exact(new[]{palette[s*3],palette[s*3+1],palette[s*3+2],s==0?(byte)0:s==1?(byte)117:(byte)255},p.Rgba.AsSpan(i*4,4).ToArray());}}
    }
    private static void Transparency()
    {
        foreach(var depth in new[]{1,2,4,8})
        {var p=Png.Decode(Make(0,depth,2,1,[0,1],transparency:[0xab,1]));Eq((byte)255,p.Rgba[3]);Eq((byte)0,p.Rgba[7]);}
        var rgb=Png.Decode(Make(2,8,2,1,[13,57,119,1,2,3],transparency:[0xaa,13,0xbb,57,0xcc,119]));Eq((byte)0,rgb.Rgba[3]);Eq((byte)255,rgb.Rgba[7]);
    }
    private static void Malformed()
    {
        var valid=Make(3,2,3,1,[0,1,2],Palette,[0]);
        Throws(()=>Png.Decode(Make(3,1,1,1,[0],Palette)));Throws(()=>Png.Decode(Make(3,2,1,1,[3],Palette)));Throws(()=>Png.Decode(Make(3,2,1,1,[0])));Throws(()=>Png.Decode(Make(0,1,1,1,[0],Palette)));Throws(()=>Png.Decode(Make(3,2,1,1,[0],Palette,[0,1,2,3])));
        var list=Chunks(valid);(list[1],list[2])=(list[2],list[1]);Throws(()=>Png.Decode(Encode(list)));list=Chunks(valid);list.Insert(3,("PLTE",Palette));Throws(()=>Png.Decode(Encode(list)));
        // Original valid Gray16 black fixture is now supported; retain it with an exact pixel assertion.
        Exact(new byte[]{0,0,0,255},Png.Decode(Make(0,16,1,1,[0])).Rgba);
        foreach(var(type,depth)in new[]{(3,16),(2,4),(4,2),(6,1)})Throws(()=>Png.Decode(Make(type,depth,1,1,new int[type==2?3:type==4?2:type==6?4:1],type==3?Palette:null)));
        var corrupt=valid.ToArray();corrupt[^1]^=1;Throws(()=>Png.Decode(corrupt));Throws(()=>Png.Decode(valid[..^1]));
        list=Chunks(valid);var idat=list.FindIndex(x=>x.Item1=="IDAT");list[idat]=("IDAT",[0,0,0]);Throws(()=>Png.Decode(Encode(list)));list=Chunks(valid);list[0].Item2[12]=1;Throws(()=>Png.Decode(Encode(list)));
    }
    private static void Bounds()
    {
        var bytes=Make(0,1,3,1,[0,1,0]);var copy=bytes.ToArray();Throws(()=>Png.Decode(bytes,2));Throws(()=>Png.Decode(bytes,0));var one=Png.Decode(bytes);one.Rgba[0]=77;Eq((byte)0,Png.Decode(bytes).Rgba[0]);Exact(bytes,copy);
        var chunks=Chunks(bytes);BinaryPrimitives.WriteInt32BigEndian(chunks[0].Item2,4*1024*1024);BinaryPrimitives.WriteInt32BigEndian(chunks[0].Item2.AsSpan(4),2);Throws(()=>Png.Decode(Encode(chunks)));
    }
    private static OfdReader Open(OfdPackageBuilder package){using var s=new MemoryStream();package.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdPackageBuilder Package(byte[] data){var b=new FixedDocumentBuilder(new("owned-packed-png64"),new(0,0,30,20));var id=b.AddEncodedImage(data,"PNG");b.AddPage().AddImage(id,new(0,0,30,20));return b.BuildPackage();}
    private static void Document()
    {
        var packed=Make(3,2,3,2,[0,1,2,2,1,0],Palette,[0,117]);var decoded=Png.Decode(packed);using var source=Open(Package(packed));using var control=Open(Package(PngEncoder.EncodeRgba(decoded.Width,decoded.Height,decoded.Rgba)));Exact(PageRasterizer.Render(source,1,60,40),PageRasterizer.Render(control,1,60,40));Exact(PdfExporter.Build(source),PdfExporter.Build(control));
        using var edit=Open(new OfdEditor(source,modificationDate:new(2026,10,30)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merge=Open(OfdMerger.Build([new(source),new(control),new(edit)]));Eq(4,merge.GetPageCount());Exact(PageRasterizer.Render(source,1,60,40),PageRasterizer.Render(merge,3,60,40));Eq(true,PdfExporter.Build(merge).Length>100);
    }
    private static void Flow()
    {
        var bytes=Make(0,2,3,1,[0,1,3],transparency:[0,1]);var asset=new FlowImageAsset(bytes);var flow=new FlowDocument(new(60,70,5,5,5,5),new("owned-packed-flow64"));var font=flow.AddFont("Owned",SyntheticFont.Create());flow.AddImage(bytes,width:30);flow.AddStyledTable([new[]{new FlowTableCell(""){Image=new(asset,12,8)}}],[1],new(font,Size:4));bytes[^1]^=1;using var r=Open(flow.Build().Package);Eq(2,r.GetPage(1).Objects.Count(o=>o.Kind=="ImageObject"));Eq(true,PdfExporter.Build(r).Length>100);
    }
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Expected exact bytes.");}
    private static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}.");}
    private static void Throws(Action run){try{run();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected explicit PNG refusal.");}
}
