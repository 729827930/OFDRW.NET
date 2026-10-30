using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Layout;
using Ofdrw.Tool;

internal static class SixtyEighthTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("GIF global local transparent interlaced palettes match independently decoded PNG",Pixels),
        ("GIF dictionary growth KwKwK and full12bit deferred clear decode",Dictionary),
        ("GIF complete stream validation refuses second image and rendering extensions",Extensions),
        ("GIF malformed palette flags and incomplete or excess LZW output refuse",Malformed),
        ("GIF truncation at every byte and trailing data fail explicitly",Truncation),
        ("GIF exact work byte pixel subblock budgets precede output and retain caller bytes",Budgets),
        ("GIF failed registration consumes no identity and valid registration snapshots",Registration),
        ("GIF standalone and shared cell image flow preserve caller snapshots",Flow),
        ("GIF native PDF quarter-turn and collision-safe merge match independent PNG",Rendering),
        ("GIF cached paths revalidate each alias declaration and corruption preserves streams",Cache)
    ];
    static string PathOf(string name)=>Path.Combine(AppContext.BaseDirectory,"Fixtures","Gif",name);
    static byte[] Bytes(string name="palette87")=>File.ReadAllBytes(PathOf(name+".gif"));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded refusal");}
    static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    static OfdPackageBuilder Package(byte[] data,string format="GIF")
    {var b=new FixedDocumentBuilder(new("owned-gif68"),new(0,0,40,30));var id=b.AddEncodedImage(data,format);b.AddPage().AddImage(id,new(0,0,40,30));return b.BuildPackage();}
    static int ImageAt(byte[] data)=>Array.IndexOf(data,(byte)0x2c); // Fixed owned fixture palette contains no0x2c.
    static byte[] Insert(byte[] data,int at,byte[] extra)=>[..data.AsSpan(0,at),..extra,..data.AsSpan(at)];
    static byte[] Codes(int width,params int[] codes)
    {
        var b=Bytes();b[6]=(byte)width;b[7]=(byte)(width>>8);b[8]=1;b[9]=0;var at=ImageAt(b);b[at+5]=(byte)width;b[at+6]=(byte)(width>>8);b[at+7]=1;b[at+8]=0;
        var packed=new byte[(codes.Length*3+7)/8];for(var i=0;i<codes.Length;i++)for(var bit=0;bit<3;bit++)packed[(i*3+bit)/8]|=(byte)(((codes[i]>>bit)&1)<<((i*3+bit)%8));
        return [..b.AsSpan(0,at+10),(byte)2,(byte)packed.Length,..packed,0,0x3b];
    }
    static void Pixels()
    {
        foreach(var name in new[]{"palette87","transparent89","local89","interlaced89","deferred-clear","dictionary89"})
        {var d=GifDecoder.Decode(Bytes(name));var png=Ofdrw.Imaging.PngImage.Decode(File.ReadAllBytes(PathOf(name+".png")));Eq(png.Width,d.Width);Eq(png.Height,d.Height);Same(png.Rgba,d.Rgba);Eq(true,d.WorkUnits>0);}
    }
    static void Dictionary()
    {
        var a=GifDecoder.Decode(Bytes("kwkwk"));Eq(3,a.Width);for(var i=0;i<3;i++)Same(a.Rgba.AsSpan(i*4,4).ToArray(),new byte[]{20,130,220,255});
        var longCodes=GifDecoder.Decode(Bytes("deferred-clear"));Eq(64,longCodes.Width);Eq(97,longCodes.Height);Same(longCodes.Rgba,Ofdrw.Imaging.PngImage.Decode(File.ReadAllBytes(PathOf("deferred-clear.png"))).Rgba);
        Same(GifDecoder.Decode(Codes(1,4,4,4,0,5)).Rgba,new byte[]{20,130,220,255});
        Refuse(()=>GifDecoder.Decode(Codes(1,4,7,5)));Refuse(()=>GifDecoder.Decode(Codes(1,0,5)));Refuse(()=>GifDecoder.Decode(Codes(1,4,5)));Refuse(()=>GifDecoder.Decode(Codes(1,4,0,0,5)));
    }
    static void Extensions()
    {
        var b=Bytes("transparent89");var comment=new byte[]{0x21,0xfe,3,65,66,67,0};Same(GifDecoder.Decode(b).Rgba,GifDecoder.Decode(Insert(Insert(b,25,comment),b.Length-1+comment.Length,comment)).Rgba);
        Refuse(()=>GifDecoder.Decode(Insert(Bytes(),25,comment)));
        foreach(var label in new byte[]{0xff,1,0x80})Refuse(()=>GifDecoder.Decode(Insert(b,25,new byte[]{0x21,label,0})));
        Refuse(()=>GifDecoder.Decode(Insert(b,b.Length-1,b.AsSpan(ImageAt(b),b.Length-1-ImageAt(b)).ToArray())));
        var control=new byte[]{0x21,0xf9,4,1,0,0,0,0};Refuse(()=>GifDecoder.Decode(Insert(b,25,control)));Refuse(()=>GifDecoder.Decode(Insert(b,b.Length-1,control)));
        foreach(var flags in new byte[]{2,8,12,0xe0}){var copy=b.ToArray();copy[28]=flags;Refuse(()=>GifDecoder.Decode(copy));}
    }
    static void Malformed()
    {
        foreach(var index in new[]{6,8}){var b=Bytes();b[index]=b[index+1]=0;Refuse(()=>GifDecoder.Decode(b));}
        var transparent=Bytes("transparent89");transparent[31]=4;Refuse(()=>GifDecoder.Decode(transparent));
        var background=Bytes();background[11]=4;Refuse(()=>GifDecoder.Decode(background));
        var aspect=Bytes();aspect[12]=1;Refuse(()=>GifDecoder.Decode(aspect));
        var version=Bytes();version[10]|=8;Refuse(()=>GifDecoder.Decode(version));
        var colorResolution=Bytes();colorResolution[10]|=0x70;Same(GifDecoder.Decode(Bytes()).Rgba,GifDecoder.Decode(colorResolution).Rgba);
        foreach(var field in new[]{1,3,9}){var b=Bytes();b[ImageAt(b)+field]|=field==9?(byte)8:(byte)1;Refuse(()=>GifDecoder.Decode(b));}
        var palette=Bytes();palette[10]=0;palette=[..palette.AsSpan(0,13),..palette.AsSpan(25)];Refuse(()=>GifDecoder.Decode(palette));
        foreach(var min in new byte[]{0,1,9,255}){var b=Bytes();b[ImageAt(b)+10]=min;Refuse(()=>GifDecoder.Decode(b));}
    }
    static void Truncation()
    {var b=Bytes();for(var n=0;n<b.Length;n++)Refuse(()=>GifDecoder.Decode(b.AsSpan(0,n)));Refuse(()=>GifDecoder.Decode([..b,0]));var bad=b.ToArray();bad[3]=(byte)'0';Refuse(()=>GifDecoder.Decode(bad));}
    static void Budgets()
    {
        var b=Bytes();var snapshot=b.ToArray();var good=GifDecoder.Decode(b);Refuse(()=>GifDecoder.Decode(b,new(MaxBytes:b.Length-1)));Refuse(()=>GifDecoder.Decode(b,new(MaxPixels:11)));Refuse(()=>GifDecoder.Decode(b,new(MaxWork:good.WorkUnits-1)));Eq(good.WorkUnits,GifDecoder.Decode(b,new(MaxWork:good.WorkUnits)).WorkUnits);
        Refuse(()=>GifDecoder.Decode(Bytes("deferred-clear"),new(MaxSubBlocks:1)));Refuse(()=>GifDecoder.Decode(b,new(MaxSubBlocks:0)));Refuse(()=>GifDecoder.Decode(b,new(MaxSubBlocks:65537)));Refuse(()=>GifDecoder.Decode(b,new(MaxPixels:4*1024*1024+1)));Refuse(()=>GifDecoder.Decode(b,new(MaxBytes:32*1024*1024+1)));
        var huge=b.ToArray();huge[6]=huge[7]=huge[8]=huge[9]=255;Refuse(()=>GifDecoder.Decode(huge));Same(b,snapshot);good.Rgba[0]=0;Eq((byte)20,GifDecoder.Decode(b).Rgba[0]);
    }
    static void Registration()
    {
        var b=new FixedDocumentBuilder(new("gif-atomic"));var clean=new FixedDocumentBuilder(new("gif-atomic"));Refuse(()=>b.AddEncodedImage(Bytes()[..^1],"GIF"));Refuse(()=>b.AddEncodedImage(Bytes(),"PNG"));var data=Bytes();Eq(clean.AddEncodedImage(data,"GIF"),b.AddEncodedImage(data,"gif"));data[13]=99;b.AddPage().AddImage(new(1),new(0,0,40,30));clean.AddPage().AddImage(new(1),new(0,0,40,30));using var a=new MemoryStream();using var c=new MemoryStream();b.BuildPackage().Write(a);clean.BuildPackage().Write(c);Same(a.ToArray(),c.ToArray());
    }
    static void Flow()
    {
        var bytes=Bytes();var asset=new FlowImageAsset(bytes);var f=new FlowDocument(new(60,70,5,5,5,5),new("gif-flow68"));var font=f.AddFont("Owned",SyntheticFont.Create());f.AddImage(bytes,30);f.AddStyledTable([new[]{new FlowTableCell(""){Image=new(asset,12,8)}}],[1],new(font));bytes[13]=0;using var r=Open(f.Build().Package);Eq(2,r.GetPage(1).Objects.Count(x=>x.Kind=="ImageObject"));Eq(true,PageRasterizer.Render(r,1,60,70).Any(x=>x!=255));Eq(true,PdfExporter.Build(r).Length>100);
    }
    static void Rendering()
    {
        using var a=Open(Package(Bytes("transparent89")));using var p=Open(Package(File.ReadAllBytes(PathOf("transparent89.png")),"PNG"));Same(PageRasterizer.Render(p,1,80,60),PageRasterizer.Render(a,1,80,60));Same(PdfExporter.Build(p),PdfExporter.Build(a));
        using var e=Open(new OfdEditor(a,modificationDate:new(2026,10,30)).DuplicatePage(1,2).RotatePage(2,90).Build());using var m=Open(OfdMerger.Build([new(a),new(e)]));Eq(3,m.GetPageCount());Same(PageRasterizer.Render(a,1,80,60),PageRasterizer.Render(m,1,80,60));Eq(true,PdfExporter.Build(m).Length>100);
    }
    static void Cache()
    {
        var b=new FixedDocumentBuilder(new("gif-cache68"),new(0,0,40,30));var a=b.AddEncodedImage(Bytes(),"GIF");var c=b.AddEncodedImage(Bytes(),"GIF");b.AddPage().AddImage(a,new(0,0,20,30)).AddImage(c,new(20,0,20,30));using var original=Open(b.BuildPackage());
        foreach(var format in new string?[]{null,"gif","PNG","BMP","JPEG"})
        {
            var copy=new OfdPackageBuilder();foreach(var part in original.Parts){var raw=original.ReadPart(part);if(part.EndsWith(".xml",StringComparison.Ordinal)){var xml=OfdXml.Load(new MemoryStream(raw));var media=xml.Descendants(OfdXml.Namespace+"MultiMedia").ToArray();if(media.Length==2){media[1].RequireElement("MediaFile").Value=media[0].RequireElement("MediaFile").Value;media[1].SetAttributeValue("Format",format);raw=OfdXml.Serialize(xml);}}copy.AddPart(part,raw);}using var r=Open(copy);
            if(format is null or "gif"){_=PageRasterizer.Render(r,1,40,30);_=PdfExporter.Build(r);}else{Refuse(()=>PageRasterizer.Render(r,1,40,30));Refuse(()=>PdfExporter.Build(r));}
        }
        var corrupt=Bytes();corrupt[^1]=0;Refuse(()=>GifDecoder.Decode(corrupt));
    }
}
