using System.Text.Json;
using PngImage=Ofdrw.Imaging.PngImage;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Tool;
internal static class OrientedTiffTests
{
    internal static readonly(string,Action)[] Cases=[
        ("oriented TIFF all eight directions across strip decode routes match independent pixels",Pixels),
        ("oriented TIFF invalid direction type count and truncations refuse",Malformed),
        ("oriented TIFF exact decoding budgets and result ownership",Budgets),
        ("oriented TIFF import Canvas flow and failed writer registration",Consumers),
        ("Chinese oriented TIFF resource template annotation edit merge native PDF SVG",Documents)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures/OrientedTiff");
    static byte[] B(string n)=>File.ReadAllBytes(Path.Combine(Root,n+".tif"));
    static void Same(byte[]a,byte[]b){if(!a.AsSpan().SequenceEqual(b))throw new Exception("Oriented TIFF exact bytes differ");}
    static void Yes(bool v){if(!v)throw new Exception("Oriented TIFF assertion failed");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected oriented TIFF refusal");}
    static string[] Names(){using var j=JsonDocument.Parse(File.ReadAllText(Path.Combine(Root,"cases.json")));return j.RootElement.GetProperty("cases").EnumerateArray().Select(v=>v.GetProperty("name").GetString()!).ToArray();}
    static void Pixels(){foreach(var n in Names()){var b=B(n);var original=b.ToArray();var d=TiffDecoder.Decode(b);var p=PngImage.Decode(File.ReadAllBytes(Path.Combine(Root,n+".png")));Yes(d.Width==p.Width&&d.Height==p.Height);Same(p.Rgba,d.Rgba);Same(original,b);}}
    static void Malformed(){foreach(var f in Directory.GetFiles(Root,"bad-*.tif"))Reject(()=>TiffDecoder.Decode(File.ReadAllBytes(f)));foreach(var n in new[]{"rgb-2","packbits-5","lzw-7","deflate-8"}){var b=B(n);for(var i=0;i<b.Length;i++){var shortInput=b[..i];Reject(()=>TiffDecoder.Decode(shortInput));}}}
    static void Budgets()
    {
        foreach(var n in new[]{"rgb-2","packbits-5","lzw-7","deflate-8","fax-6"})
        {
            var b=B(n);var d=TiffDecoder.Decode(b);var count=d.Width*d.Height;var l=new TiffDecodeLimits(MaxBytes:b.Length,MaxPixels:count,MaxWork:d.WorkUnits);Same(d.Rgba,TiffDecoder.Decode(b,l).Rgba);Reject(()=>TiffDecoder.Decode(b,l with{MaxWork=d.WorkUnits-1}));Reject(()=>TiffDecoder.Decode(b,l with{MaxPixels=count-1}));Reject(()=>TiffDecoder.Decode(b,l with{MaxBytes=b.Length-1}));var plain=TiffDecoder.Decode(B(n[..n.LastIndexOf('-')]+"-1"));Yes(d.WorkUnits==plain.WorkUnits+8L*count);d.Rgba.AsSpan().Clear();Yes(TiffDecoder.Decode(b).Rgba[3]==255);
        }
        var basis=TiffDecoder.Decode(B("rgb-1"));int[][] permutations=[[0,1,2,3,4,5],[2,1,0,5,4,3],[5,4,3,2,1,0],[3,4,5,0,1,2],[0,3,1,4,2,5],[3,0,4,1,5,2],[5,2,4,1,3,0],[2,5,1,4,0,3]];Yes(basis.Width==3&&basis.Height==2);for(var i=0;i<8;i++)Same(permutations[i].SelectMany(j=>basis.Rgba.Skip(j*4).Take(4)).ToArray(),TiffDecoder.Decode(B("rgb-"+(i+1))).Rgba);
    }
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Consumers()
    {
        var b=B("palette-7");var expected=TiffDecoder.Decode(b).Rgba;var imported=ImageConverter.Build([new(b),new(b)]);Yes(imported.Pages[0].PixelWidth==5&&imported.Pages[0].PixelHeight==19);using var r=Open(imported.Package);var stored=r.GetPageResources(1).ReadImageData(imported.Pages[0].ResourceId);Same(expected,PngImage.Decode(stored).Rgba);Yes(imported.DecodeWork==ImageConverter.Build([new(b)]).DecodeWork);
        Reject(()=>ImageConverter.Build([new(b)],new(Limits:new(MaxDecodeWork:imported.DecodeWork-1))));
        var asset=new FlowImageAsset(b);Yes(asset.PixelWidth==5&&asset.PixelHeight==19);var c=new VectorCanvas(new(0,0,30,30));c.DrawImage(asset,new(1,1,3,2),new(0,0,15,10));var crop=PngImage.Decode(c.BuildDrawing().Single().Image!.GetPngBytes());Same(expected[(6*4)..(9*4)].Concat(expected[(11*4)..(14*4)]).ToArray(),crop.Rgba);
        var f=new FlowDocument();f.AddImage(b,width:30);using var fr=Open(f.Build().Package);_=PdfExporter.Build(fr);_=SvgPageExporter.Build(fr,1);
        var d=new FixedDocumentBuilder(new("oriented-registration"));Reject(()=>d.AddEncodedImage(B("bad-zero"),"TIFF"));var clean=new FixedDocumentBuilder(new("oriented-registration"));Yes(d.AddEncodedImage(b,"TIFF")==clean.AddEncodedImage(b,"TIFF"));
    }
    static OfdPackageBuilder Document(bool control)
    {
        var b=control?File.ReadAllBytes(Path.Combine(Root,"palette-7.png")):B("palette-7");var d=new FixedDocumentBuilder(new("oriented213",Title:"中文方向表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var id=d.AddEncodedImage(b,control?"PNG":"TIFF");var t=d.AddTemplate();t.AddText("中文表单",new(5,5,65,10),font,5,y:7);
        for(var i=0;i<2;i++)d.AddPage().UseTemplate(t.Id).AddImage(id,new(10,20,40,25),new(Alpha:179,Transform:new(.9,.1,-.1,.9,2,0),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 35 0 L 35 20 L 0 20 C"))));
        using var r=Open(d.BuildPackage());var editor=new OfdAnnotationEditor(r,new(2026,11,5));editor.AddImage(1,new(new(55,20,18,18),203,"owned",new(2026,11,5)),b);return editor.Build();
    }
    static void Documents()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"oriented-tiff");Directory.CreateDirectory(dir);
        foreach(var control in new[]{false,true}){var p=Document(control);p.Write(Path.Combine(dir,control?"control.ofd":"source.ofd"),overwrite:true);}
        using var a=OfdReader.Open(Path.Combine(dir,"source.ofd"));using var c=OfdReader.Open(Path.Combine(dir,"control.ofd"));
        var ap=new OfdEditor(a,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();var cp=new OfdEditor(c,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();using var ar=Open(ap);using var cr=Open(cp);using var am=Open(OfdMerger.Build([new(a),new(ar)]));using var cm=Open(OfdMerger.Build([new(c),new(cr)]));
        foreach(var (left,right)in new[]{(a,c),(ar,cr),(am,cm)}){Yes(left.GetPageCount()==right.GetPageCount());for(var i=1;i<=left.GetPageCount();i++)Same(PageRasterizer.Render(left,i,160,120),PageRasterizer.Render(right,i,160,120));_=PdfExporter.Build(left,flattenAnnotations:true);_=SvgPageExporter.Build(left,1,new(FlattenAnnotations:true));}
    }
}
