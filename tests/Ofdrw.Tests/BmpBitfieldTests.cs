using System.Buffers.Binary;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class BmpBitfieldTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Classic BMP555 and standard bitfields map authored components across row order padding and reserved bits",Pixels),
        ("Classic BMP bitfields malformed masks alpha gaps and unsupported headers refuse",Malformed),
        ("Classic BMP bitfields bytes pixels and decode work are bounded before output",Budgets),
        ("Classic BMP bitfields failed registration and malformed resource export preserve state",Atomic),
        ("Classic BMP bitfields Chinese template nested composite page edits and PDF SVG native match PNG",Pipeline),
        ("Classic BMP bitfields image conversion flow table and cropped Canvas retain decoded pixels",Consumers)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.SequenceEqual(b));
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or EndOfStreamException){return;}throw new Exception("Expected BMP refusal");}
    static void Put(byte[] b,int at,int n)=>BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at),n);
    static int Bits(int mode)=>mode==3?32:16;
    static (int Red,int Green,int Blue) Components(int x,int y,int mode)
    {var max=mode==3?255:31;return((x+y*13)%(max+1),(x*5+y*17)%(mode==2?64:max+1),(x*7+y*3)%(max+1));}
    internal static byte[] Expected(int mode,int w=129,int h=3)
    {var a=new byte[w*h*4];for(var y=0;y<h;y++)for(var x=0;x<w;x++){var(r,g,b)=Components(x,y,mode);var at=(y*w+x)*4;var max=mode==3?255:31;a[at]=(byte)(r*255/max);a[at+1]=(byte)(g*255/(mode==2?63:max));a[at+2]=(byte)(b*255/max);a[at+3]=255;}return a;}
    internal static byte[] Bmp(int mode,bool top=false,int w=129,int h=3)
    {
        var bits=Bits(mode);var offset=mode==0?54:66;var stride=((w*bits+31)/32)*4;var a=new byte[offset+stride*h];a[0]=66;a[1]=77;Put(a,2,a.Length);Put(a,10,offset);Put(a,14,40);Put(a,18,w);Put(a,22,top?-h:h);a[26]=1;a[28]=(byte)bits;Put(a,30,mode==0?0:3);Put(a,34,stride*h);
        if(mode!=0){Put(a,54,mode switch{1=>0x7c00,2=>0xf800,_=>0xff0000});Put(a,58,mode switch{1=>0x3e0,2=>0x7e0,_=>0xff00});Put(a,62,mode==3?0xff:0x1f);}
        for(var y=0;y<h;y++)
        {
            var row=offset+(top?y:h-1-y)*stride;
            for(var x=0;x<w;x++){var(r,g,b)=Components(x,y,mode);var at=row+x*(bits/8);if(bits==32)Put(a,at,unchecked((int)0xa5000000)|(r<<16)|(g<<8)|b);else BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(at),(ushort)((r<<(mode==2?11:10))|(g<<5)|b|(mode==2?0:0x8000)));}
            for(var i=w*bits/8;i<stride;i++)a[row+i]=0xdd;
        }
        return a;
    }
    static string Asset(string n)=>Path.Combine(ThirdTests.AssetDirectory,n);
    static void Pixels()
    {
        Directory.CreateDirectory(ThirdTests.AssetDirectory);
        for(var mode=0;mode<4;mode++)foreach(var top in new[]{false,true})foreach(var w in new[]{1,2,3,31,32,33,129})
        {var b=Bmp(mode,top,w);var snapshot=b.ToArray();var decoded=BmpDecoder.Decode(b);Eq(w,decoded.Width);Eq(3,decoded.Height);Same(Expected(mode,w),decoded.Rgba);Same(snapshot,b);Put(b,34,0);Same(decoded.Rgba,BmpDecoder.Decode(b).Rgba);}
        for(var mode=0;mode<4;mode++)foreach(var top in new[]{false,true}){File.WriteAllBytes(Asset($"bitfield-{mode}-{(top?"top":"bottom")}.bmp"),Bmp(mode,top));File.WriteAllBytes(Asset($"bitfield-{mode}-{(top?"top":"bottom")}-expected.png"),PngEncoder.EncodeRgba(129,3,Expected(mode)));}
    }
    static void Malformed()
    {
        foreach(var mode in new[]{1,2,3})foreach(var(at,value)in new[]{(54,0),(54,-1),(54,0x7c01),(58,0x1f),(62,0x1f0000),(10,54),(10,65),(10,70),(14,52),(14,108),(14,124),(30,6),(30,1),(28,24),(46,1),(50,1),(34,1),(18,int.MaxValue),(22,int.MinValue)}){var b=Bmp(mode);Put(b,at,value);Refuse(()=>BmpDecoder.Decode(b));}
        foreach(var mode in new[]{0,1,2,3}){for(var n=0;n<(mode==0?54:66);n++){var b=Bmp(mode)[..n];if(n>=6)Put(b,2,n);Refuse(()=>BmpDecoder.Decode(b));}var v=Bmp(mode)[..^1];Put(v,2,v.Length);Refuse(()=>BmpDecoder.Decode(v));var extra=Bmp(mode).Concat(new byte[]{0}).ToArray();Put(extra,2,extra.Length);Refuse(()=>BmpDecoder.Decode(extra));}
        // A valid but deliberately unsupported mask layout must not become BGRX.
        var custom=Bmp(3);Put(custom,54,0xff);Put(custom,62,0xff0000);Refuse(()=>BmpDecoder.Decode(custom));File.WriteAllBytes(Asset("bitfield-refused.bmp"),custom);
    }
    static void Budgets()
    {
        for(var mode=0;mode<4;mode++){var b=Bmp(mode);var work=b.Length+129L*3*(mode==3?4:12);Refuse(()=>BmpDecoder.Decode(b,new(MaxBytes:b.Length-1)));Refuse(()=>BmpDecoder.Decode(b,new(MaxPixels:386)));Refuse(()=>BmpDecoder.Decode(b,new(MaxWork:work-1)));var d=BmpDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:387,MaxWork:work));Eq(work,d.WorkUnits);d.Rgba[0]=255;Same(Expected(mode),BmpDecoder.Decode(b).Rgba);var v=ImageConverter.Build([new(b)]);Eq(v.DecodeWork,ImageConverter.Build([new(b)],new(Limits:new(MaxDecodeWork:v.DecodeWork))).DecodeWork);Refuse(()=>ImageConverter.Build([new(b)],new(Limits:new(MaxDecodeWork:v.DecodeWork-1))));}
    }
    static FixedDocumentBuilder Builder()=>new(new("bitfield-bmp190",Title:"中文扫描表单",CreationDate:new(2026,11,4)),new(-3,7,100,80));
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return OfdReader.Open(new MemoryStream(s.ToArray(),false));}
    static void Save(OfdPackageBuilder p,string name){using var s=new MemoryStream();p.Write(s);File.WriteAllBytes(Asset(name),s.ToArray());}
    static OfdPackageBuilder Document(bool png=false)
    {
        var d=Builder();var ids=Enumerable.Range(0,4).Select(m=>d.AddEncodedImage(png?PngEncoder.EncodeRgba(129,3,Expected(m)):Bmp(m,m%2==0),png?"PNG":"BMP")).ToArray();var f=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("扫描表头");t.AddText("中文表单测试",new(2,9,90,10),f,4,x:1,y:7);t.AddImage(ids[0],new(65,10,26,6));var a=d.AddComposite(34,12,c=>c.AddImage(ids[1],new(0,0,34,12)));var b=d.AddComposite(34,12,c=>c.AddComposite(a,new(0,0,34,12)));
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(t.Id);p.AddImage(ids[0],new(2,24,34,12));p.AddComposite(b,new(44,24,34,12));p.AddImage(ids[2],new(10,48,34,12),new(Transform:new(1,.1,.2,1,0,0),Clips:ClipSet.Polygon(PathData.Parse("M 1 1 L 31 1 L 31 10 L 1 10 C"))));p.AddImage(ids[3],new(50,48,34,12));}return d.BuildPackage();
    }
    static void Atomic()
    {
        var d=Builder();var control=Builder();var bad=Bmp(2);Put(bad,54,0);Refuse(()=>d.AddEncodedImage(bad,"BMP"));var bytes=Bmp(2);Eq(control.AddEncodedImage(bytes,"BMP"),d.AddEncodedImage(bytes,"BMP"));Array.Fill(bytes,(byte)0);d.AddPage().AddImage(new(1),new(0,10,34,12));control.AddPage().AddImage(new(1),new(0,10,34,12));using var s=new MemoryStream();using var t=new MemoryStream();d.BuildPackage().Write(s);control.BuildPackage().Write(t);Same(s.ToArray(),t.ToArray());
        using var source=Open(Document());var changed=new OfdPackageBuilder();foreach(var path in source.Parts){var raw=source.ReadPart(path);if(path.EndsWith(".bmp",StringComparison.OrdinalIgnoreCase)&&raw[30]==3)Put(raw,54,0);changed.AddPart(path,raw);}using var r=Open(changed);Refuse(()=>PageRasterizer.Render(r,1,200,160));foreach(var output in new Action<Stream>[]{s=>PdfExporter.Write(r,s),s=>SvgPageExporter.Write(r,1,s)}){using var m=new MemoryStream();m.Write([7,9]);m.Position=1;Refuse(()=>output(m));Eq(1L,m.Position);Same(new byte[]{7,9},m.ToArray());}Save(changed,"bitfield-refused.ofd");
    }
    static void Pipeline()
    {
        var s=Document();var c=Document(true);using var a=Open(s);using var b=Open(c);for(var page=1;page<=2;page++){Same(PageRasterizer.Render(a,page,200,160),PageRasterizer.Render(b,page,200,160));Same(SvgPageExporter.Build(a,page),SvgPageExporter.Build(b,page));}Same(PdfExporter.Build(a),PdfExporter.Build(b));var edit=new OfdEditor(a,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build();using var e=Open(edit);var merge=OfdMerger.Build([new(a),new(e)]);using var m=Open(merge);Eq(5,m.GetPageCount());_=PdfExporter.Build(m);_=SvgPageExporter.Build(m,5);Save(s,"bitfield-form.ofd");Save(c,"bitfield-control.ofd");Save(merge,"bitfield-merged.ofd");
    }
    static void Consumers()
    {
        var b=Bmp(2);var rgba=Expected(2);var converted=ImageConverter.Build([new(b)],new(PageWidth:129,PageHeight:3,PixelsPerMillimeter:1));Eq("BMP",converted.Pages[0].InputFormat);using(var r=Open(converted.Package))Same(rgba,Ofdrw.Imaging.PngImage.Decode(r.GetPageResources(1).ReadImageData(converted.Pages[0].ResourceId)).Rgba);
        var asset=new FlowImageAsset(b);var flow=new FlowDocument();var f=flow.AddFont("Owned",FourthTests.CjkBytes);flow.AddImageBlock(asset,43,6).AddStyledTable([new[]{new FlowTableCell(""){Image=new(asset,43,6)}}],[1],new(f));using var fr=Open(flow.Build().Package);_=PdfExporter.Build(fr);var canvas=new VectorCanvas(new(0,0,100,80));canvas.DrawImage(asset,new ImagePixelBox(2,1,31,2),new(3,4,62,4));var expected=new byte[31*2*4];for(var y=0;y<2;y++)Array.Copy(rgba,((y+1)*129+2)*4,expected,y*31*4,31*4);Same(expected,Ofdrw.Imaging.PngImage.Decode(canvas.BuildDrawing().Single().Image!.GetPngBytes()).Rgba);
    }
}
