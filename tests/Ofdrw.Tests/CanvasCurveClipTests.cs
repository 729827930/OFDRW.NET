using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class CanvasCurveClipTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Canvas curve clip transforms every Q B control at capture and preserves immutable wire geometry",Capture),
        ("Canvas former quadratic refusal now matches independent analytic interior coverage",Quadratic),
        ("Canvas curve clip replace Save Restore and polygon-only preview boundaries remain explicit",State),
        ("Canvas curve clip failed contours transforms storage and work limits preserve prior state",Budgets),
        ("Canvas curve mixed content Chinese template survives native SVG PDF edit and all merged pages",Pipeline)
    ];
    static readonly Box View=new(5,15,60,40);
    static readonly AffineMatrix Matrix=new(1,.25,.5,1,2,3);
    internal const string Captured="M 5 5.5 L 31 12 Q 41 14.5 46 24.5 B 54 40.5 33 37 14 23.5 C";
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Curve clip pixels differ");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream(Bytes(p));return OfdReader.Open(s);}
    static string Data(ClipSet clip)=>clip.ToXml().Descendants(OfdXml.Namespace+"AbbreviatedData").Single().Value;
    static VectorCanvas Curve(VectorCanvas c)=>c.BeginPath().MoveTo(2,2).LineTo(28,2).QuadraticTo(38,2,38,12).CubicTo(38,28,16,30,2,20).ClosePath();
    static void Capture()
    {
        var c=Curve(new VectorCanvas(View).SetTransform(Matrix));c.Clip().SetTransform(new(2,0,0,3,9,8)).FillRect(0,0,20,20);var p=c.Build().Single();
        Eq(Captured,Data(p.Style.Clips!));Eq(false,p.Style.Clips!.TransformWithObject);Eq(new AffineMatrix(2,0,0,3,9,8),p.Style.Transform!.Value);
        c.BeginPath().Rect(0,0,5,5).Clip();Eq(Captured,Data(p.Style.Clips));p.Style.Clips.ToXml().RemoveAll();Eq(Captured,Data(p.Style.Clips));
    }
    static void Quadratic()
    {
        // Same input that the old test rejected; preserve real curve commands on wire.
        var c=new VectorCanvas(new(0,0,5,5));c.MoveTo(0,0).QuadraticTo(5,0,5,5).LineTo(0,5).Clip().SetFillColor(new(70,110,150)).FillRect(0,0,5,5);
        Eq("M 0 0 Q 5 0 5 5 L 0 5",Data(c.Build().Single().Style.Clips!));var d=new FixedDocumentBuilder(new("quadratic-clip"),new(0,0,5,5));c.DrawTo(d.AddPage());using var r=Open(d.BuildPackage());var image=PageRasterizer.Render(r,1,40,40);var inside=0;var outside=0;
        double Right(double y)=>10*Math.Sqrt(y/5)-y;
        for(var y=1;y<39;y++)for(var x=1;x<39;x++)
        {
            var yes=(x+1)/8d<Right(y/8d)-.02;var no=x/8d>Right((y+1)/8d)+.02;if(!yes&&!no)continue;
            var at=(y*40+x)*3;for(var k=0;k<3;k++)Eq(yes?new byte[]{70,110,150}[k]:(byte)255,image[at+k]);if(yes)inside++;else outside++;
        }
        Eq(true,inside>50&&outside>50);
    }
    static void State()
    {
        var c=new VectorCanvas(View);c.Rect(0,0,60,40).Clip().Save();Curve(c.SetTransform(Matrix)).Clip().SetTransform(AffineMatrix.Identity).FillRect(0,0,60,40).Save();
        c.BeginPath().Rect(50,30,5,5).Clip().Fill().Restore().FillRect(0,0,60,40).Restore().FillRect(0,0,60,40);var p=c.Build();Eq(4,p.Count);
        Eq(Captured,Data(p[0].Style.Clips!));Eq(Captured,Data(p[2].Style.Clips!));Eq("M 0 0 L 60 0 L 60 40 L 0 40 C",Data(p[3].Style.Clips!));
        Refuse<NotSupportedException>(()=>p[0].Style.Clips!.Compile(View));Eq(true,p[1].Style.Clips!.Compile(View).Contains(new(57,47)));
    }
    static void Budgets()
    {
        var c=new VectorCanvas(View);c.Rect(0,0,5,5).Clip();var initial=c.Usage.Work;
        c.BeginPath().MoveTo(0,0).QuadraticTo(1,1,2,2);Refuse<NotSupportedException>(()=>c.Clip());Eq(true,c.Usage.Work>initial);
        c.SetTransform(new(10000,0,0,1,0,0)).BeginPath().MoveTo(200,0).QuadraticTo(210,1,220,2).LineTo(210,4);Refuse<ArgumentOutOfRangeException>(()=>c.Clip());c.SetTransform(AffineMatrix.Identity).FillRect(0,0,60,40);Eq("M 0 0 L 5 0 L 5 5 L 0 5 C",Data(c.Build().Single().Style.Clips!));
        var storage=Curve(new VectorCanvas(View,new(MaxStoredPaintCommands:9))).Clip();Refuse<InvalidDataException>(()=>storage.Fill());Eq(0,storage.Usage.PaintedPaths);
        var exact=Curve(new VectorCanvas(View,new(MaxStoredPaintCommands:10))).Clip().Fill();Eq(10,exact.Usage.StoredPaintCommands);
        var work=Curve(new VectorCanvas(View,new(MaxWork:120)));Refuse<InvalidDataException>(()=>work.Clip());Eq(0,work.Usage.PaintedPaths);
        var operations=Curve(new VectorCanvas(View,new(MaxOperations:7)));operations.Clip();Refuse<InvalidDataException>(()=>operations.Fill());
    }
    static byte[] ImageBytes()=>PngEncoder.EncodeRgb(2,2,[230,40,60,40,160,60,20,60,220,210,160,30]);
    static byte[] FontBytes()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static FlowImageAsset Image()=>new(ImageBytes());
    static OfdPackageBuilder Document(bool manual)
    {
        var d=new FixedDocumentBuilder(new("曲线裁剪表单"),new(0,0,80,65));var font=d.AddEmbeddedFont("CJK",FontBytes());var t=d.AddTemplate("中文表头");t.AddText("中文表单",new(5,2,65,10),font,5,y:7);
        if(!manual)
        {
            var c=Curve(new VectorCanvas(View).SetTransform(Matrix));c.Clip().SetTransform(AffineMatrix.Identity).SetFillColor(new(30,80,150)).FillRect(0,0,60,40).SetGlobalAlpha(.6).DrawImage(Image(),new(5,5,42,28));
            c.SetGlobalAlpha(1).SetFillColor(new(240,220,170)).FillText("中文",new CanvasFontAsset("CJK",FontBytes()),5,12,18);c.DrawTo(t);
        }
        else
        {
            // Literal affine control calculated separately, no Canvas capture call.
            var clip=ClipSet.Polygon(PathData.Parse(Captured),transformWithObject:false);
            t.AddPath(PathData.Parse("M 0 0 L 60 0 L 60 40 L 0 40 C"),View,false,true,new(0,0,0),new(30,80,150),new(Transform:AffineMatrix.Identity,LineWidth:0,Alpha:255,Clips:clip));
            var id=d.AddEncodedImage(ImageBytes(),"PNG");t.AddImage(id,View,new(Transform:new(42,0,0,28,5,5),Alpha:153,Clips:clip));
            t.AddPositionedText("中文",View,font,5,new(12,18),[5],[0],style:new(Transform:AffineMatrix.Identity,FillColor:new([240,220,170]),Alpha:255,Clips:clip));
        }
        d.AddPage().UseTemplate(t.Id);d.AddPage().UseTemplate(t.Id);return d.BuildPackage();
    }
    static void Pipeline()
    {
        var actual=Document(false);var control=Document(true);using var a=Open(actual);using var b=Open(control);for(var p=1;p<=2;p++)Same(PageRasterizer.Render(a,p,160,130),PageRasterizer.Render(b,p,160,130));_=PdfExporter.Build(a);_=SvgPageExporter.Build(a,1,new(PixelsPerMillimeter:2));
        using var e=Open(new OfdEditor(a,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,3).Build());using var m=Open(OfdMerger.Build([new(e),new(a)]));Eq(5,m.GetPageCount());
        for(var p=1;p<=5;p++){var source=p<=3?e:a;var n=p<=3?p:p-3;var box=source.GetPageBox(n);Same(PageRasterizer.Render(source,n,(int)(box.Width*2),(int)(box.Height*2)),PageRasterizer.Render(m,p,(int)(box.Width*2),(int)(box.Height*2)));}_=PdfExporter.Build(m);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"canvas-curve.ofd"),Bytes(actual));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"canvas-curve-control.ofd"),Bytes(control));
    }
}
