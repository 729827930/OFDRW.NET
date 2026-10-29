using System.Numerics;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class ThirtySixthTests
{
    private static readonly DateOnly Date=new(2026,10,29);
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 8 0 L 8 8 L 0 8 C");
    internal static readonly (string Name,Action Run)[] Cases=
    [
        ("alpha products remain exact until final RGB quantization",Products),
        ("many low alpha primitives accumulate without RGB8 intermediate rounding",Accumulation),
        ("PNG intrinsic alpha and object opacity combine without byte projection",Images),
        ("warm native image path cache revalidates every PNG JPEG and unsupported descriptor",ImageCache),
        ("double sample tiles keep global sample lattice and rational triangle coverage",Tiles),
        ("Composite wrapper scoped fields cascade below child DP above layer",Wrappers),
        ("typed Composite wrapper line properties round trip without implicit paint fields",Typed),
        ("warm vector closures cannot bypass another wrapper pen invalid hidden or group opacity",Refusals),
        ("wrapper styles remain raw and rebind through template rotation duplication and merge",Edited),
        ("precision paths preserve finite work output and context admission budgets",Budgets),
        ("precise alpha wrapper CJK PNG annotation attachment navigation document fixture",Fixtures)
    ];
    private static OfdReader Open(OfdPackageBuilder package,ResourceLimits? resources=null,CompositeLimits? composites=null)
    {using var m=new MemoryStream();package.Write(m);m.Position=0;return OfdReader.Open(m,resourceLimits:resources,compositeLimits:composites);}
    private static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument>? mutate=null)
    {var p=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);mutate?.Invoke(n,x);p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}return p;}
    private static byte Exact(byte channel,IEnumerable<(byte Color,byte Object)> layers)
    {
        BigInteger n=255,d=1;
        foreach(var layer in layers){var product=layer.Color*layer.Object;n=channel*product*d+n*(65025-product);d*=65025;var gcd=BigInteger.GreatestCommonDivisor(n,d);n/=gcd;d/=gcd;}
        return(byte)((2*n+d)/(2*d));
    }
    private static OfdReader Solid(int count,byte red,byte green,byte blue,byte colorAlpha,byte objectAlpha)
    {var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,8,8));var p=d.AddPage();for(var i=0;i<count;i++)p.AddPath(Rect,new(0,0,8,8),stroke:false,fill:true,fillColor:new(red,green,blue,colorAlpha),style:new(Alpha:objectAlpha));return Open(d.BuildPackage());}
    private static void Products()
    {
        Equal(25600,OpacityMath.Product(200,128));Equal(25600/65025d,OpacityMath.Normalize(25600));
        using var r=Solid(1,20,160,80,200,128);var wanted=new byte[]{162,218,186};Equal(true,wanted.SequenceEqual(PageRasterizer.Render(r,1,1,1)));Equal(true,wanted.SequenceEqual(PolygonRasterizer.Render(r,1,1,1)));var pdf=Encoding.ASCII.GetString(PdfExporter.Build(r));Equal(true,pdf.Contains("/ca "+(25600/65025d).ToString("R",System.Globalization.CultureInfo.InvariantCulture),StringComparison.Ordinal));
    }
    private static void Accumulation()
    {
        foreach(var sample in new[]{(65,(byte)0,(byte)0,(byte)0,(byte)255,(byte)1),(2,(byte)20,(byte)160,(byte)80,(byte)255,(byte)128),(2,(byte)1,(byte)1,(byte)1,(byte)255,(byte)64)})
        {
            using var r=Solid(sample.Item1,sample.Item2,sample.Item3,sample.Item4,sample.Item5,sample.Item6);var layers=Enumerable.Repeat((sample.Item5,sample.Item6),sample.Item1).ToArray();var reference=new[]{Exact(sample.Item2,layers),Exact(sample.Item3,layers),Exact(sample.Item4,layers)};
            Equal(true,reference.SequenceEqual(PageRasterizer.Render(r,1,1,1)));Equal(true,reference.SequenceEqual(PolygonRasterizer.Render(r,1,1,1)));
        }
    }
    private static void Images()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,8,8));var image=d.AddRgbaImage(1,1,[20,160,80,200]);d.AddPage().AddImage(image,new(0,0,8,8),new(Alpha:128));using var r=Open(d.BuildPackage());Equal(true,new byte[]{162,218,186}.SequenceEqual(PageRasterizer.Render(r,1,1,1)));var pdf=Encoding.ASCII.GetString(PdfExporter.Build(r));Equal(true,pdf.Contains("/ca "+(128/255d).ToString("R",System.Globalization.CultureInfo.InvariantCulture)));Equal(true,pdf.Contains("/SMask"));
    }
    private static void ImageCache()
    {
        foreach(var jpeg in new[]{false,true})foreach(var format in new string?[]{null,jpeg?"PNG":"JPEG","GIF","TYPE-AUDIO"})
        {
            var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,8,8));var a=jpeg?d.AddEncodedImage(JpegFixture.Create(),"JPEG"):d.AddRgbImage(1,1,[20,160,80]);var b=jpeg?d.AddEncodedImage(JpegFixture.Create(),"JPEG"):d.AddRgbImage(1,1,[20,160,80]);d.AddPage().AddImage(a,new(0,0,8,8)).AddImage(b,new(0,0,8,8));using var original=Open(d.BuildPackage());
            using var alias=Open(Copy(original,(_,x)=>{var media=x.Descendants(OfdXml.Namespace+"MultiMedia").ToArray();if(media.Length<2)return;media[1].Element(OfdXml.Namespace+"MediaFile")!.Value=media[0].Element(OfdXml.Namespace+"MediaFile")!.Value;media[1].SetAttributeValue("Format",format=="TYPE-AUDIO"?(jpeg?"JPEG":"PNG"):format);if(format=="TYPE-AUDIO")media[1].SetAttributeValue("Type","Audio");}));
            if(format==null){_=PageRasterizer.Render(alias,1,8,8);_=PdfExporter.Build(alias);}else{Throws(()=>PageRasterizer.Render(alias,1,8,8));Throws(()=>PdfExporter.Build(alias));}
        }
    }
    private static void Tiles()
    {
        using var r=Solid(2,20,160,80,255,128);var expected=new[]{Exact(20,[(255,128),(255,128)]),Exact(160,[(255,128),(255,128)]),Exact(80,[(255,128),(255,128)])};var pixels=PageRasterizer.Render(r,1,321,101);
        for(var i=0;i<pixels.Length;i++)if(pixels[i]!=expected[i%3])throw new Exception("Tile seam or intermediate RGB rounding.");
    }
    private static FixedDocumentBuilder Document(bool cjk=false)
    {
        var d=new FixedDocumentBuilder(new("dc601fcba38046b2b566730ba1b1d236",Title:"Precision and wrapper 中文",CreationDate:Date),new(0,0,160,150));
        OfdId? font=cjk?d.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var layer=d.AddDrawingParameter(new(LineWidth:3,FillColor:new([90,90,90]),StrokeColor:new([10,10,10]),Cap:"Butt"));
        var parent=d.AddDrawingParameter(new(LineWidth:2,FillColor:new([20,160,80],alpha:200),StrokeColor:new([200,20,30]),Cap:"Round",DashPattern:[3,1]));var wrapper=d.AddDrawingParameter(new(Relative:parent,Join:"Bevel"));
        var other=d.AddDrawingParameter(new(LineWidth:2.5,FillColor:new([80,40,200]),StrokeColor:new([30,100,200])));
        var own=d.AddDrawingParameter(new(FillColor:new([0,0,255],alpha:128)));var width=d.AddDrawingParameter(new(LineWidth:.7));
        var image=d.AddRgbaImage(2,1,[20,160,80,200,20,160,80,255]);var unit=d.AddComposite(60,25,b=>b.AddBlock(g=>
        {
            g.AddPath(Rect,new(0,0,8,8),stroke:true,fill:true,style:new(Alpha:128));g.AddPath(Rect,new(15,0,8,8),stroke:true,fill:true,style:new(DrawParameter:own));
            g.AddBlock(n=>{n.AddPath(Rect,new(30,0,8,8),stroke:true,fill:true,style:new(DrawParameter:width));n.AddPath(Rect,new(45,0,8,8),stroke:true,fill:true,style:new(DrawParameter:width,LineWidth:.3,FillColor:new([120,30,180],alpha:155),Alpha:181));});
            g.AddImage(image,new(0,15,20,8),new(Alpha:128));if(font is{}f)g.AddText("中文测试",new(28,12,30,12),f,3,x:1,y:8);
        }));
        var styled=new GraphicStyle(DrawParameter:wrapper,LineWidth:1.1){Cap="Square",DashPattern=[]};var template=d.AddTemplate("Wrapper template",new(0,0,160,150));template.SetDrawingParameters(layer).AddComposite(unit,new(10,100,65,30),styled);
        d.AddPage().SetDrawingParameters(layer).UseTemplate(template.Id).AddBlock(g=>{g.AddComposite(unit,new(10,10,65,30),styled);g.AddComposite(unit,new(80,55,65,30),new(DrawParameter:other,LineWidth:.9));});
        d.AddPage().SetDrawingParameters(layer).AddComposite(unit,new(30,10,30,65),styled with{Transform=new(0,1,-1,0,25,0)});
        var low=d.AddPage();for(var i=0;i<65;i++)low.AddPath(Rect,new(10,10,8,8),stroke:false,fill:true,fillColor:new(0,0,0),style:new(Alpha:1));
        var twice=d.AddPage();for(var i=0;i<2;i++)twice.AddPath(Rect,new(10,10,8,8),stroke:false,fill:true,fillColor:new(20,160,80),style:new(Alpha:128));return d;
    }
    private static void Wrappers()
    {
        using var r=Open(Document().BuildPackage());var sources=r.GetRenderableSequence(1).Where(s=>!s.IsTemplate).ToArray();Equal(2,sources.Length);var a=sources[0].Layer.Objects.Select(g=>sources[0].ResolveStyle(g)).ToArray();
        Equal(1.1,a[0].LineWidth);Equal(1.1,a[1].LineWidth);Equal(.7,a[2].LineWidth);Equal(.3,a[3].LineWidth);Equal("Square",a[0].Cap);Equal(0,a[0].DashPattern.Count);Equal(new Rgba(20,160,80,200),a[0].Fill);Equal(new Rgba(0,0,255,128),a[1].Fill);
        Equal(new Rgba(80,40,200),sources[1].ResolveStyle(sources[1].Layer.Objects[0]).Fill);Equal(.9,sources[1].ResolveStyle(sources[1].Layer.Objects[0]).LineWidth);Equal(1.1,a[0].LineWidth);
        var wrapper=r.GetPage(1).Objects.First();var unit=r.GetComposite(wrapper.ResourceId!.Value);Throws(()=>unit.Expand(wrapper));Equal(5,unit.ExpandGeometry(wrapper).Count);
    }
    private static void Typed()
    {
        var style=new GraphicStyle(DrawParameter:new(2),LineWidth:1.2){Cap="Square",Join="Bevel",DashPattern=[],DashOffset=.4,MiterLimit=5};var source=new CompositeObject(new(1),new(0,0,20,10),new(3),style).ToXml();var parsed=CompositeObject.Parse(source);Equal("Square",parsed.Style!.Cap);Equal(0,parsed.Style.DashPattern!.Count);Equal(true,XNode.DeepEquals(source,parsed.ToXml()));
    }
    private static void Refusals()
    {
        using var r=Open(Document().BuildPackage());var path=r.GetPagePath(1);
        foreach(var kind in new[]{"alpha","paint","bad-dash","foreign","missing","hidden"})
        {
            using var bad=Open(Copy(r,(p,x)=>{if(p!=path)return;var wrappers=x.Descendants(OfdXml.Namespace+"CompositeObject").ToArray();var w=wrappers[1];if(kind=="alpha")w.SetAttributeValue("Alpha",128);else if(kind=="paint")w.Add(OfdXml.Element("FillColor",new XAttribute("Value","1 2 3")));else if(kind=="bad-dash")w.SetAttributeValue("DashPattern",string.Join(' ',Enumerable.Repeat("1",257)));else if(kind=="foreign")w.SetAttributeValue(XName.Get("LineWidth","urn:foreign"),1);else {w.SetAttributeValue("DrawParam",999999);if(kind=="hidden")w.SetAttributeValue("Visible","false");}}));Throws(()=>bad.GetRenderableSequence(1));
        }
    }
    private static void Edited()
    {
        using var r=Open(Document(true).BuildPackage());using var merged=Open(OfdMerger.Build([new(r),new(r)]));Equal(8,merged.GetPageCount());var raw=merged.GetPage(1).Objects.First();Equal("Square",raw.Style.Cap);Equal(0,raw.Style.DashPattern!.Count);_=merged.GetRenderableSequence(1);
        using var rotated=Open(new OfdEditor(r,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,2).Build());Equal(5,rotated.GetPageCount());Equal(true,rotated.GetPage(1).Objects.Any(o=>o.Kind=="CompositeObject"&&o.Style.DrawParameter!=null));_=PdfExporter.Build(rotated);_=PageRasterizer.Render(rotated,1,300,320);
    }
    private static void Budgets()
    {
        using var r=Open(Document().BuildPackage());Throws(()=>PageRasterizer.Render(r,1,1024,1025));using var limited=Open(Copy(r),new ResourceLimits{Styles=new(MaxReferenceVisits:1)});Throws(()=>limited.GetRenderableSequence(1));
        using var expanded=Open(Copy(r),composites:new(MaxExpandedNodes:1));Throws(()=>expanded.GetRenderableSequence(1));
    }
    private static void Fixtures()
    {
        using var r=Open(Document(true).BuildPackage());var editor=new OfdAnnotationEditor(r,Date);var note=editor.AddRectangle(1,new(new(115,110,25,15),new(140,30,170,128),"OFDRW.NET",Date,ReadOnly:false));editor.WrapInPageBlocks(1,note,2);using var annotated=Open(editor.Build());
        using var attached=Open(new OfdAttachmentEditor(annotated).Add(new("precision-data","中文.txt"),Encoding.UTF8.GetBytes("Precision owned payload")).Add(new("precision-empty","empty.bin"),[]).Build());using var nav=Open(new OfdNavigationEditor(attached).Set(new([new("Precision End",new(attached.GetDocument().Pages[3].Id))],[new("透明度目标",new(Bookmark:"Precision End"))])).Build());
        Directory.CreateDirectory(ThirdTests.AssetDirectory);Copy(nav).Write(Path.Combine(ThirdTests.AssetDirectory,"precision-source.ofd"),overwrite:true);PdfExporter.Write(nav,Path.Combine(ThirdTests.AssetDirectory,"precision-source.pdf"),flattenAnnotations:true,embedAttachments:true);
    }
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static void Throws(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException or FormatException or OverflowException){return;}throw new Exception("Expected explicit precision/wrapper refusal.");}
}
