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

internal static class CanvasRasterTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Canvas crops selected raster formats to immutable exact decoded RGBA PNG samples",Pixels),
        ("Canvas raster paints retain mixed order affine frames alpha clip and saved path state",State),
        ("Canvas codec work failures are charged without a paint and repeated sources receive no cache credit",Budgets),
        ("Canvas invalid geometry and unsupported raster modes do not publish drawing state",Refusals),
        ("Canvas raster content survives nested composite template page edits merge and all exporters",Pipeline),
        ("Authored Chinese mixed-format canvas and equivalent PNG controls emit actual OFD PDF fixtures",Workflow)
    ];
    record Input(string Name,string Format,byte[] Bytes);
    static string Fixture(string n)=>Path.Combine(AppContext.BaseDirectory,"Fixtures",n);
    static IEnumerable<Input> Sources()
    {
        yield return new("sequential.jpg","JPEG",JpegFixture.Create(width:8,height:8,components:3));yield return new("progressive.jpg","JPEG",JpegFixture.Create(progressive:true,width:8,height:8));
        yield return new("rgb.bmp","BMP",BmpEncoder.EncodeRgb(4,3,Enumerable.Range(0,36).Select(v=>(byte)(v*7)).ToArray()));yield return new("indexed.bmp","BMP",BmpIndexedTests.Bmp(4,w:7,h:5));
        yield return new("palette.gif","GIF",File.ReadAllBytes(Fixture("Gif/transparent89.gif")));yield return new("packbits.tif","TIFF",File.ReadAllBytes(Fixture("PackBitsTiff/rgb-byte-repeat.tif")));yield return new("deflate.tif","TIFF",File.ReadAllBytes(Fixture("DeflateTiff/ii-c8-p2-pred1.tif")));yield return new("original.png","PNG",TwentySecondTests.Pattern());
    }
    static(int Width,int Height,byte[] Rgba) Decode(Input input)
    {
        switch(input.Format){case"JPEG":{var d=JpegDecoder.Decode(input.Bytes);return(d.Width,d.Height,d.Rgba);}case"BMP":{var d=BmpDecoder.Decode(input.Bytes);return(d.Width,d.Height,d.Rgba);}case"GIF":{var d=GifDecoder.Decode(input.Bytes);return(d.Width,d.Height,d.Rgba);}case"TIFF":{var d=TiffDecoder.Decode(input.Bytes);return(d.Width,d.Height,d.Rgba);}default:{var d=PngImage.Decode(input.Bytes);return(d.Width,d.Height,d.Rgba);}}
    }
    static ImagePixelBox Crop(int width,int height)=>new(width>2?1:0,height>2?1:0,Math.Min(2,width),Math.Min(2,height));
    static void Eq<T>(T x,T y){if(!Equals(x,y))throw new Exception($"Expected {x}, actual {y}");}
    static void Same(byte[] x,byte[] y)=>Eq(true,x.SequenceEqual(y));
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream(Bytes(p));return OfdReader.Open(s);}
    static void Pixels()
    {
        foreach(var input in Sources())
        {
            var decoded=Decode(input);var a=new FlowImageAsset(input.Bytes);input.Bytes.AsSpan().Clear();var crop=Crop(decoded.Width,decoded.Height);var c=new VectorCanvas(new(0,0,100,80));c.DrawImage(a,crop,new(5,7,24,18));var paint=c.BuildDrawing().Single().Image!;var actual=PngImage.Decode(paint.GetPngBytes());Eq(crop.Width,actual.Width);Eq(crop.Height,actual.Height);for(var y=0;y<crop.Height;y++)for(var x=0;x<crop.Width;x++)for(var channel=0;channel<4;channel++)Eq(decoded.Rgba[((y+crop.Y)*decoded.Width+x+crop.X)*4+channel],actual.Rgba[(y*crop.Width+x)*4+channel]);var snapshot=paint.GetPngBytes();snapshot[0]=0;Eq((byte)137,paint.GetPngBytes()[0]);Eq(1,c.ImageUsage.DecodeAttempts);Eq(1,c.ImageUsage.PaintedImages);
        }
    }
    static void State()
    {
        foreach(var input in Sources())
        {var a=new FlowImageAsset(input.Bytes);var c=new VectorCanvas(new(10,15,80,60));c.BeginPath().MoveTo(1,2).LineTo(3,4).Save().Translate(5,4).BeginPath().Rect(0,0,4,3).Clip().SetTransform(new(1,.25,.5,1,4,3)).SetGlobalAlpha(.5).DrawImage(a,Crop(a.PixelWidth,a.PixelHeight),new(2,3,6,4));c.Restore().DrawImage(a,new(50,35,12,10)).Stroke();var paints=c.BuildDrawing();Eq(3,paints.Count);Eq(new AffineMatrix(6,1.5,2,4,7.5,6.5),paints[0].Image!.Style.Transform!.Value);Eq((byte)127,paints[0].Image!.Style.Alpha!.Value);Eq(false,paints[0].Image!.Style.Clips!.TransformWithObject);Eq<ClipSet?>(null,paints[1].Image!.Style.Clips);Eq("M 1 2 L 3 4",paints[2].Path!.Path.ToString());Refuse<NotSupportedException>(()=>c.Build());}
    }
    static void Budgets()
    {
        var jpeg=new FlowImageAsset(JpegFixture.Create());var small=new VectorCanvas(new(0,0,100,80),null,new(MaxWork:600));Refuse<InvalidDataException>(()=>small.DrawImage(jpeg,new(0,0,1,1),new(0,0,10,10)));Eq(600L,small.ImageUsage.Work);Eq(1,small.ImageUsage.DecodeAttempts);Eq(0,small.ImageUsage.PaintedImages);Refuse<InvalidDataException>(()=>small.DrawImage(jpeg,new(0,0,1,1),new(0,0,10,10)));Eq(1,small.ImageUsage.DecodeAttempts);small.FillRect(1,1,1,1);Eq(1,small.Build().Count);
        var repeated=new VectorCanvas(new(0,0,100,80));repeated.DrawImage(jpeg,new(0,0,1,1),new(0,0,10,10));var once=repeated.ImageUsage.Work;repeated.DrawImage(jpeg,new(0,0,1,1),new(0,0,10,10));Eq(2*once,repeated.ImageUsage.Work);Eq(2,repeated.ImageUsage.DecodeAttempts);var exact=new VectorCanvas(new(0,0,100,80),null,new(MaxWork:once));exact.DrawImage(jpeg,new(0,0,1,1),new(0,0,10,10));Eq(once,exact.ImageUsage.Work);Refuse<InvalidDataException>(()=>exact.DrawImage(jpeg,new(0,0,1,1),new(0,0,10,10)));Eq(1,exact.ImageUsage.PaintedImages);
        foreach(var input in Sources()){var asset=new FlowImageAsset(input.Bytes);var area=(long)asset.PixelWidth*asset.PixelHeight;var one=new VectorCanvas(new(0,0,100,80),null,new(MaxSourcePixels:area));one.DrawImage(asset,new(1,1,2,2));Refuse<InvalidDataException>(()=>one.DrawImage(asset,new(1,1,2,2)));Eq(1,one.ImageUsage.DecodeAttempts);var stored=new VectorCanvas(new(0,0,100,80),null,new(MaxStoredBytes:1));Refuse<InvalidDataException>(()=>stored.DrawImage(asset,new(1,1,2,2)));Eq(0,stored.ImageUsage.PaintedImages);Eq(1,stored.ImageUsage.DecodeAttempts);Eq(0L,stored.ImageUsage.StoredBytes);}
    }
    static void Refusals()
    {
        foreach(var input in Sources()){var a=new FlowImageAsset(input.Bytes);var c=new VectorCanvas(new(0,0,100,80));Refuse<ArgumentOutOfRangeException>(()=>c.DrawImage(a,new(int.MaxValue,0,int.MaxValue,1),new(0,0,1,1)));Eq(0,c.ImageUsage.DecodeAttempts);Eq(0,c.BuildDrawing().Count);}
        Refuse<NotSupportedException>(()=>new FlowImageAsset(JpegFixture.Create(components:4)));Refuse<InvalidDataException>(()=>new FlowImageAsset(JpegFixture.Create()[..^2]));
    }
    static OfdPackageBuilder Document(bool control)
    {
        var d=new FixedDocumentBuilder(new(control?"canvas-raster-control188":"canvas-raster188",Title:"中文图片绘制",CreationDate:new(2026,11,4)),new(0,0,100,90));var font=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Fixture("LayoutFont/OfdrwLayoutCJK-Regular.otf")));var template=d.AddTemplate("Mixed raster canvas");var canvas=new VectorCanvas(new(10,15,80,60));canvas.SetFillColor(new(30,70,220)).FillRect(0,0,80,60);var i=0;
        foreach(var input in Sources()){var decoded=Decode(input);var asset=new FlowImageAsset(control?PngEncoder.EncodeRgba(decoded.Width,decoded.Height,decoded.Rgba):input.Bytes);canvas.Save().Translate(4+(i%4)*18,5+(i/4)*24).Rotate(i%2==0?0d:15d).BeginPath().Rect(0,0,14,18).Clip().SetGlobalAlpha(.65).DrawImage(asset,Crop(decoded.Width,decoded.Height),new(0,0,16,20)).Restore();i++;}canvas.DrawTo(template);d.AddPage().UseTemplate(template.Id).AddText("中文表单",new(5,2,90,10),font,4,y:6);var composite=d.AddComposite(100,90,c=>new VectorCanvas(new(0,0,100,90)).DrawImage(new FlowImageAsset(Sources().First().Bytes),new(10,15,40,30)).DrawToComposite(c));d.AddPage().AddComposite(composite,new(0,0,100,90)).AddText("中文测试",new(5,2,90,10),font,4,y:6);return d.BuildPackage();
    }
    static void Pipeline()
    {
        using var a=Open(Document(false));using var b=Open(Document(true));for(var page=1;page<=2;page++){Same(PageRasterizer.Render(a,page,200,180),PageRasterizer.Render(b,page,200,180));_=SvgPageExporter.Build(a,page);}_=PdfExporter.Build(a);using var edit=Open(new OfdEditor(a,modificationDate:new(2026,11,4)).RotatePage(1,90).DuplicatePage(1,3).Build());using var merged=Open(OfdMerger.Build([new(edit),new(a)]));Eq(5,merged.GetPageCount());_=PdfExporter.Build(merged);foreach(var part in merged.Parts.Where(p=>p.EndsWith(".png",StringComparison.Ordinal)))_=PngImage.Decode(merged.ReadPart(part));
    }
    static void Workflow()
    {
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);var source=Document(false);source.Write(Path.Combine(dir,"canvas-raster.ofd"),overwrite:true);Document(true).Write(Path.Combine(dir,"canvas-raster-control.ofd"),overwrite:true);using var r=Open(source);File.WriteAllBytes(Path.Combine(dir,"canvas-raster.pdf"),PdfExporter.Build(r));foreach(var input in Sources())File.WriteAllBytes(Path.Combine(dir,"canvas-raster-"+input.Name),input.Bytes);
    }
}
