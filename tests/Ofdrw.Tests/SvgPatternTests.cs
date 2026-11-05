using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SvgPatternTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG pattern is finite vector compound ink under an owner clip with one opacity and independent stroke",Structure),
        ("SVG pattern handles gap lattice reflection shear translation and negative local cells",Matrices),
        ("SVG pattern Chinese templates nested composites and all rotated merged pages export",Composition),
        ("SVG pattern hidden malformed singular and unsupported cell semantics still refuse",Refusals),
        ("SVG pattern aggregate cells commands and output work limits reject atomically",Budgets),
        ("SVG pattern owner plus499995cell commands refuses before expansion allocation",CombinedCommands),
        ("SVG pattern cancellation-prone inverse refuses instead of losing physical cells",IllConditioned),
        ("SVG nonpattern frozen axial radial and source buffers retain exact bytes",Legacy)
    ];
    static readonly XNamespace S="http://www.w3.org/2000/svg",O=OfdXml.Namespace;
    internal static readonly AffineMatrix[] Lattices=[AffineMatrix.Identity,new(0,1,-1,0,1,-.5),new(1,.25,.5,1,-.75,.5),new(-1,0,0,1,0,1),new(1,0,0,1,.5,-.25)];
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static TilingPattern Paint(AffineMatrix m)=>new(new(900),2,2,Rect(1,1),new([20,160,80]),m,4,3);
    static void Eq(bool ok){if(!ok)throw new Exception("SVG pattern assertion failed");}
    static void Same(byte[] a,byte[] b)=>Eq(a.AsSpan().SequenceEqual(b));
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is IOException or ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected refusal");}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static XElement Svg(OfdReader r,int page=1)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,page,new(PixelsPerMillimeter:2))));
    static OfdPackageBuilder Single(AffineMatrix lattice,bool visible=true,AffineMatrix? transform=null)
    {var d=new FixedDocumentBuilder(new("svg-pattern208"),new(0,0,40,30));d.AddPage().AddPath(Rect(28,20),new(4,4,28,20),true,true,style:new(Transform:transform,FillColor:OfdColor.FromPattern(Paint(lattice),200),Alpha:128,Visible:visible,LineWidth:.5,StrokeColor:new([100,20,30],alpha:64)));return d.BuildPackage();}
    static void Structure()
    {
        using var r=Open(Single(Lattices[2]));var svg=Svg(r);Eq(!svg.Descendants(S+"pattern").Any());var ink=svg.Descendants(S+"path").Single(x=>(string?)x.Attribute("fill")=="rgb(20,160,80)");Eq((string?)ink.Attribute("fill-opacity")==OfdXml.Number(200d*128/65025));Eq((string?)ink.Attribute("transform")=="matrix(1 0.25 0.5 1 -0.75 0.5)");Eq((string?)ink.Attribute("stroke")=="none");var id=ink.Parent!.Attribute("clip-path")!.Value[5..^1];Eq(svg.Descendants(S+"clipPath").Any(x=>(string?)x.Attribute("id")==id));Eq(ink.Attribute("d")!.Value.Count(c=>c=='M')>20);var stroke=svg.Descendants(S+"path").Single(x=>(string?)x.Attribute("stroke")=="rgb(100,20,30)");Eq((string?)stroke.Attribute("fill")=="none");Eq((string?)stroke.Attribute("stroke-opacity")==OfdXml.Number(64d*128/65025));
    }
    static string? Assets(){var p=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(p==null)return null;p=Path.Combine(p,"svg-pattern");Directory.CreateDirectory(p);return p;}
    static void Matrices()
    {
        var assets=Assets();for(var i=0;i<Lattices.Length;i++)
        {var p=Single(Lattices[i],transform:new(.8,.125,.25,.75,-2,-1));using var r=Open(p);var svg=Svg(r);var ink=svg.Descendants(S+"path").Single(x=>(string?)x.Attribute("fill")=="rgb(20,160,80)");Eq(ink.Attribute("d")!.Value.Contains("M -",StringComparison.Ordinal));if(assets!=null){p.Write(Path.Combine(assets,$"case-{i}.ofd"));File.WriteAllBytes(Path.Combine(assets,$"case-{i}.svg"),SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2)));}}
    }
    internal static OfdPackageBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("svg-pattern-CJK208",Title:"中文图案表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("pattern header");t.AddPath(Rect(70,10),new(5,3,70,10),false,true,style:new(FillColor:OfdColor.FromPattern(Paint(Lattices[1]),180)));
        var leaf=d.AddComposite(22,20,c=>c.AddPath(Rect(20,18),new(0,0,20,18),true,true,style:new(LineWidth:.4,StrokeColor:new([100,20,30]),FillColor:OfdColor.FromPattern(Paint(Lattices[2]),200),Alpha:128,Clips:ClipSet.Polygon(Rect(18,16),transformWithObject:true))));var parent=d.AddComposite(30,25,c=>c.AddComposite(leaf,new(2,2,22,20),new(Transform:new(1,.125,.25,1,0,0))));
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(t.Id);p.AddComposite(parent,new(5,20,30,25));p.AddPath(Rect(30,20),new(42,22,30,20),false,true,style:new(FillColor:OfdColor.FromPattern(Paint(Lattices[i+3]))));p.AddText("中文表单 Pattern",new(5,47,70,10),f,4,x:1,y:7);}
        return d.BuildPackage();
    }
    static void Composition()
    {
        var p=Document();using var r=Open(p);for(var i=1;i<=2;i++){var svg=Svg(r,i);Eq(svg.Descendants(S+"path").Any(x=>(string?)x.Attribute("fill")=="rgb(20,160,80)"));Eq(!svg.Descendants(S+"mask").Any());}using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,3).Build());using var m=Open(OfdMerger.Build([new(e),new(r)]));Eq(m.GetPageCount()==5);for(var i=1;i<=5;i++)_=Svg(m,i);_=PdfExporter.Build(m);var assets=Assets();if(assets!=null)p.Write(Path.Combine(assets,"source.ofd"));
    }
    static OfdReader Change(Action<XElement> edit)
    {using var r=Open(Single(AffineMatrix.Identity));var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(n==r.GetPagePath(1)){var x=r.ReadXmlPart(n);edit(x.Root!);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return Open(b);}
    static void Refusals()
    {
        foreach(var mode in new[]{"singular","Page","Row","cell-alpha","curve"})
        {using var r=Change(root=>{var path=root.Descendants(O+"PathObject").First();path.SetAttributeValue("Visible",false);var p=path.Descendants(O+"Pattern").Single();if(mode=="singular")path.SetAttributeValue("CTM","0 0 0 0 0 0");if(mode=="Page")p.SetAttributeValue("RelativeTo","Page");if(mode=="Row")p.SetAttributeValue("ReflectMethod","Row");if(mode=="cell-alpha")p.Descendants(O+"PathObject").Single().SetAttributeValue("Alpha",128);if(mode=="curve")p.Descendants(O+"AbbreviatedData").Single().Value="M 0 0 Q 1 0 1 1 L 0 1 C";});Refuse(()=>Svg(r));}
    }
    static void Budgets()
    {
        using var r=Open(Single(AffineMatrix.Identity));foreach(var o in new[]{new SvgPageOptions(MaxOutputBytes:128),new(){MaxWork=10}}){using var s=new MemoryStream();s.Write([1,2,3]);s.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,s,o));Eq(s.Position==1&&s.ToArray().SequenceEqual(new byte[]{1,2,3}));}
        foreach(var visible in new[]{true,false}){using var bad=Open(Single(new(.000001,0,0,.000001,0,0),visible));Refuse(()=>Svg(bad));}
        using(var cells=Open(Single(new(.001,0,0,.001,0,0)))){try{_=Svg(cells);throw new Exception("Expected cell admission");}catch(InvalidDataException e)when(e.Message.Contains("pattern-cell",StringComparison.Ordinal)){}}
        var aggregate=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));var page=aggregate.AddPage();for(var i=0;i<20;i++)page.AddPath(Rect(28,20),new(4,4,28,20),false,true,style:new(Visible:false,FillColor:OfdColor.FromPattern(Paint(new(.025,0,0,.025,0,0)))));using(var hidden=Open(aggregate.BuildPackage())){try{_=Svg(hidden);throw new Exception("Expected aggregate cell admission");}catch(InvalidDataException e)when(e.Message.Contains("pattern-cell",StringComparison.Ordinal)){}}
        // Fewer than1M cells can still exceed the500Kcommand envelope.
        using var commands=Open(Single(new(.01,0,0,.01,0,0)));Refuse(()=>Svg(commands));
    }
    static void CombinedCommands()
    {
        // 271columns x369rows x5cell commands =499995, then6owner commands.
        // Each separate check used to pass, leaving500001 before a later byte failure.
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));var tile=new TilingPattern(new(900),1,1,Rect(.5,.5),new([20,160,80]));d.AddPage().AddPath(PathData.Parse("M 0 0 L 268 0 L 268 366 L 0 366 L 0 0 C"),new(0,0,268,366),false,true,style:new(FillColor:OfdColor.FromPattern(tile)));using var r=Open(d.BuildPackage());_=r.GetRenderableSequence(1);var start=GC.GetAllocatedBytesForCurrentThread();
        try{_=SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2));throw new Exception("Expected combined command admission");}catch(InvalidDataException e)when(e.Message.Contains("expanded pattern command budget",StringComparison.Ordinal)){}
        if(GC.GetAllocatedBytesForCurrentThread()-start>1024*1024)throw new Exception("Combined command refusal allocated expanded geometry");
    }
    static void IllConditioned()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));var tile=new TilingPattern(new(900),.01,.01,Rect(.005,.005),new([20,160,80]),xStep:.125,yStep:.125);var m=new AffineMatrix(1e8,1e8,1e8,Math.BitIncrement(1e8),0,0);d.AddPage().AddPath(PathData.Parse("M -6 6 L -5.9 6 L 6.1 -6 L 6 -6 C"),new(0,0,8e-8,8e-8),false,true,style:new(Transform:m,FillColor:OfdColor.FromPattern(tile)));using var r=Open(d.BuildPackage());
        try{_=SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2));throw new Exception("Expected ill-conditioned pattern refusal; double inverse misses cell(-41,41)");}catch(NotSupportedException e)when(e.Message.Contains("ill-conditioned",StringComparison.Ordinal)){}
    }
    static void Legacy()
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../"));var folder=Path.Combine(root,"samples/documents/svg-radial-holes");using var r=OfdReader.Open(Path.Combine(folder,"source.ofd"));for(var p=1;p<=2;p++)Same(File.ReadAllBytes(Path.Combine(folder,$"source-{p}.svg")),SvgPageExporter.Build(r,p,new(PixelsPerMillimeter:2)));
    }
}
