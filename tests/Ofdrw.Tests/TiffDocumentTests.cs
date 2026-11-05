using System.Buffers.Binary;
using System.Text.Json;
using Ofdrw.Imaging;
using PngImage=Ofdrw.Imaging.PngImage;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Tool;
using Ofdrw.Packaging;
internal static class TiffDocumentTests
{
    internal static readonly(string,Action)[] Cases=[
        ("TIFF complete page chains preserve authored scan pixels codecs endian and declared labels",Pixels),
        ("TIFF document chains reject cycles truncated later pages shared ranges and ambiguous tags",Malformed),
        ("TIFF document page total pixel work and input budgets are exact and results owned",Budgets),
        ("Image conversion explicitly expands TIFF pages with aggregate accounting and unchanged defaults",Conversion),
        ("Chinese multipage scan conversion survives PDF SVG native rotation and merge against PNG controls",Documents)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures/TiffDocuments");
    static string Assets=>Path.Combine(ThirdTests.AssetDirectory,"tiff-documents");
    static byte[] B(string n)=>File.ReadAllBytes(Path.Combine(Root,n+".tif"));
    static byte[] P(string n,int i)=>File.ReadAllBytes(Path.Combine(Root,$"{n}-{i}.png"));
    static void Yes(bool v){if(!v)throw new Exception("TIFF document assertion failed");}
    static void Same(byte[]a,byte[]b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected TIFF document refusal");}
    static ushort U16(byte[]b,int at)=>b[0]=='I'?BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at)):BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    static uint U32(byte[]b,int at)=>b[0]=='I'?BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)):BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
    static void W32(byte[]b,int at,uint n){if(b[0]=='I')BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at),n);else BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(at),n);}
    static int Link(byte[]b,int ifd)=>ifd+2+U16(b,ifd)*12;
    static int Field(byte[]b,int ifd,int tag){for(var at=ifd+2;at<Link(b,ifd);at+=12)if(U16(b,at)==tag)return at;throw new Exception("Missing authored field");}
    static readonly string[] Names=["mixed","deflate","fax","big-endian"];
    static void Pixels()
    {
        foreach(var name in Names)
        {
            var raw=B(name);var before=raw.ToArray();var d=TiffDecoder.DecodeDocument(raw);Yes(d.Pages.Count==3);Same(raw,before);Reject(()=>TiffDecoder.Decode(raw));
            for(var i=0;i<3;i++){var page=d.Pages[i];var png=PngImage.Decode(P(name,i+1));Yes(page.Index==i+1&&page.PageNumber==new[]{2,0,1}[i]&&page.DeclaredPageCount==3&&page.Image.Width==png.Width&&page.Image.Height==png.Height);Same(page.Image.Rgba,png.Rgba);}
            // Legal backwards offsets follow next-IFD links, not sorted offsets or labels.
            var reversed=raw.ToArray();var first=(int)U32(raw,4);var second=(int)U32(raw,Link(raw,first));var third=(int)U32(raw,Link(raw,second));
            W32(reversed,4,(uint)third);W32(reversed,Link(raw,third),(uint)second);W32(reversed,Link(raw,second),(uint)first);W32(reversed,Link(raw,first),0);
            var back=TiffDecoder.DecodeDocument(reversed);for(var i=0;i<3;i++)Same(back.Pages[i].Image.Rgba,d.Pages[2-i].Image.Rgba);
        }
    }
    static void Malformed()
    {
        foreach(var name in new[]{"mixed","big-endian"})
        {
            var raw=B(name);var first=(int)U32(raw,4);var second=(int)U32(raw,Link(raw,first));var third=(int)U32(raw,Link(raw,second));
            void Bad(Action<byte[]> edit){var b=raw.ToArray();edit(b);Reject(()=>TiffDecoder.DecodeDocument(b));}
            Bad(b=>W32(b,Link(b,third),(uint)first));Bad(b=>W32(b,Link(b,second),(uint)second));Bad(b=>W32(b,Link(b,third),4));Bad(b=>W32(b,Link(b,second),(uint)raw.Length+2));
            Bad(b=>W32(b,Field(b,third,254)+8,1));Bad(b=>W32(b,Field(b,third,254)+8,4));
            Bad(b=>W32(b,Field(b,third,297)+4,1));
            Bad(b=>W32(b,Field(b,second,273)+8,U32(b,Field(b,first,273)+8)));
            for(var missing=1;missing<=16;missing++){var truncated=raw[..^missing];Reject(()=>TiffDecoder.DecodeDocument(truncated));}
            Reject(()=>ImageConverter.Build([new(raw[..^1])],new(){ExpandTiffPages=true}));
        }
    }
    static void Budgets()
    {
        var raw=B("mixed");var d=TiffDecoder.DecodeDocument(raw);var l=new TiffDocumentLimits(new(MaxBytes:raw.Length),3,d.Pixels,d.WorkUnits);Yes(TiffDecoder.DecodeDocument(raw,l).WorkUnits==d.WorkUnits);
        Reject(()=>TiffDecoder.DecodeDocument(raw,l with{MaxPages=2}));Reject(()=>TiffDecoder.DecodeDocument(raw,l with{MaxTotalPixels=d.Pixels-1}));Reject(()=>TiffDecoder.DecodeDocument(raw,l with{MaxTotalWork=d.WorkUnits-1}));Reject(()=>TiffDecoder.DecodeDocument(raw,l with{PageLimits=new(MaxBytes:raw.Length-1)}));Reject(()=>TiffDecoder.DecodeDocument(raw,l with{PageLimits=new(MaxPixels:1)}));Reject(()=>TiffDecoder.DecodeDocument(raw,l with{PageLimits=new(MaxEntries:1)}));Reject(()=>TiffDecoder.DecodeDocument(raw,l with{MaxPages=65}));
        d.Pages[0].Image.Rgba.AsSpan().Clear();Yes(TiffDecoder.DecodeDocument(raw).Pages[0].Image.Rgba[3]==255);
    }
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static readonly DocumentInfo Info=new("tiff-document218",Title:"中文多页扫描表单",CreationDate:new(2026,11,5));
    static void Conversion()
    {
        var tiff=B("mixed");var png=P("mixed",1);var o=new ImageConversionOptions(50,40,2){ExpandTiffPages=true};var r=ImageConverter.Build([new(png),new(tiff),new(tiff)],o,Info);Yes(r.Pages.Count==7&&r.InputBytes==png.Length+2*tiff.Length);
        using var reader=Open(r.Package);
        for(var i=0;i<7;i++){var p=r.Pages[i];Yes(p.SourceInputIndex==(i==0?0:i<4?1:2));Yes(p.TiffPageNumber==(i==0?null:(i-1)%3+1));var expected=PngImage.Decode(P("mixed",i==0?1:(i-1)%3+1));Same(PngImage.Decode(reader.GetPageResources(i+1).ReadImageData(p.ResourceId)).Rgba,expected.Rgba);}
        var l=new ImageConversionLimits(7,(int)r.InputBytes,r.InputPixels,r.DecodeWork){MaxTranscodedBytes=(int)r.TranscodedBytes};var exact=o with{Limits=l};Yes(ImageConverter.Build([new(png),new(tiff),new(tiff)],exact,Info).DecodeWork==r.DecodeWork);
        foreach(var limits in new[]{l with{MaxImages=6},l with{MaxInputBytes=l.MaxInputBytes-1},l with{MaxPixels=l.MaxPixels-1},l with{MaxDecodeWork=l.MaxDecodeWork-1},l with{MaxTranscodedBytes=l.MaxTranscodedBytes-1}})Reject(()=>ImageConverter.Build([new(png),new(tiff),new(tiff)],o with{Limits=limits},Info));
        Reject(()=>ImageConverter.Build([new(tiff)],o with{ExpandTiffPages=false},Info));Reject(()=>ImageConverter.Build([new(tiff,10,null)],o,Info));
        Same(Bytes(ImageConverter.Build([new(png)],o,Info).Package),Bytes(ImageConverter.Build([new(png)],o with{ExpandTiffPages=false},Info).Package));
        Directory.CreateDirectory(Assets);File.WriteAllText(Path.Combine(Assets,"trace.json"),JsonSerializer.Serialize(new{r.Pages,r.InputBytes,r.InputPixels,r.DecodeWork,r.TranscodedBytes}));
    }
    static void Documents()
    {
        Directory.CreateDirectory(Assets);var source=ImageConverter.Build([new(B("mixed"))],new(50,40,2){ExpandTiffPages=true},Info).Package;var control=ImageConverter.Build(Enumerable.Range(1,3).Select(i=>new ImagePageInput(P("mixed",i))).ToArray(),new(50,40,2),Info).Package;
        source.Write(Path.Combine(Assets,"source.ofd"),overwrite:true);control.Write(Path.Combine(Assets,"control.ofd"),overwrite:true);
        using var a=Open(source);using var c=Open(control);using var ae=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).RotatePage(2,90).DuplicatePage(1,4).Build());using var ce=Open(new OfdEditor(c,modificationDate:new(2026,11,5)).RotatePage(2,90).DuplicatePage(1,4).Build());using var am=Open(OfdMerger.Build([new(a),new(ae)]));using var cm=Open(OfdMerger.Build([new(c),new(ce)]));
        foreach(var(left,right)in new[]{(a,c),(ae,ce),(am,cm)}){for(var page=1;page<=left.GetPageCount();page++)Same(PageRasterizer.Render(left,page,100,80),PageRasterizer.Render(right,page,100,80));_=PdfExporter.Build(left);_=SvgPageExporter.Build(left,1);}
    }
}
