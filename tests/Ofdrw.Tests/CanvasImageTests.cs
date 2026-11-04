using Ofdrw.Core;
using Ofdrw.Imaging;
using PngImage=Ofdrw.Imaging.PngImage;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class CanvasImageTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Canvas PNG crop preserves exact RGBA source samples and immutable snapshots",Crop),
        ("Canvas mixed path image paints preserve order and reject lossy path-only Build",Order),
        ("Canvas image CTM alpha clip and saved path restore independently",State),
        ("Canvas image decoding storage and mixed paint budgets charge failures",Budgets),
        ("Canvas rejects invalid crop and transforms while accepted BMP retains exact PNG pixels",Refusals),
        ("Writer page-owned encoded image registration refuses invalid fields before identities",Registration),
        ("Canvas image native output matches independent integer pixel and alpha arithmetic",Pixels),
        ("Canvas images survive shared templates quarter-turn edit and merge with encoded bytes",Pipeline)
    ];
    static byte[] Samples()=>Enumerable.Range(0,16).SelectMany(i=>new byte[]{(byte)(i*13),(byte)(240-i*11),(byte)(i*7),i%3==0?(byte)0:i%3==1?(byte)128:(byte)255}).ToArray();
    static FlowImageAsset Asset()=>new(PngEncoder.EncodeRgba(4,4,Samples()));
    static readonly Box View=new(10,15,80,60);
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static void Crop()
    {
        var data=PngEncoder.EncodeRgba(4,4,Samples());var asset=new FlowImageAsset(data);data.AsSpan().Clear();var c=new VectorCanvas(View);c.DrawImage(asset,new(1,1,2,3),new(4,5,8,9));var drawing=c.BuildDrawing();Eq(true,((IList<CanvasDrawingPaint>)drawing).IsReadOnly);var p=drawing[0].Image!;Eq(2,p.PixelWidth);Eq(3,p.PixelHeight);Eq(new ImagePixelBox(1,1,2,3),p.SourcePixels);var decoded=PngImage.Decode(p.GetPngBytes());var expected=Samples();for(var y=0;y<3;y++)for(var x=0;x<2;x++)for(var k=0;k<4;k++)Eq(expected[((y+1)*4+x+1)*4+k],decoded.Rgba[(y*2+x)*4+k]);var copy=p.GetPngBytes();copy[0]=0;Eq((byte)137,p.GetPngBytes()[0]);Eq(1,c.ImageUsage.DecodeAttempts);Eq(16L,c.ImageUsage.SourcePixels);Eq(6L,c.ImageUsage.CropPixels);
    }
    static void Order()
    {
        var c=new VectorCanvas(View);c.SetFillColor(new(1,2,3)).FillRect(0,0,10,10).DrawImage(Asset(),new(2,2,4,4)).SetFillColor(new(4,5,6)).FillRect(3,3,1,1);Refuse<NotSupportedException>(()=>c.Build());var items=c.BuildDrawing();Eq("P,I,P",string.Join(',',items.Select(p=>p.Image==null?"P":"I")));Eq(2,c.Usage.PaintedPaths);Eq(1,c.ImageUsage.PaintedImages);var d=new FixedDocumentBuilder(new("canvas-image-order"));var page=d.AddPage();c.DrawTo(page);using var r=Open(d.BuildPackage());Eq("PathObject,ImageObject,PathObject",string.Join(',',r.GetPage(1).Objects.Select(p=>p.Kind)));
        var old=new VectorCanvas(View);old.FillRect(0,0,1,1);Eq(1,old.Build().Count);var(op,work,saved,current,paints,commands)=old.Usage;Eq(1,paints);Eq(0,old.ImageUsage.DecodeAttempts);
    }
    static void State()
    {
        var c=new VectorCanvas(View);c.BeginPath().MoveTo(1,2).LineTo(3,4).Save().Translate(5,4).BeginPath().Rect(0,0,4,3).Clip().SetTransform(new(1,.25,.5,1,4,3)).SetGlobalAlpha(.5).DrawImage(Asset(),new(1,1,2,2),new(2,3,6,4));c.Restore().DrawImage(Asset(),new(50,35,12,10)).Stroke();var x=c.BuildDrawing();Eq(new AffineMatrix(6,1.5,2,4,7.5,6.5),x[0].Image!.Style.Transform!.Value);Eq((byte)127,x[0].Image!.Style.Alpha!.Value);Eq(View,x[0].Image!.Boundary);Eq(false,x[0].Image!.Style.Clips!.TransformWithObject);Eq(new AffineMatrix(12,0,0,10,50,35),x[1].Image!.Style.Transform!.Value);Eq((byte)255,x[1].Image!.Style.Alpha!.Value);Eq<ClipSet?>(null,x[1].Image!.Style.Clips);Eq("M 1 2 L 3 4",x[2].Path!.Path.ToString());
    }
    static void Budgets()
    {
        var asset=Asset();var c=new VectorCanvas(View,null,new(MaxStoredBytes:1));Refuse<System.IO.InvalidDataException>(()=>c.DrawImage(asset,new(2,2,4,4)));Eq(1,c.ImageUsage.DecodeAttempts);Eq(16L,c.ImageUsage.SourcePixels);Eq(0,c.ImageUsage.PaintedImages);Eq(0L,c.ImageUsage.StoredBytes);Eq(true,c.ImageUsage.Work>0);c.FillRect(0,0,1,1);Eq(1,c.Build().Count);
        var one=new VectorCanvas(View,null,new(MaxSourcePixels:16));one.DrawImage(asset,new(2,2,4,4));Refuse<System.IO.InvalidDataException>(()=>one.DrawImage(asset,new(2,2,4,4)));Eq(1,one.ImageUsage.DecodeAttempts);
        var bound=new VectorCanvas(View,new(MaxPaints:1));bound.DrawImage(asset,new(1,1,2,2));Refuse<System.IO.InvalidDataException>(()=>bound.FillRect(0,0,1,1));Eq(0,bound.Usage.PaintedPaths);
        var clips=new VectorCanvas(View,new(MaxStoredPaintCommands:5));clips.BeginPath().Rect(0,0,4,4).Clip().DrawImage(asset,new(1,1,2,2));Refuse<System.IO.InvalidDataException>(()=>clips.DrawImage(asset,new(1,1,2,2)));Eq(5,clips.Usage.StoredPaintCommands);
        var measured=new VectorCanvas(View);measured.DrawImage(asset,new(1,1,2,2));var encoded=measured.BuildDrawing()[0].Image!.GetPngBytes().Length;
        var appendBound=new VectorCanvas(View,null,new(MaxWork:measured.ImageUsage.Work+encoded-1));appendBound.DrawImage(asset,new(1,1,2,2));var d=new FixedDocumentBuilder(new("canvas-append-bound145"));var page=d.AddPage();var before=Bytes(d.BuildPackage());Refuse<System.IO.InvalidDataException>(()=>appendBound.DrawTo(page));Eq(true,before.SequenceEqual(Bytes(d.BuildPackage())));
        Refuse<ArgumentOutOfRangeException>(()=>new VectorCanvas(View,null,new(MaxDecodeAttempts:65)));
    }
    static void Refusals()
    {
        var c=new VectorCanvas(View);foreach(var b in new[]{new ImagePixelBox(-1,0,1,1),new(0,0,0,1),new(3,3,2,2),new(int.MaxValue,0,int.MaxValue,1)})Refuse<ArgumentOutOfRangeException>(()=>c.DrawImage(Asset(),b,new(0,0,1,1)));Eq(4,c.Usage.Operations);/* Box rejects zero width before the DrawImage invocation; no canvas call occurs. */Refuse<ArgumentException>(()=>c.DrawImage(Asset(),new(0,0,0,1)));Eq(4,c.Usage.Operations);Refuse<ArgumentNullException>(()=>c.DrawImage(null!,new Box(0,0,1,1)));Eq(5,c.Usage.Operations);Eq(0,c.ImageUsage.DecodeAttempts);Eq(0,c.BuildDrawing().Count);
        var bmp=new FlowImageAsset(BmpEncoder.EncodeRgb(1,1,[1,2,3]));c.DrawImage(bmp,new(0,0,1,1));Eq(true,PngImage.Decode(c.BuildDrawing().Single().Image!.GetPngBytes()).Rgba.SequenceEqual(new byte[]{1,2,3,255}));c.SetTransform(new(100,0,0,100,0,0));Refuse<NotSupportedException>(()=>c.DrawImage(Asset(),new(0,0,1000,1000)));Eq(1,c.ImageUsage.PaintedImages);
    }
    static void Registration()
    {
        var d=new FixedDocumentBuilder(new("owned-image145"));var page=d.AddPage();var before=Bytes(d.BuildPackage());var png=PngEncoder.EncodeRgba(4,4,Samples());Refuse<ArgumentException>(()=>page.AddEncodedImage(png,"PNG",new(0,0,4,4),new(DrawParameter:new(999))));Refuse<System.IO.InvalidDataException>(()=>page.AddEncodedImage([1,2,3],"PNG",new(0,0,4,4)));Eq(true,before.SequenceEqual(Bytes(d.BuildPackage())));page.AddEncodedImage(png,"PNG",new(0,0,4,4));png.AsSpan().Clear();using var r=Open(d.BuildPackage());var g=r.GetPage(1).Objects.Single();Eq("ImageObject",g.Kind);var b=r.GetPageResources(1).ReadImageData(g.ResourceId!.Value);Eq(4,PngImage.Decode(b).Width);
    }
    static void Pixels()
    {
        var d=new FixedDocumentBuilder(new("canvas-pixels145"),new(0,0,12,14));var p=d.AddPage();var c=new VectorCanvas(new(2,3,8,8));c.SetFillColor(new(30,70,220)).FillRect(0,0,8,8).SetGlobalAlpha(.5).DrawImage(Asset(),new(1,1,2,2),new(1,1,4,4)).SetGlobalAlpha(1).SetFillColor(new(20,180,70)).FillRect(2,2,1,1).DrawTo(p);using var r=Open(d.BuildPackage());var actual=PageRasterizer.Render(r,1,12,14);var raw=Samples();var bg=new[]{30,70,220};for(var y=0;y<14;y++)for(var x=0;x<12;x++)for(var k=0;k<3;k++)
        {
            var v=x>=2&&x<10&&y>=3&&y<11?bg[k]:255;if(x>=3&&x<7&&y>=4&&y<8){var at=(((y-4)/2+1)*4+(x-3)/2+1)*4;var a=raw[at+3]*127;v=(raw[at+k]*a+bg[k]*(65025-a)+32512)/65025;}if(x==4&&y==5)v=new[]{20,180,70}[k];Eq((byte)v,actual[(y*12+x)*3+k]);
        }
    }
    static void Pipeline()
    {
        var d=new FixedDocumentBuilder(new("canvas-pipeline145"),new(0,0,100,90));var template=d.AddTemplate();var c=new VectorCanvas(View);c.DrawImage(Asset(),new(1,1,2,2),new(4,4,20,20)).DrawTo(template);d.AddPage().UseTemplate(template.Id);d.AddPage().UseTemplate(template.Id);using var r=Open(d.BuildPackage());Eq(1,r.GetRenderableSequence(1).Sum(s=>s.Layer.Objects.Count(g=>g.Kind=="ImageObject")));using var edited=Open(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,2).Build());Eq(3,edited.GetPageCount());using var merged=Open(OfdMerger.Build([new(r),new(edited)]));Eq(5,merged.GetPageCount());foreach(var n in merged.Parts.Where(n=>n.EndsWith(".png",StringComparison.Ordinal))){var im=PngImage.Decode(merged.ReadPart(n));Eq(2,im.Width);Eq(2,im.Height);}
    }
}
