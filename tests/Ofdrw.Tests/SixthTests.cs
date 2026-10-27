using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;

internal static class SixthTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("actual JPEG baseline progressive gray RGB and restart streams reconstruct exact samples", JpegPixels),
        ("JPEG marker-valid corrupt Huffman padding and restart data fail actual decode", CorruptEntropy),
        ("JPEG byte pixel coefficient scan and work limits abort deterministically", DecodeLimits),
        ("partial progressive previews and 16-bit quantization are explicit unsupported subsets", UnsupportedJpeg),
        ("PDF and native preview require actual JPEG decode before output", ImagePipeline),
        ("OFD writer and reader preserve horizontal glyph scaling with physical advances", HorizontalModel),
        ("shaped horizontal text scales glyph origins while retaining Unicode mappings", ShapedScale),
        ("PDF horizontal scaling preserves search operators and native glyph widths", HorizontalDrawing),
        ("horizontal scaling limits reject invalid values without false outputs", ScaleBounds),
        ("page ContentBox and BleedBox map to PDF hints for nonzero physical origin", PageHints),
        ("native ApplicationBox clips all drawing and outside areas are blank", NativeApplication),
        ("writer page areas reject ambiguous or invalid physical geometry", WriterAreaBounds)
    ];
    private static OfdReader Open(FixedDocumentBuilder writer){using var data=new MemoryStream();writer.Write(data);data.Position=0;return OfdReader.Open(data);}
    private static void JpegPixels()
    {
        foreach(var progressive in new[]{false,true})foreach(var channels in new[]{1,3})foreach(var restart in new[]{0,1,3})
        {
            var decoded=JpegDecoder.Decode(JpegFixture.Create(progressive,17,9,channels,restart));Equal(17,decoded.Width);Equal(9,decoded.Height);for(var i=0;i<decoded.Rgba.Length;i++)Equal(i%4==3?(byte)255:(byte)128,decoded.Rgba[i]);Equal(true,decoded.WorkUnits>0);
        }
        Equal(true,JpegDecoder.Decode(JpegFixture.Create(components:3,nonInterleaved:true,sampling:68)).Rgba.Where((_,i)=>i%4!=3).All(v=>v==128));
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"authored-jpeg.jpg"),JpegFixture.Create());
    }
    private static void CorruptEntropy()
    {
        var jpeg=JpegFixture.Create();var at=JpegFixture.EntropyOffset(jpeg);jpeg[at]=128;Equal(8,Ofdrw.Converter.JpegImageInfo.Read(jpeg).Width);Throws<InvalidDataException>(()=>JpegDecoder.Decode(jpeg));
        jpeg=JpegFixture.Create();at=JpegFixture.EntropyOffset(jpeg);jpeg[at]=0;Equal(8,Ofdrw.Converter.JpegImageInfo.Read(jpeg).Width);Throws<InvalidDataException>(()=>JpegDecoder.Decode(jpeg));
        jpeg=JpegFixture.Create(width:16,restartInterval:1);at=JpegFixture.EntropyOffset(jpeg);jpeg[at+2]=209;Equal(16,Ofdrw.Converter.JpegImageInfo.Read(jpeg).Width);Throws<InvalidDataException>(()=>JpegDecoder.Decode(jpeg));
        File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"corrupt-entropy.jpg"),jpeg);
    }
    private static void DecodeLimits()
    {
        var data=JpegFixture.Create();Throws<InvalidDataException>(()=>JpegDecoder.Decode(data,new(MaxBytes:data.Length-1)));Throws<InvalidDataException>(()=>JpegDecoder.Decode(data,new(MaxPixels:63)));Throws<InvalidDataException>(()=>JpegDecoder.Decode(data,new(MaxCoefficientBytes:128)));Throws<InvalidDataException>(()=>JpegDecoder.Decode(data,new(MaxWork:1)));Throws<InvalidDataException>(()=>JpegDecoder.Decode(JpegFixture.Create(true),new(MaxScans:1)));Throws<ArgumentOutOfRangeException>(()=>JpegDecoder.Decode(data,new(MaxWork:0)));
    }
    private static void UnsupportedJpeg()
    {
        var bytes=JpegFixture.Create(true);var firstScanEnd=Array.IndexOf(bytes,(byte)255,JpegFixture.EntropyOffset(bytes));var preview=bytes[..firstScanEnd].Concat(new byte[]{255,217}).ToArray();
        Equal(8,Ofdrw.Imaging.JpegImageInfo.Read(preview).Width);Throws<NotSupportedException>(()=>JpegDecoder.Decode(preview));
        bytes=JpegFixture.Create();bytes[6]=16;Throws<NotSupportedException>(()=>JpegDecoder.Decode(bytes));
    }
    private static void ImagePipeline()
    {
        var writer=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,8,8));var id=writer.AddEncodedImage(JpegFixture.Create(),"JPEG");writer.AddPage().AddImage(id,new Box(0,0,8,8));using var reader=Open(writer);var pixels=PageRasterizer.Render(reader,1,8,8);Equal(true,pixels.All(v=>v==128));Equal(true,Encoding.Latin1.GetString(PdfExporter.Build(reader)).Contains("/DCTDecode",StringComparison.Ordinal));
        var bad=JpegFixture.Create();bad[JpegFixture.EntropyOffset(bad)]=128;var invalid=new FixedDocumentBuilder();var image=invalid.AddEncodedImage(bad,"JPEG");invalid.AddPage().AddImage(image,Box.A4);using var corrupt=Open(invalid);using var target=new MemoryStream();target.Write([9]);Throws<InvalidDataException>(()=>PdfExporter.Write(corrupt,target));Equal((byte)9,target.ToArray().Single());Throws<InvalidDataException>(()=>PageRasterizer.Render(corrupt,1,30,40));
    }
    private static FixedDocumentBuilder Text(double scale,bool shaped=false)
    {
        var writer=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,40,20));var font=writer.AddEmbeddedFont("Own font",SyntheticFont.Create());var page=writer.AddPage();
        if(shaped)page.AddShapedText("AB",new Box(2,2,35,15),font,10,horizontalScale:scale);else page.AddText("AB",new Box(2,2,35,15),font,10,horizontalScale:scale);return writer;
    }
    private static void HorizontalModel()
    {
        using var reader=Open(Text(0.5));var text=reader.GetPage(1).TextObjects.Single();Equal(.5,text.HorizontalScale);Equal("3",text.Codes.Single().DeltaX);Equal("AB",text.Codes.Single().Text);
    }
    private static void ShapedScale()
    {
        using var reader=Open(Text(.5,true));var text=reader.GetPage(1).TextObjects.Single();Equal(.5,text.HorizontalScale);Equal(3d,text.Codes[1].X!.Value);Equal("AB",string.Concat(reader.ExtractText()));Equal(2,reader.GetPage(1).ToXml().Descendants(OfdXml.Namespace+"CGTransform").Count());
    }
    private static void HorizontalDrawing()
    {
        using var normal=Open(Text(1));using var narrow=Open(Text(.5));var a=PageRasterizer.Render(normal,1,400,200);var b=PageRasterizer.Render(narrow,1,400,200);Equal(true,b.Count(v=>v==0)<a.Count(v=>v==0));Equal(true,Encoding.Latin1.GetString(PdfExporter.Build(narrow)).Contains("/Type3",StringComparison.Ordinal));
        var dir=ThirdTests.AssetDirectory;Text(.5).Write(Path.Combine(dir,"hscale.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(dir,"hscale.png"),PngEncoder.EncodeRgb(400,200,b));File.WriteAllBytes(Path.Combine(dir,"hscale.pdf"),PdfExporter.Build(narrow));
    }
    private static void ScaleBounds()
    {
        foreach(var scale in new[]{0d,-1,double.NaN,101})Throws<ArgumentOutOfRangeException>(()=>Text(scale));
    }
    private static void PageHints()
    {
        var area=new PageArea(new Box(20,30,120,80),new Box(25,35,100,65),new Box(30,40,90,55),new Box(21,31,118,78));var writer=new FixedDocumentBuilder();writer.AddPage().SetArea(area);using var r=Open(writer);Equal(area,r.GetPageArea(1));var raw=Encoding.Latin1.GetString(PdfExporter.Build(r));Equal(true,raw.Contains("/ArtBox",StringComparison.Ordinal));Equal(true,raw.Contains("/BleedBox",StringComparison.Ordinal));Equal(true,raw.Contains("/OfdPageArea",StringComparison.Ordinal));
        writer.Write(Path.Combine(ThirdTests.AssetDirectory,"page-hints.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"page-hints.pdf"),PdfExporter.Build(r));
        foreach(var hint in new[]{new Box(120.00000005,0,.00000001,10),new Box(-.00000005,0,.00000001,10),new Box(0,80.00000005,10,.00000001),new Box(0,-.00000005,10,.00000001),new Box(10,10,1e-16,1),new Box(10,10,1,1e-16)})
        {
            var outside=new FixedDocumentBuilder();outside.AddPage().SetArea(new(new Box(0,0,120,80),ContentBox:hint));using var bad=Open(outside);Throws<NotSupportedException>(()=>PdfExporter.Build(bad));
        }
    }
    private static void NativeApplication()
    {
        foreach(var outside in new[]{false,true})
        {
            var writer=new FixedDocumentBuilder();writer.AddPage().SetArea(new(new Box(0,0,4,4),outside?new Box(5,0,1,4):new Box(0,0,2,4)))
                .AddPath(PathData.Parse("M 0 0 L 4 0 L 4 4 L 0 4 C"),new Box(0,0,4,4),stroke:false,fill:true,fillColor:new(255,0,0));using var r=Open(writer);var pixels=PageRasterizer.Render(r,1,4,4);
            for(var y=0;y<4;y++)for(var x=0;x<4;x++)Equal(outside||x>=2?(byte)255:(byte)0,pixels[(y*4+x)*3+1]);
        }
    }
    private static void WriterAreaBounds()
    {
        var writer=new FixedDocumentBuilder();Throws<ArgumentException>(()=>writer.AddPage().SetArea(new(null,new Box(0,0,1,1))));Throws<ArgumentException>(()=>OfdPage.Create(new OfdId(1),[],Box.A4,pageArea:new(Box.A4)));
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
