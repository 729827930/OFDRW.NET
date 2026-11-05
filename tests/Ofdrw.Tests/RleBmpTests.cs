using System.Buffers.Binary;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Layout;
using Ofdrw.Tool;
using Ofdrw.Packaging;
internal static class RleBmpTests
{
    internal static readonly(string,Action)[] Cases=[("RLE4 RLE8 encoded absolute mixed rows match independent pixels",Pixels),("RLE BMP malformed extents commands rows indices and unsupported deltas refuse",Invalid),("RLE BMP byte pixel work budgets and failed registration preserve ownership",Budgets),("RLE BMP Chinese templates native PDF SVG edit merge flow canvas and import match PNG",Documents),("RLE BMP corrupt shared resource refuses native PDF SVG before output",Refusal)];
    static string Fixtures=>Path.Combine(AppContext.BaseDirectory,"Fixtures/RleBmp");
    static byte[] Chinese=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static string Assets=>Path.Combine(ThirdTests.AssetDirectory,"rle-bmp");
    static byte[] Input(string name)=>File.ReadAllBytes(Path.Combine(Fixtures,name+".bmp"));
    static byte[] Control(string name)=>File.ReadAllBytes(Path.Combine(Fixtures,name+".png"));
    static void Yes(bool b){if(!b)throw new Exception("RLE BMP assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected RLE BMP refusal");}
    static void Put(byte[] b,int at,int v)=>BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at),v);
    static int Int(byte[] b,int at)=>BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
    static byte[] Payload(byte[] original,byte[] payload){var offset=Int(original,10);var b=original[..offset].Concat(payload).ToArray();Put(b,2,b.Length);Put(b,34,payload.Length);return b;}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Pixels()
    {
        foreach(var path in Directory.GetFiles(Fixtures,"*.bmp")){var bytes=File.ReadAllBytes(path);var snap=bytes.ToArray();var d=BmpDecoder.Decode(bytes);var p=Ofdrw.Imaging.PngImage.Decode(File.ReadAllBytes(Path.ChangeExtension(path,".png")));Yes(d.Width==p.Width&&d.Height==p.Height);Same(p.Rgba,d.Rgba);Same(bytes,snap);}
    }
    static void Invalid()
    {
        Directory.CreateDirectory(Assets);
        foreach(var bits in new[]{4,8})
        {
            var input=Input($"{bits}-5-literal");var offset=Int(input,10);var n=0;
            void Bad(byte[] b){Refuse(()=>BmpDecoder.Decode(b));File.WriteAllBytes(Path.Combine(Assets,$"bad-{bits}-{n++}.bmp"),b);}
            foreach(var(at,value)in new[]{(22,-3),(34,0),(34,1),(10,offset+1),(30,bits==4?1:2),(46,2),(50,6)}){var b=input.ToArray();Put(b,at,value);Bad(b);}
            Bad(Payload(input,[6,0,0,1]));Bad(Payload(input,[1,0,0,0,0,1]));Bad(Payload(input,[0,1]));Bad(Payload(input,[0,2,0,0,0,1]));Bad(Payload(input,[5,255,0,0,5,0,0,0,5,0,0,1]));Bad(Payload(input,input[offset..].Concat(new byte[]{0}).ToArray()));
            var pad=input.ToArray();pad[offset+(bits==4?5:7)]=1;Bad(pad);
            for(var length=0;length<input.Length-offset;length++)Refuse(()=>BmpDecoder.Decode(Payload(input,input.AsSpan(offset,length).ToArray())));
        }
    }
    static void Budgets()
    {
        foreach(var bits in new[]{4,8}){var b=Input($"{bits}-17-mixed");var work=b.Length*2L+17*3*8;var d=BmpDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:51,MaxWork:work));Yes(d.WorkUnits==work);Refuse(()=>BmpDecoder.Decode(b,new(MaxBytes:b.Length-1)));Refuse(()=>BmpDecoder.Decode(b,new(MaxPixels:50)));Refuse(()=>BmpDecoder.Decode(b,new(MaxWork:work-1)));d.Rgba[0]^=255;Same(Ofdrw.Imaging.PngImage.Decode(Control($"{bits}-17-mixed")).Rgba,BmpDecoder.Decode(b).Rgba);var imp=ImageConverter.Build([new(b)]);Refuse(()=>ImageConverter.Build([new(b)],new(Limits:new(MaxDecodeWork:imp.DecodeWork-1))));}
        var a=new FixedDocumentBuilder(new("owned"));var c=new FixedDocumentBuilder(new("owned"));Refuse(()=>a.AddEncodedImage(Payload(Input("4-5-literal"),[0,2,1,0,0,1]),"BMP"));var bytes=Input("4-5-literal");Yes(a.AddEncodedImage(bytes,"BMP")==c.AddEncodedImage(bytes,"BMP"));Array.Fill(bytes,(byte)0);a.AddPage();c.AddPage();using var ar=Open(a.BuildPackage());using var cr=Open(c.BuildPackage());foreach(var path in ar.Parts)Same(ar.ReadPart(path),cr.ReadPart(path));
    }
    static OfdPackageBuilder Document(bool control)
    {
        var d=new FixedDocumentBuilder(new("rle215",Title:"中文表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL Chinese",Chinese);var t=d.AddTemplate();t.AddText("中文表单",new(5,3,65,10),font,5,y:7);
        foreach(var bits in new[]{4,8}){var image=d.AddEncodedImage(control?Control($"{bits}-17-mixed"):Input($"{bits}-17-mixed"),control?"PNG":"BMP");var page=d.AddPage().UseTemplate(t.Id);page.AddImage(image,new(8,20,51,18),new GraphicStyle(Transform:new(1,.1,-.1,1,1,0),Alpha:211));}
        return d.BuildPackage();
    }
    static void Documents()
    {
        Directory.CreateDirectory(Assets);Document(false).Write(Path.Combine(Assets,"source.ofd"),overwrite:true);Document(true).Write(Path.Combine(Assets,"control.ofd"),overwrite:true);using var a=Open(Document(false));using var c=Open(Document(true));using var ar=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var cr=Open(new OfdEditor(c,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build());using var am=Open(OfdMerger.Build([new(a),new(ar)]));using var cm=Open(OfdMerger.Build([new(c),new(cr)]));foreach(var(l,r)in new[]{(a,c),(ar,cr),(am,cm)}){for(var n=1;n<=l.GetPageCount();n++)Same(PageRasterizer.Render(l,n,160,120),PageRasterizer.Render(r,n,160,120));_=PdfExporter.Build(l);_=SvgPageExporter.Build(l,1);}
        var bytes=Input("4-17-mixed");var asset=new FlowImageAsset(bytes);var flow=new FlowDocument();flow.AddFont("Owned OFL",Chinese);flow.AddImageBlock(asset,51,9);using var f=Open(flow.Build().Package);_=PdfExporter.Build(f);var canvas=new VectorCanvas(new(0,0,80,60));canvas.DrawImage(asset,new(5,20,51,9));Same(BmpDecoder.Decode(bytes).Rgba,Ofdrw.Imaging.PngImage.Decode(canvas.BuildDrawing().Single().Image!.GetPngBytes()).Rgba);_=ImageConverter.Build([new(bytes)]);
    }
    static void Refusal()
    {
        using var r=Open(Document(false));var damaged=new OfdPackageBuilder();foreach(var path in r.Parts){var bytes=r.ReadPart(path);if(path.EndsWith(".bmp",StringComparison.OrdinalIgnoreCase))bytes[^1]=0;damaged.AddPart(path,bytes);}using var bad=Open(damaged);Refuse(()=>PageRasterizer.Render(bad,1,160,120));foreach(var write in new Action<Stream>[]{s=>PdfExporter.Write(bad,s),s=>SvgPageExporter.Write(bad,1,s)}){using var o=new MemoryStream();o.Write([3,7]);o.Position=1;Refuse(()=>write(o));Yes(o.Position==1);Same(new byte[]{3,7},o.ToArray());}
        Directory.CreateDirectory(Assets);damaged.Write(Path.Combine(Assets,"bad-resource.ofd"),overwrite:true);
    }

}
