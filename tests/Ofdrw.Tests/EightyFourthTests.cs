using System.Text;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class EightyFourthTests
{
    internal static readonly (string,Action)[] Cases=[
        ("Image converter uses exact natural ppm extent with centered placement",Natural),
        ("Image converter fits tall wide and dual overflow without clipping",Fit),
        ("Explicit image dimensions are paired contained and representable",Explicit),
        ("Image converter requires full PNG CRC and JPEG entropy decoding",Decode),
        ("Image pages retain original PNG JPEG encoded payloads and alpha",Payload),
        ("Repeated image pages deduplicate resources with deterministic identity",Repeat),
        ("Image conversion byte pixel count and decode work quotas reject early",Budgets),
        ("Image conversion validates page density count and supported codec plans",Options),
        ("Image input nonseek quota is bounded and caller ownership retained",Streams),
        ("Image-only packages reopen and produce actual native pixels and PDF",Render)
    ];
    private static byte[] Png(int w=16,int h=12){var rgb=new byte[w*h*3];for(var i=0;i<rgb.Length;i+=3){rgb[i]=20;rgb[i+1]=100;rgb[i+2]=200;}return PngEncoder.EncodeRgb(w,h,rgb);}
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    private static void Near(double a,double b){if(Math.Abs(a-b)>1e-9)throw new Exception($"Expected {a}, got {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or IOException or NotSupportedException or InvalidOperationException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
    private static void Natural()
    {var r=ImageConverter.Build([new(Png(60,45))]);var p=r.Pages.Single();Near(4,p.Boundary.Width);Near(3,p.Boundary.Height);Near(103,p.Boundary.X);Near(147,p.Boundary.Y);Eq(60,p.PixelWidth);Eq(45,p.PixelHeight);Eq("PNG",p.Format);using var reader=Open(r.Package);Eq(1,reader.GetPageCount());}
    private static void Fit()
    {
        foreach(var(w,h,x,y,ww,hh)in new[]{(40,200,34d,0d,12d,60d),(200,40,0d,22d,80d,16d),(200,200,10d,0d,60d,60d),(20,10,30d,25d,20d,10d)})
        {var b=ImageConverter.Build([new(Png(w,h))],new(80,60,1)).Pages.Single().Boundary;Near(x,b.X);Near(y,b.Y);Near(ww,b.Width);Near(hh,b.Height);Near((double)w/h,b.Width/b.Height);}
    }
    private static void Explicit()
    {var b=ImageConverter.Build([new(Png(),20,10)],new(80,60)).Pages[0].Boundary;Eq(new Box(30,25,20,10),b);foreach(var input in new[]{new ImagePageInput(Png(),20),new(Png(),null,10),new(Png(),81,10),new(Png(),20,61),new(Png(),0,1),new(Png(),double.NaN,1),new(Png(),1e-300,1e-300),new(Png(),1e-300,1)})Refuse(()=>ImageConverter.Build([input],new(80,60)));}
    private static void Decode()
    {var png=Png();png[40]^=1;Refuse(()=>ImageConverter.Build([new(png)]));Refuse(()=>ImageConverter.Build([new(new byte[]{137,80,78,71,13,10,26,10})]));var jpeg=JpegFixture.Create();jpeg[JpegFixture.EntropyOffset(jpeg)]=128;Refuse(()=>ImageConverter.Build([new(jpeg)]));}
    private static void Payload()
    {var a=Png();var b=JpegFixture.Create(progressive:true,components:3);var r=ImageConverter.Build([new(a),new(b)]);using var reader=Open(r.Package);foreach(var(i,raw)in new[]{(0,a),(1,b)})Eq(true,reader.GetPageResources(i+1).ReadImageData(r.Pages[i].ResourceId).SequenceEqual(raw));Eq("JPEG",r.Pages[1].Format);Eq(0,reader.ExtractText().Count);var rgba=new byte[]{255,0,0,0,0,200,100,255};var transparent=PngEncoder.EncodeRgba(2,1,rgba);var rr=ImageConverter.Build([new(transparent)]);using var r2=Open(rr.Package);Eq(true,Ofdrw.Imaging.PngImage.Decode(r2.GetPageResources(1).ReadImageData(rr.Pages[0].ResourceId)).Rgba.SequenceEqual(rgba));}
    private static void Repeat()
    {var a=Png();var r=ImageConverter.Build([new(a),new(a),new(a)]);Eq(3,r.Pages.Count);Eq(1,r.Pages.Select(p=>p.ResourceId).Distinct().Count());Eq(3L*a.Length,r.InputBytes);Eq(3L*16*12,r.InputPixels);Eq(true,Bytes(r.Package).SequenceEqual(Bytes(ImageConverter.Build([new(a),new(a),new(a)]).Package)));}
    private static void Budgets()
    {var a=Png(2,2);var once=ImageConverter.Build([new(a)]);foreach(var l in new[]{new ImageConversionLimits(MaxImages:1),new(MaxInputBytes:a.Length),new(MaxPixels:4),new(MaxDecodeWork:1)})Refuse(()=>ImageConverter.Build([new(a),new(a)],new(Limits:l)));var exact=ImageConverter.Build([new(a),new(a)],new(Limits:new(MaxImages:2,MaxInputBytes:2*a.Length,MaxPixels:8,MaxDecodeWork:once.DecodeWork)));Eq(once.DecodeWork,exact.DecodeWork);Refuse(()=>ImageConverter.Build([new(new byte[16*1024*1024+1])]));}
    private static void Options()
    {foreach(var o in new[]{new ImageConversionOptions(PixelsPerMillimeter:0),new(PixelsPerMillimeter:double.NaN),new(PageWidth:0),new(PageHeight:5001),new(Limits:new(MaxImages:65))})Refuse(()=>ImageConverter.Build([new(Png())],o));Refuse(()=>ImageConverter.Build([]));Refuse(()=>ImageConverter.Build(Enumerable.Repeat(new ImagePageInput(Png()),65).ToArray()));Refuse(()=>ImageConverter.Build([null!]));Refuse(()=>ImageConverter.Build([new("GIF89a"u8.ToArray())]));}
    private sealed class Nonseek(byte[] bytes):MemoryStream(bytes){public override bool CanSeek=>false;}
    private static void Streams()
    {using var s=new Nonseek("ABC"u8.ToArray());Eq("ABC",Encoding.UTF8.GetString(ImageConverter.ReadInput(s,3)));Eq(true,s.CanRead);using var t=new Nonseek("ABCD"u8.ToArray());Refuse(()=>ImageConverter.ReadInput(t,3));Eq(true,t.CanRead);using var z=new Nonseek([]);Eq(0,ImageConverter.ReadInput(z,0).Length);}
    private static void Render()
    {var r=ImageConverter.Build([new(Png())],new(80,60,1));using var reader=Open(r.Package);var rgb=PageRasterizer.Render(reader,1,400,300);var offset=(150*400+200)*3;Eq((byte)20,rgb[offset]);Eq((byte)100,rgb[offset+1]);Eq((byte)200,rgb[offset+2]);Eq(true,PdfExporter.Build(reader).AsSpan().StartsWith("%PDF-1.7"u8));}
}
