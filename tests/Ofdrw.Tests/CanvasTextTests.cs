using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class CanvasTextTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Canvas explicit font assets snapshot standalone data and check embedding admission",Assets),
        ("Canvas mixed text path image order shares paint limits and refuses lossy Build",Order),
        ("Canvas text metrics preserve whole supplementary Han scalars and source baselines",Unicode),
        ("Canvas text captures color alpha CTM clip and leaves saved path state independent",State),
        ("Canvas text rejects missing glyphs malformed Unicode shaping and invalid geometry",Refusals),
        ("Canvas text failure quotas and two-copy font write work preflight precede writer mutation",Budgets),
        ("Canvas text interior pixels match independent alpha product arithmetic",Pixels),
        ("Canvas target-owned same-name fonts survive nested vector template edit merge and PDF",OwnershipAndPipeline)
    ];
    static readonly Box View=new(10,15,80,60);
    static CanvasFontAsset Font(string name="Own canvas font")=>new(name,SyntheticFont.Create(supplementary:0x20000));
    static CanvasFontAsset Cjk(string name="Own CJK")=>new(name,FourthTests.CjkBytes);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-12)throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream(Bytes(p));return OfdReader.Open(s);}
    static VectorCanvas Limited(CanvasTextLimits l)=>new(View,null,new(),l);
    static void Assets()
    {
        var raw=SyntheticFont.Create();var copy=(byte[])raw.Clone();var font=new CanvasFontAsset("Owned",raw);raw.AsSpan().Clear();Eq(true,copy.SequenceEqual(font.GetFontBytes()));var another=font.GetFontBytes();another.AsSpan().Clear();Eq(true,copy.SequenceEqual(font.GetFontBytes()));
        Refuse<NotSupportedException>(()=>new CanvasFontAsset("bad",SyntheticFont.Create(embeddingFlags:2)));Refuse<InvalidDataException>(()=>new CanvasFontAsset("bad",[1,2,3]));
        Refuse<ArgumentException>(()=>new CanvasFontAsset(" ",copy));Refuse<ArgumentException>(()=>new CanvasFontAsset(new string('x',129),copy));
        Eq(true,Cjk().ByteLength>0);Refuse<ArgumentNullException>(()=>new VectorCanvas(View,null,null!));Refuse<ArgumentNullException>(()=>new VectorCanvas(View,null,new(),null!));
    }
    static void Order()
    {
        var c=new VectorCanvas(View);c.FillRect(0,0,2,2).FillText("AB",Font(),4,3,6)
            .DrawImage(new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[1,2,3])),new(4,4,2,2)).FillRect(6,6,2,2);
        Eq("P,T,I,P",string.Join(',',c.BuildDrawing().Select(p=>p.Text!=null?"T":p.Image!=null?"I":"P")));Refuse<NotSupportedException>(()=>c.Build());Eq(2,c.Usage.PaintedPaths);Eq(1,c.TextUsage.PaintedTexts);
        var d=new FixedDocumentBuilder(new("canvas-text-order148"));c.DrawTo(d.AddPage());using var r=Open(d.BuildPackage());Eq("PathObject,TextObject,ImageObject,PathObject",string.Join(',',r.GetPage(1).Objects.Select(g=>g.Kind)));
        var one=new VectorCanvas(View,new(MaxPaints:1));one.FillText("A",Font(),4,0,5);Refuse<InvalidDataException>(()=>one.FillRect(0,0,1,1));Refuse<InvalidDataException>(()=>one.DrawImage(new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[1,2,3])),new(0,0,1,1)));
        var path=new VectorCanvas(View,new(MaxPaints:1));path.FillRect(0,0,1,1);Refuse<InvalidDataException>(()=>path.FillText("A",Font(),4,0,5));
    }
    static void Unicode()
    {
        var c=new VectorCanvas(View);var font=Font();c.FillText("AB\U00020000中",font,4,2,12);var p=c.BuildDrawing().Single().Text!;Near(12.8,p.Advance);Eq(3,p.DeltaX.Count);Near(2.4,p.DeltaX[0]);Near(2.8,p.DeltaX[1]);Near(3.6,p.DeltaX[2]);Eq(true,p.DeltaY.All(n=>n==0));Eq(true,((IList<double>)p.DeltaX).IsReadOnly);
        var d=new FixedDocumentBuilder(new("canvas-text-unicode148"));c.DrawTo(d.AddPage());using var r=Open(d.BuildPackage());var hit=r.GetPageTextInRegion(1,new(0,0,200,200)).Single();Eq("AB\U00020000中",hit.Text);Eq("0,1,2,4",string.Join(',',hit.Characters.Select(v=>v.Utf16Start)));Eq(2,hit.Characters[2].Utf16Length);Near(12,hit.Characters[0].Baseline.X);Near(27,hit.Characters[0].Baseline.Y);Near(20.8,hit.Characters[3].Baseline.X);
    }
    static void State()
    {
        var c=new VectorCanvas(View);c.BeginPath().MoveTo(1,2).LineTo(3,4).Save().SetTransform(new(1,.25,.5,1,4,3)).BeginPath().Rect(0,0,40,20).Clip().SetFillColor(new(20,70,130,128)).SetGlobalAlpha(.5).FillText("A",Font(),5,2,9).Restore().Stroke();
        var p=c.BuildDrawing();Eq(2,p.Count);Eq(new AffineMatrix(1,.25,.5,1,4,3),p[0].Text!.Style.Transform!.Value);Eq((byte)127,p[0].Text!.Style.Alpha!.Value);Eq((byte)128,p[0].Text!.Style.FillColor!.Alpha);Eq(false,p[0].Text!.Style.Clips!.TransformWithObject);Eq("M 1 2 L 3 4",p[1].Path!.Path.ToString());Eq(View,p[0].Text!.Boundary);
    }
    static void Refusals()
    {
        var c=new VectorCanvas(View);var f=Font();c.FillText(" \r\n\t",f,4,0,5);Eq(0,c.BuildDrawing().Count);Eq(0,c.TextUsage.Fonts);
        Refuse<ArgumentException>(()=>c.FillText("\ud800",f,4,0,5));foreach(var text in new[]{"C","A\nB","e\u0301","ع","😀"})Refuse<NotSupportedException>(()=>c.FillText(text,f,4,0,5));
        Refuse<ArgumentNullException>(()=>c.FillText(null!,f,4,0,5));Refuse<ArgumentNullException>(()=>c.FillText("A",null!,4,0,5));Refuse<ArgumentOutOfRangeException>(()=>c.FillText("A",f,double.NaN,0,5));Refuse<ArgumentOutOfRangeException>(()=>c.FillText("A",f,4,double.PositiveInfinity,5));Eq(0,c.BuildDrawing().Count);
    }
    static void Budgets()
    {
        var f=Font();var attempts=Limited(new(MaxAttempts:1));Refuse<NotSupportedException>(()=>attempts.FillText("C",f,4,0,5));Refuse<InvalidDataException>(()=>attempts.FillText("A",f,4,0,5));Eq(1,attempts.TextUsage.Attempts);Eq(1,attempts.TextUsage.Scalars);Eq(0,attempts.TextUsage.Fonts);
        var scalars=Limited(new(MaxScalars:1));Refuse<InvalidDataException>(()=>scalars.FillText("AB",f,4,0,5));Eq(1,scalars.TextUsage.Scalars);Eq(0,scalars.TextUsage.PaintedTexts);
        var fonts=Limited(new(MaxFonts:1));fonts.FillText("A",f,4,0,5);Refuse<InvalidDataException>(()=>fonts.FillText("A",Font(),4,0,5));Eq(1,fonts.TextUsage.Fonts);Eq(1,fonts.TextUsage.PaintedTexts);
        var measured=new VectorCanvas(View);measured.FillText("A",f,4,0,5);
        var c=Limited(new(MaxWork:measured.TextUsage.Work+1+2L*f.ByteLength+f.Name.Length*6L-1));c.FillText("A",f,4,0,5);
        var d=new FixedDocumentBuilder(new("canvas-text-copy-budget148"));d.AddPage().AddBlock(b=>
        {
            var before=Bytes(d.BuildPackage());Refuse<InvalidDataException>(()=>c.DrawToBlock(b));Eq(true,before.SequenceEqual(Bytes(d.BuildPackage())));
        });Eq(1,c.TextUsage.PaintedTexts);Eq(measured.TextUsage.Work+1,c.TextUsage.Work);Eq(2,c.Usage.Operations);
        Refuse<ArgumentOutOfRangeException>(()=>Limited(new(MaxFonts:9)));
    }
    static void Pixels()
    {
        var c=new VectorCanvas(new(2,3,20,18));c.SetFillColor(new(30,70,220)).FillRect(0,0,20,18).SetGlobalAlpha(.5).SetFillColor(new(180,20,60,128)).FillText("A",Font(),10,3,12);
        var d=new FixedDocumentBuilder(new("canvas-text-pixels148"),new(0,0,30,25));c.DrawTo(d.AddPage());using var r=Open(d.BuildPackage());var actual=PageRasterizer.Render(r,1,30,25);var bg=new[]{30,70,220};var fg=new[]{180,20,60};var alpha=127*128;
        for(var k=0;k<3;k++){Eq((byte)((fg[k]*alpha+bg[k]*(65025-alpha)+32512)/65025),actual[(11*30+7)*3+k]);Eq((byte)255,actual[k]);}
    }
    static void OwnershipAndPipeline()
    {
        var f=Font("Same alias");var g=Cjk("Same alias");var c=new VectorCanvas(View);c.FillText("AB",f,4,1,8).FillText("中文",g,4,1,16).FillText("中",f,4,1,24);
        foreach(var sentinel in new[]{false,true})
        {
            var d=new FixedDocumentBuilder(new(sentinel?"canvas-font-b148":"canvas-font-a148"),new(0,0,100,90));if(sentinel)d.AddEmbeddedFont("Unrelated",SyntheticFont.Create());
            var vector=d.AddComposite(100,90,v=>c.DrawToComposite(v));var template=d.AddTemplate();template.AddComposite(vector,new(0,0,100,90));d.AddPage().UseTemplate(template.Id);d.AddPage().UseTemplate(template.Id);
            using var r=Open(d.BuildPackage());var texts=r.GetComposite(vector).Objects;Eq(3,texts.Count);var first=OfdId.Parse(texts[0].ToXml().RequireAttribute("Font"));var second=OfdId.Parse(texts[1].ToXml().RequireAttribute("Font"));Eq(first,OfdId.Parse(texts[2].ToXml().RequireAttribute("Font")));Eq(false,first==second);Eq(true,r.GetResources().ReadFontData(first).SequenceEqual(f.GetFontBytes()));Eq(true,r.GetResources().ReadFontData(second).SequenceEqual(g.GetFontBytes()));Eq(sentinel?3:2,r.GetResources().Resources.Count(v=>v.Descriptor.Kind==ResourceKind.Font));
            using var edited=Open(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,2).Build());using var merged=Open(OfdMerger.Build([new(r),new(edited)]));Eq(5,merged.GetPageCount());_=PdfExporter.Build(merged);_=PageRasterizer.Render(merged,1,100,90);
        }
    }
}
